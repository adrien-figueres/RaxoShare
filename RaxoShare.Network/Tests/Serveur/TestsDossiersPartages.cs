using RaxoShare.Commun;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

/// <summary>
/// Bibliothèque et dossiers ajoutés se partagent de la même façon : tout est ouvert, sauf ce qui est masqué.
/// </summary>
public class TestsDossiersPartages
{
    static async Task<BibliothequeFictive> AvecDossierDeJeuxAsync()
    {
        var fictive = new BibliothequeFictive();
        fictive.EcrireProgramme("Mes jeux/Petit Jeu/petitjeu.exe");
        fictive.Ecrire("Mes jeux/Petit Jeu/niveau.dat");
        fictive.Ecrire("Mes jeux/vacances.jpg");
        fictive.Ecrire("Mes jeux/disque.iso");
        fictive.Config.SetPlace(Emplacements.Games, fictive.Chemin("Mes jeux"));
        await fictive.DossierJeux.Rescan();

        return fictive;
    }

    static ModificationRepertoire Reglage(string type, string apparence, string lecture, string? chemin = null)
    {
        return new ModificationRepertoire("Essai", "", type, apparence, lecture, "", chemin);
    }

    static void VerifierRefus(int statut, Action action)
    {
        Assert.Equal(statut, Assert.Throws<RefusException>(action).Status);
    }

    [Fact]
    public async Task Library_folders_are_shared_with_everyone_by_default()
    {
        using var fictive = await AvecDossierDeJeuxAsync();

        var partages = fictive
            .Repertoires
            .List(IdentiteDossiers.DuRole(Roles.Guest))
            .Select(partage => partage.Id)
            .ToList();

        // Le dossier des notices n'existe pas ici : il n'apparaît pas.
        Assert.Equal([Emplacements.Games, Emplacements.Emulators, Emplacements.Images, Emplacements.Videos], partages);
    }

    [Fact]
    public async Task A_games_folder_may_hold_any_file()
    {
        using var fictive = await AvecDossierDeJeuxAsync();

        var elements = fictive
            .Repertoires
            .Open(Emplacements.Games, IdentiteDossiers.DuRole(Roles.Guest), "")
            .Items
            .Select(element => element.Name)
            .ToList();

        Assert.Equal(["Petit Jeu", "disque.iso", "vacances.jpg"], elements);
        Assert.True(fictive.Repertoires.File_(Emplacements.Games, IdentiteDossiers.DuRole(Roles.Guest), "disque.iso").Exists);
        Assert.Equal(2, fictive.Repertoires.Folder(Emplacements.Games, IdentiteDossiers.DuRole(Roles.Guest), "Petit Jeu").Files.Count);
    }

    [Fact]
    public async Task Hidden_game_cannot_be_opened_through_its_folder()
    {
        using var fictive = await AvecDossierDeJeuxAsync();
        var jeu = fictive.Contenu.Open(Emplacements.Games, "").Items.Single(element => element.Game is not null);
        Assert.Equal("game:" + jeu.Game, jeu.Key);

        await fictive.MasquerAsync(jeu.Key);
        await fictive.MasquerAsync("game:a");

        Assert.DoesNotContain(fictive.Repertoires.Open(Emplacements.Games, IdentiteDossiers.DuRole(Roles.Founder), "").Items, element =>
            element.Name == "Petit Jeu"
        );

        VerifierRefus(404, () => fictive.Repertoires.File_(Emplacements.Games, IdentiteDossiers.DuRole(Roles.Founder), "Petit Jeu/niveau.dat"));

        VerifierRefus(404, () =>
            fictive.Repertoires.File_(Emplacements.Emulators, IdentiteDossiers.DuRole(Roles.Founder), "Emu/Roms/Alpha/a.bin")
        );

        Assert.True(
            fictive.Contenu.Open(Emplacements.Games, "").Items.Single(element => element.Name == "Petit Jeu").Hidden
        );

        await fictive.ReafficherAsync(jeu.Key);
        Assert.True(fictive.Repertoires.File_(Emplacements.Games, IdentiteDossiers.DuRole(Roles.Guest), "Petit Jeu/niveau.dat").Exists);
    }

    [Fact]
    public async Task Showing_a_folder_again_also_shows_the_games_inside()
    {
        using var fictive = new BibliothequeFictive();
        await fictive.MasquerAsync("game:a");
        await fictive.ReafficherAsync("emulators:Emu/Roms/Alpha");

        Assert.Contains("Alpha", fictive.Titres());
        Assert.True(fictive.Repertoires.File_(Emplacements.Emulators, IdentiteDossiers.DuRole(Roles.Guest), "Emu/Roms/Alpha/a.bin").Exists);
    }

