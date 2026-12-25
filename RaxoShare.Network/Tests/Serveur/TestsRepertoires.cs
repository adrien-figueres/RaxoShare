using System.IO.Compression;
using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using RaxoShare.Commun;
using RaxoShare.Network.Client;
using RaxoShare.Network.Serveur;
using SkiaSharp;

namespace RaxoShare.Network.Tests;

public class TestsRepertoires(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    static async Task VerifierRefus(HttpStatusCode code, Func<Task> action) =>
        Assert.Equal(code, (await Assert.ThrowsAsync<ErreurServeurException>(action)).Status);

    static byte[] Photo(int largeur, int hauteur, SKEncodedImageFormat format = SKEncodedImageFormat.Jpeg)
    {
        using var image = new SKBitmap(largeur, hauteur);
        image.Erase(SKColors.Tomato);
        using var donnees = image.Encode(format, 90);
        return donnees.ToArray();
    }

    ConnexionServeur Inscrire(string utilisateur, string role)
    {
        essai.Store.AddUser(essai.Founder(), new(utilisateur, utilisateur, MotsDePasseEssai.Pour(utilisateur), role));

        return new(
            essai.Address,
            essai.Fingerprint,
            essai.Store.Login(new(utilisateur, MotsDePasseEssai.Pour(utilisateur), "PC-" + utilisateur))!.Token
        );
    }

    string FichierTemporaire(string nom, byte[] donnees)
    {
        var chemin = Path.Combine(essai.Dir, "envois", nom);
        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
        File.WriteAllBytes(chemin, donnees);
        return chemin;
    }

    [Fact]
    public async Task A_new_directory_receives_shows_and_returns_files()
    {
        using var boss = essai.Connect("nas", out _);

        var id = (
            await boss.CreateShareAsync(
                new("Photos : été", "", TypesRepertoire.Images, ApparencesRepertoire.Film, Roles.Member, Roles.Member)
            )
        ).Path;

        using var ana = Inscrire("ana-nas", Roles.Member);
        var photo = FichierTemporaire("plage.jpg", Photo(900, 600));
        Assert.Equal("plage.jpg", await ana.UploadShareAsync(id, "", photo));
        Assert.Equal("plage (2).jpg", await ana.UploadShareAsync(id, "", photo)); // jamais remplacé
        var dossier = (await ana.NewShareFolderAsync(id, "", "Noël")).Path;
        await ana.UploadShareAsync(id, dossier, photo);
        var elements = (await ana.ShareItemsAsync(id, "")).Items;
        Assert.Equal(["Noël", "plage (2).jpg", "plage.jpg"], elements.Select(element => element.Name));

        using (var petit = SKBitmap.Decode(await ana.ShareThumbAsync(id, "plage.jpg", 320)))
        {
            Assert.Equal((320, 213), (petit.Width, petit.Height));
        }

        var copie = await ana.DownloadShareAsync(id, elements[2], Path.Combine(essai.Dir, "recu"));
        Assert.Equal(File.ReadAllBytes(photo), File.ReadAllBytes(copie));

        using (
            var zip = ZipFile.OpenRead(await ana.DownloadShareAsync(id, elements[0], Path.Combine(essai.Dir, "recu")))
        )
        {
            Assert.Equal("Noël/plage.jpg", Assert.Single(zip.Entries).FullName);
        }

        Assert.Equal("Fêtes", (await ana.RenameShareItemAsync(id, dossier, "Fêtes")).Path);
        await VerifierRefus(HttpStatusCode.Forbidden, () => ana.DeleteShareItemAsync(id, "plage.jpg"));
        await VerifierRefus(HttpStatusCode.Conflict, () => boss.DeleteShareItemAsync(id, "Fêtes")); // pas vide
        await boss.DeleteShareItemAsync(id, "plage.jpg");
        var chemin = (await boss.AdminSharesAsync()).Single(repertoire => repertoire.Id == id).Path;
        await boss.RemoveShareAsync(id);
        Assert.True(File.Exists(Path.Combine(chemin, "plage (2).jpg"))); // retirer un répertoire garde ses fichiers
        await VerifierRefus(HttpStatusCode.NotFound, () => ana.ShareItemsAsync(id, ""));
    }

    [Fact]
    public async Task Rights_are_enforced()
    {
        using var boss = essai.Connect("droits", out _);

        var secret = (
            await boss.CreateShareAsync(
                new("Privé", "", TypesRepertoire.Files, ApparencesRepertoire.Binder, Roles.Admin, Roles.Admin)
            )
        ).Path;

        var ouvrir = (
            await boss.CreateShareAsync(
                new("Lecture", "", TypesRepertoire.Files, ApparencesRepertoire.Binder, Roles.Guest, "")
            )
        ).Path;

        using var bob = Inscrire("bob-nas", Roles.Member);
        using var chef = Inscrire("chef-nas", Roles.Admin);
        using var invite = new ConnexionServeur(essai.Address, essai.Fingerprint, essai.Store.Guest(new("PC")).Token);
        Assert.DoesNotContain(await bob.SharesAsync(), repertoire => repertoire.Id == secret);
        Assert.Contains(await invite.SharesAsync(), repertoire => repertoire.Id == ouvrir && !repertoire.CanWrite);
        await VerifierRefus(HttpStatusCode.NotFound, () => bob.ShareItemsAsync(secret, ""));
        await VerifierRefus(HttpStatusCode.Forbidden, () => boss.NewShareFolderAsync(ouvrir, "", "x"));

        await VerifierRefus(HttpStatusCode.Forbidden, () =>
            chef.CreateShareAsync(new("Non", "", TypesRepertoire.Files, ApparencesRepertoire.Binder, Roles.Member, ""))
        );

        await VerifierRefus(HttpStatusCode.Forbidden, () => bob.AdminSharesAsync());

        await VerifierRefus(HttpStatusCode.BadRequest, () =>
            boss.CreateShareAsync(
                new("Incohérent", "", TypesRepertoire.Files, ApparencesRepertoire.Binder, Roles.Admin, Roles.Member)
            )
        );
    }

    [Fact]
    public async Task Nothing_leaves_a_directory()
    {
        var dossier = Path.Combine(essai.Dir, "partage");
        Directory.CreateDirectory(Path.Combine(dossier, "sous"));
        File.WriteAllText(Path.Combine(dossier, "sous", "ok.txt"), "ok");
        File.WriteAllText(Path.Combine(dossier, ".cache"), "non");
        File.WriteAllText(Path.Combine(essai.Dir, "dehors.txt"), "secret");
        using var boss = essai.Connect("chemins", out _);

        var id = (
            await boss.CreateShareAsync(
                new(
                    "Dossier",
                    "",
                    TypesRepertoire.Files,
                    ApparencesRepertoire.Binder,
                    Roles.Member,
                    Roles.Admin,
                    dossier
                )
            )
        ).Path;

        Assert.Equal(["sous"], (await boss.ShareItemsAsync(id, "")).Items.Select(element => element.Name));

        foreach (
            var erreur in new[]
            {
                "../dehors.txt",
                "sous/../../dehors.txt",
                "..\\dehors.txt",
                "sous//ok.txt",
                "/sous",
                ".cache",
                "C:/Windows",
                "sous/ok.txt::$DATA",
                "sous/ok.txt.",
                Path.Combine(essai.Dir, "dehors.txt"),
            }
        )
        {
            var element = new ElementRepertoire("x", erreur, TypesElement.Document, 0, default, false, "");
            await VerifierRefus(HttpStatusCode.NotFound, () => boss.DownloadShareAsync(id, element, essai.Dir));
            await VerifierRefus(HttpStatusCode.NotFound, () => boss.DeleteShareItemAsync(id, erreur));
            await VerifierRefus(HttpStatusCode.NotFound, () => boss.NewShareFolderAsync(id, erreur, "x"));
        }

        // Un nom ne peut pas non plus changer de dossier.
        Assert.Equal("_.._x", (await boss.NewShareFolderAsync(id, "", "../.._x")).Path);

        // Les données du serveur ne se partagent pas.
        foreach (
            var erreurCourante in new[]
            {
                Path.Combine(essai.Dir, "data"),
                essai.Dir,
                Path.Combine(essai.Dir, "data", "media"),
                "relatif",
                Path.Combine(essai.Dir, "absent"),
            }
        )
        {
            await VerifierRefus(HttpStatusCode.BadRequest, () =>
                boss.CreateShareAsync(
                    new("Non", "", TypesRepertoire.Files, ApparencesRepertoire.Binder, Roles.Member, "", erreurCourante)
                )
            );
        }
    }

    [Fact]
    public async Task Links_are_ignored()
    {
        var dossier = Path.Combine(essai.Dir, "liens");
        Directory.CreateDirectory(dossier);
        Directory.CreateDirectory(Path.Combine(essai.Dir, "cible"));
        File.WriteAllText(Path.Combine(essai.Dir, "cible", "secret.txt"), "secret");
        var lien = Path.Combine(dossier, "lien");

        if (OperatingSystem.IsWindows())
        {
            using var processus = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(
                    "cmd.exe",
                    $"/c mklink /J \"{lien}\" \"{Path.Combine(essai.Dir, "cible")}\""
                )
                {
                    CreateNoWindow = true,
                }
            )!;

            await processus.WaitForExitAsync();
        }
        else
        {
            Directory.CreateSymbolicLink(lien, Path.Combine(essai.Dir, "cible"));
        }

        Assert.True(Directory.Exists(lien));
        using var boss = essai.Connect("liens", out _);

        var id = (
            await boss.CreateShareAsync(
                new("Liens", "", TypesRepertoire.Files, ApparencesRepertoire.Binder, Roles.Member, "", dossier)
            )
        ).Path;

        Assert.Empty((await boss.ShareItemsAsync(id, "")).Items);
        await VerifierRefus(HttpStatusCode.NotFound, () => boss.ShareItemsAsync(id, "lien"));
        Directory.Delete(lien);
    }

    [Fact]
    public async Task Web_pages_are_never_displayed()
    {
        using var boss = essai.Connect("web", out _);

        var id = (
            await boss.CreateShareAsync(
                new("Web", "", TypesRepertoire.Files, ApparencesRepertoire.Binder, Roles.Guest, Roles.Admin)
            )
        ).Path;

        await boss.UploadShareAsync(id, "", FichierTemporaire("piege.html", "<script>alert(1)</script>"u8.ToArray()));
        await boss.UploadShareAsync(id, "", FichierTemporaire("piege.svg", "<svg/>"u8.ToArray()));

        using var http = new HttpClient(
            new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true }
        )
        {
            BaseAddress = essai.Address,
        };

        http.DefaultRequestHeaders.Authorization = new(
            "Bearer",
            essai.Store.Login(new(ServeurEssai.User, ServeurEssai.Password, "web2"))!.Token
        );

        foreach (var nom in new[] { "piege.html", "piege.svg" })
        {
            var reponse = await http.GetAsync($"api/shares/{id}/file?path={nom}&show=true");
            Assert.Equal("application/octet-stream", reponse.Content.Headers.ContentType!.MediaType);
            Assert.Equal("attachment", reponse.Content.Headers.ContentDisposition!.DispositionType);
        }

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await http.GetAsync($"api/shares/{id}/thumb?path=piege.svg")).StatusCode
        );
    }

    // ---------- services de visuels ----------
    sealed class Fake(Func<HttpRequestMessage, (HttpStatusCode, byte[])> reponse) : HttpMessageHandler
    {
        public readonly List<string> Asked = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            lock (Asked)
            {
                Asked.Add(r.RequestUri!.ToString());
            }

            var (code, corps) = reponse(r);
            return Task.FromResult(new HttpResponseMessage(code) { Content = new ByteArrayContent(corps) });
        }
    }

    static (
        ServiceVisuels Providers,
        Bibliotheque Library,
        MagasinVisuels Media,
        GestionnaireRepertoires Shares,
        string Dir
    ) Alone(HttpMessageHandler reseau)
    {
        var dossier = Directory.CreateTempSubdirectory("raxo-visuels-").FullName;
        string bibliotheque = Path.Combine(dossier, "lib");
        string donnees = Path.Combine(dossier, "data");
        Directory.CreateDirectory(Path.Combine(bibliotheque, "Launchbox/Data/Platforms"));
        Directory.CreateDirectory(Path.Combine(bibliotheque, "Emulateurs/Emu/Roms"));
        File.WriteAllText(Path.Combine(bibliotheque, "Emulateurs/Emu/Roms/a.rom"), "x");
        File.WriteAllText(Path.Combine(bibliotheque, "Launchbox/Data/Emulators.xml"), "<LaunchBox/>");

        File.WriteAllText(
            Path.Combine(bibliotheque, "Launchbox/Data/Platforms/Console.xml"),
            @"<LaunchBox><Game><ID>A</ID><Title>Pokémon : l'aventure</Title><Platform>Console</Platform><ApplicationPath>..\Emulateurs\Emu\Roms\a.rom</ApplicationPath></Game></LaunchBox>"
        );

        var config = new ConfigurationServeur(donnees, bibliotheque);
        var media = new MagasinVisuels(donnees);
        var bibliothequeCourante = new Bibliotheque(config, NullLogger<Bibliotheque>.Instance, media);
        var partages = new GestionnaireRepertoires(config, media);

        return (
            new(donnees, media, partages, bibliothequeCourante, NullLogger<ServiceVisuels>.Instance, reseau),
            bibliothequeCourante,
            media,
            partages,
            dossier
        );
    }

    [Fact]
    public async Task Visuals_are_found_downloaded_and_shown()
    {
        var reseau = new Fake(requete =>
            requete.RequestUri!.AbsolutePath switch
            {
                var chemin when chemin.Contains("autocomplete") => (
                    HttpStatusCode.OK,
                    """{"success":true,"data":[{"id":1,"name":"Autre jeu"},{"id":7,"name":"Pokemon: L'Aventure","release_date":946684800}]}"""u8.ToArray()
                ),
                var chemin when chemin.Contains("/grids/") => (
                    HttpStatusCode.OK,
                    """{"data":[{"url":"https://cdn2.steamgriddb.com/grid/a.png"}]}"""u8.ToArray()
                ),
                var chemin when chemin.Contains("/heroes/") => (
                    HttpStatusCode.OK,
                    """{"data":[{"url":"https://malveillant.example/x.png"}]}"""u8.ToArray()
                ),
                var chemin when chemin.Contains("/logos/") => (HttpStatusCode.NotFound, "{}"u8.ToArray()),
                "/grid/a.png" => (HttpStatusCode.OK, Photo(600, 900, SKEncodedImageFormat.Png)),
                _ => (HttpStatusCode.InternalServerError, []),
            }
        );

        var (fournisseurs, bibliotheque, media, _, dossier) = Alone(reseau);
        Assert.False(bibliotheque.Get().Catalog.Games.Single().HasCover);
        Assert.Throws<RefusException>(fournisseurs.Start); // rien d'activé : rien n'est contacté
        await Assert.ThrowsAsync<RefusException>(() => fournisseurs.SearchAsync(TypesRepertoire.Games, "x", default));
        Assert.Throws<RefusException>(() => fournisseurs.Set("steamgriddb", new(true, null)));
        Assert.Empty(reseau.Asked);

        fournisseurs.Set("steamgriddb", new(true, new() { ["key"] = "cle-secrete" }));
        fournisseurs.Start();

        for (var i = 0; i < 200 && fournisseurs.Status.Running; i++)
        {
            await Task.Delay(50);
        }

        Assert.Equal(
            (1, 1, 1, null),
            (fournisseurs.Status.Total, fournisseurs.Status.Done, fournisseurs.Status.Found, fournisseurs.Status.Error)
        );

        Assert.DoesNotContain(reseau.Asked, adresse => adresse.Contains("malveillant")); // hôte inattendu : jamais contacté
        var instantane = bibliotheque.Get();
        Assert.True(instantane.Catalog.Games.Single() is { HasCover: true, Year: "2000", HasBackdrop: false });
        Assert.StartsWith(Path.Combine(dossier, "data"), instantane.Covers["a"]); // la bibliothèque LaunchBox reste intacte
        Assert.Empty(fournisseurs.Missing());
        Assert.DoesNotContain("cle-secrete", System.Text.Json.JsonSerializer.Serialize(fournisseurs.List()));
        media.Remove(MagasinVisuels.GameKey("a"));
        Assert.False(bibliotheque.Get().Catalog.Games.Single().HasCover);
        fournisseurs.Dispose();
        Directory.Delete(dossier, true);
    }

    [Fact]
    public async Task Films_get_a_poster_and_keep_it_when_renamed()
    {
        var reseau = new Fake(requete =>
            requete.RequestUri!.Host switch
            {
                "api.themoviedb.org" when requete.Headers.Authorization?.Parameter != "jeton" => (
                    HttpStatusCode.Unauthorized,
                    "{}"u8.ToArray()
                ),
                "api.themoviedb.org" => (
                    HttpStatusCode.OK,
                    Encoding.UTF8.GetBytes(
                        """{"results":[{"media_type":"person","id":3,"name":"Le Film"},{"media_type":"movie","id":5,"title":"Le Film","release_date":"1999-05-01","overview":"Résumé","poster_path":"/p.jpg","backdrop_path":null}]}"""
                    )
                ),
                _ => (
                    HttpStatusCode.OK,
                    requete.RequestUri.AbsolutePath.EndsWith("/p.jpg") ? Photo(500, 750) : "pas une image"u8.ToArray()
                ),
            }
        );

        var (fournisseurs, _, _, partages, dossier) = Alone(reseau);

        var repertoire = partages.Save(
            null,
            new("Films", "", TypesRepertoire.Videos, ApparencesRepertoire.Vhs, Roles.Member, Roles.Admin)
        );

        File.WriteAllText(Path.Combine(repertoire.Path, "Le.Film.1999.1080p.mkv"), "film");
        fournisseurs.Set("tmdb", new(true, new() { ["token"] = "faux" }));
        await Assert.ThrowsAsync<RefusException>(() => fournisseurs.TestAsync("tmdb", default));
        fournisseurs.Set("tmdb", new(true, new() { ["token"] = "jeton" }));
        fournisseurs.Set("tmdb", new(true, new() { ["token"] = "" })); // vide : la clé est gardée
        await fournisseurs.TestAsync("tmdb", default);

        var cible = Assert.Single(fournisseurs.Missing(), cibleCourante =>
            cibleCourante.Kind == TypesRepertoire.Videos
        );

        var trouve = Assert.Single(await fournisseurs.SearchAsync(TypesRepertoire.Videos, "Le Film", default));
        await fournisseurs.ApplyAsync(cible.Key, trouve.Token, default);
        var element = Assert.Single(partages.Open(repertoire.Id, IdentiteDossiers.DuRole(Roles.Member), "").Items);
        Assert.True(element is { HasThumb: true, Title: "Le Film", Year: "1999", Notes: "Résumé" });
        partages.Rename(repertoire.Id, IdentiteDossiers.DuRole(Roles.Admin), element.Path, "Film.mkv");

        Assert.True(
            Assert.Single(partages.Open(repertoire.Id, IdentiteDossiers.DuRole(Roles.Member), "").Items) is { Name: "Film.mkv", HasThumb: true }
        );

        await Assert.ThrowsAsync<RefusException>(() => fournisseurs.ApplyAsync(cible.Key, "inconnu", default));
        fournisseurs.Dispose();
        Directory.Delete(dossier, true);
    }

    [Theory]
    [InlineData("Le.Film.1999.1080p.BluRay", "Le Film", "1999")]
    [InlineData("Jeu (Europe) [FR]", "Jeu", null, false)]
    [InlineData("2001 L'Odyssée (1968)", "2001 L'Odyssée", "1968")]
    [InlineData("1942", "1942", null)]
    [InlineData("FIFA 2005", "FIFA 2005", null, false)]
    [InlineData("Jeu (2005)", "Jeu", "2005", false)]
    public void Titles_are_cleaned(string nom, string titre, string? annee, bool pellicule = true) =>
        Assert.Equal((titre, annee), ServiceVisuels.Clean(nom, pellicule));

    [Theory]
    [InlineData("a/b\\c:d", "a_b_c_d")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("fin. . ", "fin")]
    public void Names_are_cleaned(string nom, string propre) =>
        Assert.Equal(propre, GestionnaireRepertoires.CleanName(nom));
}
