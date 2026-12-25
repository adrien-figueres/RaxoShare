using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging.Abstractions;
using RaxoShare.Commun;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

public class TestsContenu(ServeurEssai serveur) : IClassFixture<ServeurEssai>
{
    // ---------- actualisation ----------
    [Fact]
    public async Task Old_catalog_is_served_while_it_is_refreshed()
    {
        using var fictive = new BibliothequeFictive();

        var bibliotheque = new Bibliotheque(fictive.Config, NullLogger<Bibliotheque>.Instance)
        {
            Fraicheur = TimeSpan.Zero,
        };

        var ancien = bibliotheque.Get();
        fictive.Ecrire("Emulateurs/Emu/lib/nouveau.dll");

        Assert.Same(ancien, bibliotheque.Get());

        var trouve = false;

        for (var essai = 0; essai < 100 && !trouve; essai++)
        {
            await Task.Delay(50);
            trouve = bibliotheque.Get().Files.ContainsKey("Emulateurs/Emu/lib/nouveau.dll");
        }

        Assert.True(trouve);

        await bibliotheque.AttendreActualisationAsync();
    }

    // ---------- masquer ----------
    [Fact]
    public async Task Hidden_game_leaves_the_catalog_but_not_the_disk()
    {
        using var fictive = new BibliothequeFictive();
        await fictive.MasquerAsync("game:a");

        var catalogue = fictive.Bibliotheque.Get();
        Assert.DoesNotContain("Alpha", fictive.Titres());
        Assert.DoesNotContain(catalogue.Files.Keys, chemin => chemin.Contains("Alpha"));
        Assert.False(catalogue.Covers.ContainsKey("a"));
        Assert.True(fictive.Existe("Emulateurs/Emu/Roms/Alpha/a.bin"));
        Assert.True(fictive.Contenu.List().Games.Single(jeu => jeu.Id == "a").Hidden);

        await fictive.ReafficherAsync("game:a");
        Assert.Contains("Alpha", fictive.Titres());
    }

    [Fact]
    public async Task Hidden_image_is_no_longer_used()
    {
        using var fictive = new BibliothequeFictive();
        await fictive.MasquerAsync("images:Console/Box - Front/Beta-01.png");

        var jeux = fictive.Bibliotheque.Get().Catalog.Games;
        Assert.False(jeux.Single(jeu => jeu.Title == "Beta").HasCover);
        Assert.True(jeux.Single(jeu => jeu.Title == "Beta 2").HasCover);
    }

    [Fact]
    public async Task Hidden_folder_covers_its_content_until_the_game_is_shown_again()
    {
        using var fictive = new BibliothequeFictive();
        await fictive.MasquerAsync("emulators:Emu/Roms/Alpha");
        Assert.DoesNotContain("Alpha", fictive.Titres());

        var elements = fictive.Contenu.Open("emulators", "Emu/Roms/Alpha").Items;
        Assert.All(elements, element => Assert.True(element.Hidden && element.Parent));

        await fictive.ReafficherAsync("game:a");
        Assert.Contains("Alpha", fictive.Titres());
    }

    [Fact]
    public async Task Hidden_emulator_is_no_longer_offered()
    {
        using var fictive = new BibliothequeFictive();
        await fictive.MasquerAsync("emulator:e");

        var catalogue = fictive.Bibliotheque.Get();
        Assert.Empty(catalogue.Emulators);
        Assert.Equal(5, catalogue.Games.Count);
        Assert.All(catalogue.Games.Values, jeu => Assert.Null(jeu.Launch));
        Assert.DoesNotContain("Emulateurs/Emu/emu.exe", catalogue.Files.Keys);
    }

    [Theory]
    [InlineData("emulators:")]
    [InlineData("game:inconnu")]
    public async Task Whole_places_and_unknown_items_cannot_be_hidden(string cle)
    {
        using var fictive = new BibliothequeFictive();

        await Assert.ThrowsAsync<RefusException>(() => fictive.MasquerAsync(cle));
    }

    [Fact]
    public async Task Hidden_files_vanish_from_shares_for_everyone()
    {
        using var fictive = new BibliothequeFictive();

        var demande = new ModificationRepertoire(
            "Docs",
            "",
            TypesRepertoire.Files,
            ApparencesRepertoire.Binder,
            Roles.Member,
            Roles.Admin
        );

        var repertoire = fictive.Repertoires.Save(null, demande);
        var cle = $"share:{repertoire.Id}:sous";
        Directory.CreateDirectory(Path.Combine(repertoire.Path, "sous"));
        File.WriteAllText(Path.Combine(repertoire.Path, "a.txt"), "a");
        File.WriteAllText(Path.Combine(repertoire.Path, "sous", "b.txt"), "b");

        await fictive.MasquerAsync(cle);

        var visibles = fictive.Repertoires.Open(repertoire.Id, IdentiteDossiers.DuRole(Roles.Founder), "").Items;
        Assert.Equal("a.txt", Assert.Single(visibles).Name);
        Assert.Throws<RefusException>(() => fictive.Repertoires.File_(repertoire.Id, IdentiteDossiers.DuRole(Roles.Founder), "sous/b.txt"));
        Assert.Throws<RefusException>(() => fictive.Repertoires.Folder(repertoire.Id, IdentiteDossiers.DuRole(Roles.Founder), "sous"));

        await fictive.ReafficherAsync(cle);
        Assert.Equal(2, fictive.Repertoires.Open(repertoire.Id, IdentiteDossiers.DuRole(Roles.Member), "").Items.Count);
    }