    [Fact]
    public async Task Games_of_an_added_folder_join_the_library()
    {
        using var fictive = new BibliothequeFictive();
        fictive.EcrireProgramme("Autres/Fusee/fusee.exe");

        var partage = fictive.Repertoires.Save(
            null,
            Reglage(TypesRepertoire.Games, ApparencesRepertoire.Box, Roles.Guest, fictive.Chemin("Autres"))
        );

        await fictive.DossierJeux.Rescan();

        var jeu = Assert.Single(fictive.Bibliotheque.Get().Games.Values, jeu => jeu.Game.Title == "Fusee");
        Assert.Equal(fictive.Chemin("Autres/Fusee/fusee.exe"), fictive.Bibliotheque.FullOf(jeu.MainFile));
        Assert.True(File.Exists(fictive.Bibliotheque.Get().Files[jeu.MainFile]));

        // Un dossier réservé aux membres garde ses jeux pour lui.
        fictive.Repertoires.Save(partage.Id, Reglage(TypesRepertoire.Games, ApparencesRepertoire.Box, Roles.Member));
        await fictive.DossierJeux.Rescan();
        Assert.DoesNotContain("Fusee", fictive.Titres());
    }

    [Fact]
    public async Task Shared_games_can_be_downloaded_as_files_or_archives()
    {
        using var fictive = await AvecDossierDeJeuxAsync();

        Assert.Contains(fictive.Repertoires.Open(Emplacements.Games, IdentiteDossiers.DuRole(Roles.Guest), "").Items, element =>
            element.Name == "Petit Jeu"
        );

        Assert.True(fictive.Repertoires.File_(Emplacements.Games, IdentiteDossiers.DuRole(Roles.Founder), "Petit Jeu/petitjeu.exe").Exists);
        var archive = fictive.Repertoires.Folder(Emplacements.Games, IdentiteDossiers.DuRole(Roles.Founder), "Petit Jeu");
        Assert.Equal("Petit Jeu", archive.Name);
        Assert.Contains(archive.Files, fichier => fichier.Entry == "Petit Jeu/petitjeu.exe");
        Assert.True(fictive.Repertoires.File_(Emplacements.Games, IdentiteDossiers.DuRole(Roles.Guest), "vacances.jpg").Exists);
    }

    [Fact]
    public void Restricted_folder_stays_closed_inside_an_open_one()
    {
        using var fictive = new BibliothequeFictive();
        fictive.Ecrire("Emulateurs/Prive/secret.txt");

        var prive = fictive.Repertoires.Save(
            null,
            Reglage(
                TypesRepertoire.Files,
                ApparencesRepertoire.Binder,
                Roles.Founder,
                fictive.Chemin("Emulateurs/Prive")
            )
        );

        Assert.DoesNotContain(fictive.Repertoires.Open(Emplacements.Emulators, IdentiteDossiers.DuRole(Roles.Guest), "").Items, element =>
            element.Name == "Prive"
        );

        VerifierRefus(404, () => fictive.Repertoires.File_(Emplacements.Emulators, IdentiteDossiers.DuRole(Roles.Guest), "Prive/secret.txt"));
        Assert.True(fictive.Repertoires.File_(prive.Id, IdentiteDossiers.DuRole(Roles.Founder), "secret.txt").Exists);
    }

    [Fact]
    public void Library_folder_keeps_its_settings_and_follows_its_place()
    {
        using var fictive = new BibliothequeFictive();

        fictive.Repertoires.Save(
            Emplacements.Images,
            new ModificationRepertoire(
                "Pochettes",
                "",
                TypesRepertoire.Images,
                ApparencesRepertoire.Film,
                Roles.Member,
                ""
            )
        );

        Assert.DoesNotContain(fictive.Repertoires.List(IdentiteDossiers.DuRole(Roles.Guest)), partage => partage.Id == Emplacements.Images);

        fictive.Ecrire("Ailleurs/photo.png");
        fictive.Config.SetPlace(Emplacements.Images, fictive.Chemin("Ailleurs"));

        var partage = fictive.Repertoires.Admin().Single(partage => partage.Id == Emplacements.Images);
        Assert.Equal(("Pochettes", fictive.Chemin("Ailleurs")), (partage.Name, partage.Path));
        Assert.Empty(fictive.Config.Shares); // la bibliothèque ne compte pas deux fois
    }

    [Fact]
    public void Server_data_is_never_shared_with_a_wide_place()
    {
        using var fictive = new BibliothequeFictive();
        fictive.Config.SetPlace(Emplacements.Emulators, fictive.Chemin(".."));

        Assert.DoesNotContain(fictive.Config.DossiersPartages, partage => partage.Id == Emplacements.Emulators);
        VerifierRefus(404, () => fictive.Repertoires.Open(Emplacements.Emulators, IdentiteDossiers.DuRole(Roles.Founder), ""));
    }
}