    // ---------- supprimer ----------
    [Fact]
    public void Inventory_deletes_nothing_and_needs_a_written_confirmation()
    {
        using var fictive = new BibliothequeFictive();
        var inventaire = fictive.Inventorier(true, "game:a");

        Assert.Equal(5, inventaire.Files);
        Assert.Null(inventaire.Problem);
        Assert.True(fictive.Existe("Emulateurs/Emu/Roms/Alpha/a.bin"));

        Assert.Throws<RefusException>(() =>
            fictive.Contenu.Delete(new ConfirmationSuppression(inventaire.Token, "supprimer"))
        );

        Assert.Throws<RefusException>(() =>
            fictive.Contenu.Delete(new ConfirmationSuppression("faux", GestionnaireContenu.MotDeConfirmation))
        );
    }

    [Fact]
    public async Task Deleting_a_game_removes_its_files_and_visuals()
    {
        using var fictive = new BibliothequeFictive();
        var inventaire = fictive.Inventorier(true, "game:a");
        await fictive.SupprimerAsync(inventaire);

        Assert.Empty(fictive.Contenu.Status.Failed);
        Assert.False(fictive.Existe("Emulateurs/Emu/Roms/Alpha"));
        Assert.False(fictive.Existe("Launchbox/Videos/Console/Alpha-01.mp4"));
        Assert.False(fictive.Existe("Launchbox/Images/Console/Fanart - Background/Japan/Alpha-02.jpg"));
        Assert.True(fictive.Existe("Emulateurs/Emu/Roms"));
        Assert.Equal(["Beta", "Beta 2", "Commun 1", "Commun 2"], fictive.Titres());

        // Un inventaire ne sert qu'une fois.
        await Assert.ThrowsAsync<RefusException>(() => fictive.SupprimerAsync(inventaire));
    }

    [Fact]
    public async Task Deleting_a_game_spares_a_similar_title()
    {
        using var fictive = new BibliothequeFictive();
        await fictive.SupprimerAsync(fictive.Inventorier(true, "game:b"));

        Assert.False(fictive.Existe("Emulateurs/Emu/Roms/b.rom"));
        Assert.False(fictive.Existe("Launchbox/Images/Console/Box - Front/Beta-01.png"));
        Assert.True(fictive.Existe("Emulateurs/Emu/Roms/b.sav.rom"));
        Assert.True(fictive.Existe("Launchbox/Images/Console/Box - Front/Beta 2-01.png"));
    }

    [Fact]
    public async Task Shared_file_stays_until_the_last_game_goes()
    {
        using var fictive = new BibliothequeFictive();
        var premier = fictive.Inventorier(false, "game:d");
        Assert.Contains(premier.Warnings, avertissement => avertissement.Contains("partagés"));

        await fictive.SupprimerAsync(premier);
        Assert.False(fictive.Existe("Emulateurs/Emu/Roms/c1.m3u"));
        Assert.True(fictive.Existe("Emulateurs/Emu/Roms/disque.bin"));

        await fictive.MasquerAsync("game:f");
        await fictive.SupprimerAsync(fictive.Inventorier(false, "game:f"));
        Assert.False(fictive.Existe("Emulateurs/Emu/Roms/disque.bin"));
        Assert.Empty(fictive.Config.Current.Hidden);
    }

    [Fact]
    public async Task Deleting_an_emulator_keeps_its_roms()
    {
        using var fictive = new BibliothequeFictive();
        var inventaire = fictive.Inventorier(false, "emulator:e");
        Assert.Contains(inventaire.Warnings, avertissement => avertissement.Contains(": 5."));

        await fictive.SupprimerAsync(inventaire);
        Assert.False(fictive.Existe("Emulateurs/Emu/emu.exe"));
        Assert.False(fictive.Existe("Emulateurs/Emu/lib/x.dll"));
        Assert.True(fictive.Existe("Emulateurs/Emu/Roms/b.rom"));
        Assert.Empty(fictive.Bibliotheque.Get().Emulators);
    }

    [Fact]
    public async Task Links_and_their_targets_are_never_deleted()
    {
        using var fictive = new BibliothequeFictive();
        fictive.Ecrire("Emulateurs/PC/Jeu/jeu.txt");
        fictive.Ecrire("Emulateurs/PC/Jeu/data/.cache");
        fictive.Ecrire("Secret/s.txt", "secret");
        await fictive.CreerLienAsync("Emulateurs/PC/Jeu/lien", "Secret");

        var inventaire = fictive.Inventorier(false, "emulators:PC");
        Assert.Contains(inventaire.Warnings, avertissement => avertissement.Contains("lien"));

        await fictive.SupprimerAsync(inventaire);
        Assert.True(fictive.Existe("Secret/s.txt"));
        Assert.False(fictive.Existe("Emulateurs/PC/Jeu/data"));
        Assert.False(fictive.Existe("Emulateurs/PC/Jeu/jeu.txt"));
        Assert.Throws<RefusException>(() => fictive.Inventorier(false, "emulators:PC/Jeu/lien/s.txt"));

        Directory.Delete(fictive.Chemin("Emulateurs/PC/Jeu/lien"));
    }

    [Fact]
    public async Task A_folder_swapped_for_a_link_after_the_inventory_is_not_followed()
    {
        using var fictive = new BibliothequeFictive();
        fictive.Ecrire("Emulateurs/PC/Jeu/s.txt");
        fictive.Ecrire("Secret/s.txt", "secret");
        var inventaire = fictive.Inventorier(false, "emulators:PC/Jeu");

        Directory.Delete(fictive.Chemin("Emulateurs/PC/Jeu"), true);
        await fictive.CreerLienAsync("Emulateurs/PC/Jeu", "Secret");
        await fictive.SupprimerAsync(inventaire);

        Assert.True(fictive.Existe("Secret/s.txt"));
        Assert.Single(fictive.Contenu.Status.Failed);

        Directory.Delete(fictive.Chemin("Emulateurs/PC/Jeu"));
    }

    [Theory]
    [InlineData("emulators:")]
    [InlineData("emulators:../Secret/s.txt")]
    [InlineData("emulators:Emu/../../Secret")]
    [InlineData("emulators:/etc")]
    [InlineData("emulators:Emu\\Roms")]
    [InlineData("launchbox:Data/Emulators.xml")]
    [InlineData("data:raxoshare.json")]
    [InlineData("nimporte")]
    public void Paths_outside_the_content_are_refused(string cle)
    {
        using var fictive = new BibliothequeFictive();
        fictive.Ecrire("Secret/s.txt", "secret");

        Assert.Throws<RefusException>(() => fictive.Inventorier(false, cle));
    }

    [Fact]
    public void A_folder_holding_another_place_is_refused()
    {
        using var fictive = new BibliothequeFictive();
        fictive.Ecrire("Emulateurs/Jeux/Mon Jeu/x.txt");
        fictive.Config.SetPlace(Emplacements.Games, fictive.Chemin("Emulateurs/Jeux"));

        Assert.Throws<RefusException>(() => fictive.Inventorier(false, "emulators:Jeux"));
        Assert.Equal(1, fictive.Inventorier(false, "games:Mon Jeu").Files);
    }

    // ---------- droits ----------
    HttpClient Connecter(string utilisateur, string role)
    {
        var motDePasse = MotsDePasseEssai.Pour(utilisateur);
        serveur.Store.AddUser(serveur.Founder(), new DemandeNouveauCompte(utilisateur, "", motDePasse, role));

        var jeton = serveur.Store.Login(new DemandeConnexion(utilisateur, motDePasse, "PC"))!.Token;

        var sansControle = new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true };

        var client = new HttpClient(sansControle) { BaseAddress = serveur.Address };
        client.DefaultRequestHeaders.Authorization = new("Bearer", jeton);

        return client;
    }

    [Fact]
    public async Task Admins_hide_but_only_founders_delete()
    {
        using var administrateur = Connecter("admin-contenu", Roles.Admin);
        using var membre = Connecter("membre-contenu", Roles.Member);

        var inventaire = await administrateur.PostAsJsonAsync(
            "api/admin/content/plan",
            new DemandeSuppression(["game:zip"], false)
        );

        Assert.Equal(HttpStatusCode.Forbidden, inventaire.StatusCode);

        var suppression = await administrateur.PostAsJsonAsync(
            "api/admin/content/delete",
            new ConfirmationSuppression("x", GestionnaireContenu.MotDeConfirmation)
        );

        Assert.Equal(HttpStatusCode.Forbidden, suppression.StatusCode);

        await administrateur.PostAsJsonAsync("api/admin/content/hide", new DemandeMasquage(["game:zip"], true));
        Assert.Equal(HttpStatusCode.NotFound, (await membre.GetAsync("api/games/zip")).StatusCode);

        await administrateur.PostAsJsonAsync("api/admin/content/hide", new DemandeMasquage(["game:zip"], false));
        Assert.Equal(HttpStatusCode.OK, (await membre.GetAsync("api/games/zip")).StatusCode);
    }

    [Theory]
    [InlineData("api/admin/content")]
    [InlineData("api/admin/content/folder?root=emulators")]
    [InlineData("api/admin/content/status")]
    public async Task Members_cannot_browse_the_content(string adresse)
    {
        using var membre = Connecter("membre-" + Guid.NewGuid().ToString("n")[..8], Roles.Member);

        Assert.Equal(HttpStatusCode.Forbidden, (await membre.GetAsync(adresse)).StatusCode);
    }
}
