using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using RaxoShare.Commun;
using RaxoShare.Network.Client;
using RaxoShare.Network.Serveur;
using SkiaSharp;

namespace RaxoShare.Network.Tests;

public class TestsServices(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    sealed class Net(Func<HttpRequestMessage, HttpResponseMessage> reponse) : HttpMessageHandler
    {
        public readonly List<string> Asked = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            lock (Asked)
            {
                Asked.Add(r.RequestUri!.ToString());
            }

            return Task.FromResult(reponse(r));
        }
    }

    static HttpResponseMessage Ok(byte[] corps) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(corps) };

    static HttpResponseMessage Ok(string json) => Ok(Encoding.UTF8.GetBytes(json));

    static HttpResponseMessage Vers(string adresse) =>
        new(HttpStatusCode.Redirect) { Headers = { Location = new(adresse) }, Content = new ByteArrayContent([]) };

    static byte[] ArchiverZip(params (string Name, string Text)[] fichiers)
    {
        var memoire = new MemoryStream();

        using (var archive = new ZipArchive(memoire, ZipArchiveMode.Create, true))
        {
            foreach (var (nom, titre) in fichiers)
            {
                using var sortie = new StreamWriter(archive.CreateEntry(nom).Open());
                sortie.Write(titre);
            }
        }

        return memoire.ToArray();
    }

    static string DossierTemporaire() => Directory.CreateTempSubdirectory("raxo-services-").FullName;

    static async Task<AdministrationEmulateur> AttendreFin(GestionnaireEmulateurs emulateurs, string id)
    {
        for (var i = 0; i < 200 && emulateurs.List().Single(emulateur => emulateur.Id == id).Running; i++)
        {
            await Task.Delay(50);
        }

        return emulateurs.List().Single(emulateur => emulateur.Id == id);
    }

    static Net GitHub(
        byte[] paquet,
        string? empreinte = null,
        string redirection = "https://release-assets.githubusercontent.com/x"
    ) =>
        new(requete =>
            requete.RequestUri!.Host switch
            {
                "api.github.com" => Ok(
                    JsonSerializer.Serialize(
                        new
                        {
                            tag_name = "v0.83.1",
                            assets = new[]
                            {
                                new
                                {
                                    name = "dosbox-staging-windows-x64-v0.83.1.zip",
                                    size = paquet.Length,
                                    digest = empreinte ?? "sha256:" + Convert.ToHexStringLower(SHA256.HashData(paquet)),
                                },
                            },
                        }
                    )
                ),
                "github.com" => Vers(redirection),
                "release-assets.githubusercontent.com" => Ok(paquet),
                _ => throw new InvalidOperationException("hôte inattendu contacté"),
            }
        );

    [Fact]
    public async Task Emulator_comes_from_github_with_a_verified_checksum()
    {
        var dossier = DossierTemporaire();

        var paquet = ArchiverZip(
            ("dosbox-staging-v0.83.1/dosbox.exe", "MZ"),
            ("dosbox-staging-v0.83.1/lisez.txt", "x")
        );

        using (
            var outils = new GestionnaireEmulateurs(
                dossier,
                NullLogger<GestionnaireEmulateurs>.Instance,
                GitHub(paquet)
            )
        )
        {
            Assert.Null(outils.Installed(IdentifiantsEmulateurs.DosBox));
            outils.Install(IdentifiantsEmulateurs.DosBox);
            var emulateur = await AttendreFin(outils, IdentifiantsEmulateurs.DosBox);
            Assert.Null(emulateur.Error);

            Assert.Equal(
                ("0.83.1", "dosbox-staging-v0.83.1/dosbox.exe"),
                (emulateur.Installed!.Version, emulateur.Installed.Exe)
            );

            Assert.Equal(
                emulateur.Installed.Sha256,
                Convert.ToHexStringLower(
                    SHA256.HashData(File.ReadAllBytes(outils.File_(IdentifiantsEmulateurs.DosBox)))
                )
            );
        }

        using (var relance = new GestionnaireEmulateurs(dossier, NullLogger<GestionnaireEmulateurs>.Instance))
        {
            Assert.NotNull(relance.Installed(IdentifiantsEmulateurs.DosBox));
            relance.Remove(IdentifiantsEmulateurs.DosBox);
            Assert.Null(relance.Installed(IdentifiantsEmulateurs.DosBox));
        }

        Directory.Delete(dossier, true);
    }

    [Theory]
    [InlineData("sha256:0000000000000000000000000000000000000000000000000000000000000000", null, "empreinte")]
    [InlineData("", null, "empreinte")]
    [InlineData(null, "https://malveillant.example/x", "inattendue")]
    [InlineData(null, "http://github.com/x", "inattendue")]
    public async Task Altered_or_redirected_packages_are_rejected(string? empreinte, string? redirection, string motif)
    {
        var dossier = DossierTemporaire();

        using var outils = new GestionnaireEmulateurs(
            dossier,
            NullLogger<GestionnaireEmulateurs>.Instance,
            GitHub(
                ArchiverZip(("d/dosbox.exe", "MZ")),
                empreinte,
                redirection ?? "https://release-assets.githubusercontent.com/x"
            )
        );

        outils.Install(IdentifiantsEmulateurs.DosBox);
        var emulateur = await AttendreFin(outils, IdentifiantsEmulateurs.DosBox);
        Assert.Contains(motif, emulateur.Error);
        Assert.Null(emulateur.Installed);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(dossier, "emulateurs")));
        Directory.Delete(dossier, true);
    }

    [Fact]
    public async Task Packages_cannot_write_outside_their_folder()
    {
        var dossier = DossierTemporaire();

        using var outils = new GestionnaireEmulateurs(
            dossier,
            NullLogger<GestionnaireEmulateurs>.Instance,
            GitHub(ArchiverZip(("d/dosbox.exe", "MZ"), ("../dehors.txt", "x")))
        );

        outils.Install(IdentifiantsEmulateurs.DosBox);
        Assert.Contains("anormal", (await AttendreFin(outils, IdentifiantsEmulateurs.DosBox)).Error);
        Directory.Delete(dossier, true);
    }

    [Fact]
    public void Arcade_plan_brings_the_parent_and_bios()
    {
        var dossier = DossierTemporaire();
        Directory.CreateDirectory(Path.Combine(dossier, "data/emulateurs"));

        File.WriteAllText(
            Path.Combine(dossier, "data/emulateurs/mame-jeux.json"),
            JsonSerializer.Serialize(
                new Dictionary<string, JeuArcade>
                {
                    ["clone"] = new("Mon jeu (Japon)", "1996", "Moi", ["parent", "bios", "puce"], true),
                    ["parent"] = new("Mon jeu", "1996", "Moi", ["bios"], true),
                    ["bios"] = new("Système", null, null, [], false),
                }
            )
        );

        File.WriteAllText(
            Path.Combine(dossier, "data/emulateurs/index.json"),
            JsonSerializer.Serialize(
                new Dictionary<string, EmulateurInstalle> { ["mame"] = new("mame", "MAME", "0.289", 1, "", "mame.exe") }
            )
        );

        File.WriteAllText(Path.Combine(dossier, "data/emulateurs/mame-0.289.paquet"), "x");
        var config = new ConfigurationServeur(Path.Combine(dossier, "data"), Path.Combine(dossier, "lib"));

        using var outils = new GestionnaireEmulateurs(
            Path.Combine(dossier, "data"),
            NullLogger<GestionnaireEmulateurs>.Instance
        );

        var partages = new GestionnaireRepertoires(config, new MagasinVisuels(Path.Combine(dossier, "data")), outils);

        var repertoire = partages.Save(
            null,
            new(
                "Arcade",
                "",
                TypesRepertoire.Games,
                ApparencesRepertoire.Box,
                Roles.Member,
                "",
                null,
                IdentifiantsEmulateurs.Mame
            )
        );

        foreach (var nom in new[] { "clone.zip", "parent.zip", "bios.zip", "autre.zip" })
        {
            File.WriteAllText(Path.Combine(repertoire.Path, nom), "x");
        }

        Directory.CreateDirectory(Path.Combine(repertoire.Path, "clone"));
        File.WriteAllText(Path.Combine(repertoire.Path, "clone", "disque.chd"), "x");
        var plan = partages.Plan(repertoire.Id, IdentiteDossiers.DuRole(Roles.Member), "clone.zip");

        Assert.Equal(
            ["bios.zip", "clone.zip", "clone/disque.chd", "parent.zip"],
            plan.Files.Select(fichier => fichier.Path).Order()
        );

        Assert.Equal(["puce"], plan.Missing);
        Assert.Equal(("clone", "Mon jeu (Japon)"), (plan.Rom, plan.Title));
        Assert.Throws<RefusException>(() => partages.Plan(repertoire.Id, IdentiteDossiers.DuRole(Roles.Member), "autre.zip"));
        Assert.Throws<RefusException>(() => partages.Plan(repertoire.Id, IdentiteDossiers.DuRole(Roles.Member), "bios.zip"));
        Assert.Throws<RefusException>(() => partages.Plan(repertoire.Id, IdentiteDossiers.DuRole(Roles.Guest), "clone.zip"));
        Assert.Throws<RefusException>(() => partages.Plan(repertoire.Id, IdentiteDossiers.DuRole(Roles.Member), "../data/server.pfx"));

        Assert.Contains(partages.Missing(), cible =>
            cible is { Title: "Mon jeu (Japon)", Group: "Arcade", Rom: "clone" }
        );

        Assert.DoesNotContain(partages.Missing(), cible => cible.Rom == "bios");

        Assert.Throws<RefusException>(() =>
            partages.Save(
                null,
                new(
                    "Photos",
                    "",
                    TypesRepertoire.Images,
                    ApparencesRepertoire.Film,
                    Roles.Member,
                    "",
                    null,
                    IdentifiantsEmulateurs.Mame
                )
            )
        );

        Directory.Delete(dossier, true);
    }

    // ---------- RetroAchievements ----------
    [Theory]
    [InlineData("Sony Playstation 2", "PlayStation 2", true)]
    [InlineData("Sony Playstation", "PlayStation 2", false)]
    [InlineData("Sony PSP", "PlayStation Portable", true)]
    [InlineData("Nintendo DS", "Nintendo DS", true)]
    [InlineData("Nintendo DS", "Nintendo DSi", false)]
    [InlineData("Nintendo GameCube", "GameCube", true)]
    [InlineData("Nintendo Wii", "Wii", true)]
    [InlineData("Nintendo Wii", "Wii U", false)]
    [InlineData("Super Nintendo Entertainment System", "SNES/Super Famicom", true)]
    [InlineData("Sega Genesis", "Genesis/Mega Drive", true)]
    [InlineData("Nintendo Game Boy", "Game Boy Advance", false)]
    [InlineData("Nintendo 3DS", "Nintendo DS", false)]
    public void Consoles_are_matched(string miens, string leurs, bool identiques) =>
        Assert.Equal(identiques, ServiceRetroAchievements.SameConsole(miens, leurs));

    [Fact]
    public void Games_are_matched_by_exact_title()
    {
        (int, string)[] jeux =
        [
            (1, "~Hack~ Zelda"),
            (2, "Legend of Zelda, The: Phantom Hourglass"),
            (3, "Pokemon HeartGold Version | Pokemon SoulSilver Version"),
            (4, "Ratchet & Clank"),
            (5, "Ratchet & Clank [Subset - Bonus]"),
        ];

        Assert.Equal(2, ServiceRetroAchievements.Match(jeux, "The Legend of Zelda: Phantom Hourglass"));
        Assert.Equal(3, ServiceRetroAchievements.Match(jeux, "Pokémon SoulSilver Version"));
        Assert.Equal(4, ServiceRetroAchievements.Match(jeux, "Ratchet and Clank (Europe)"));
        Assert.Equal(ServiceVisuels.TitleKey("The Big Deal"), ServiceVisuels.TitleKey("Big Deal, The"));
        Assert.NotEqual(ServiceVisuels.TitleKey("Les Sims"), ServiceVisuels.TitleKey("Les Sims 2"));
        Assert.Null(ServiceRetroAchievements.Match(jeux, "Zelda"));
        Assert.Null(ServiceRetroAchievements.Match(jeux, "Ratchet & Clank 2"));
    }

    [Fact]
    public async Task Achievements_follow_the_linked_member_and_the_key_stays_secret()
    {
        var dossier = DossierTemporaire();

        var badge = SKImage
            .FromBitmap(new SKBitmap(64, 64))
            .Encode(SKEncodedImageFormat.Png, 90)
            .ToArray();

        var reseau = new Net(requete =>
            requete.RequestUri!.AbsolutePath switch
            {
                _ when requete.RequestUri.Host == "retroachievements.org"
                        && !requete.RequestUri.Query.Contains("y=clesecrete123") => new(HttpStatusCode.Unauthorized)
                {
                    Content = new StringContent("{}"),
                },
                "/API/API_GetUserProfile.php" when requete.RequestUri.Query.Contains("u=Ana") => Ok(
                    """{"User":"Ana","TotalPoints":100,"TotalSoftcorePoints":20}"""
                ),
                "/API/API_GetUserProfile.php" => Ok("""{"User":null}"""),
                "/API/API_GetConsoleIDs.php" => Ok("""[{"ID":18,"Name":"Nintendo DS"}]"""),
                "/API/API_GetGameList.php" => Ok("""[{"ID":7,"Title":"Mon Jeu"}]"""),
                "/API/API_GetGameInfoAndUserProgress.php" => Ok(
                    """{"Title":"Mon Jeu","Achievements":{"1":{"ID":1,"Title":"Fin","Description":"Finir","Points":10,"BadgeName":"250336","DisplayOrder":2,"DateEarned":"2016-03-12 17:47:29"},"2":{"ID":2,"Title":"Début","Points":5,"BadgeName":"../x","DisplayOrder":1}}}"""
                ),
                "/API/API_GetGameExtended.php" => Ok("""{"Title":"Mon Jeu","Achievements":[]}"""),
                "/Badge/250336.png" => Ok(badge),
                _ => new(HttpStatusCode.NotFound) { Content = new StringContent("") },
            }
        );

        using var retro = new ServiceRetroAchievements(dossier, reseau);
        var jeu = new InfosJeu("g", "Mon jeu", "Nintendo DS", null, null, null, null, 1, null, false);
        Assert.Null(await retro.GameAsync(jeu, "m1", default));
        Assert.Null(await retro.BadgeAsync("250336", default));
        Assert.Empty(reseau.Asked); // rien de réglé : rien n'est contacté
        await Assert.ThrowsAsync<RefusException>(() => retro.SetAsync(new("Ana", "mauvaisecle1"), default));
        Assert.False(retro.Admin().Ready);
        await retro.SetAsync(new("Ana", "clesecrete123"), default);
        await Assert.ThrowsAsync<RefusException>(() => retro.LinkAsync("m1", "Inconnu", default));
        await Assert.ThrowsAsync<RefusException>(() => retro.LinkAsync("m1", "Ana&y=x", default));
        await retro.LinkAsync("m1", "Ana", default);
        var jeuCourant = (await retro.GameAsync(jeu, "m1", default))!;
        Assert.Equal(("Ana", 2), (jeuCourant.User, jeuCourant.Achievements.Count));

        Assert.True(
            jeuCourant.Achievements[0] is { Title: "Fin", Hardcore: false, Badge: "250336" } succes
                && succes.Earned!.Value.Year == 2016
        );

        Assert.Equal("", jeuCourant.Achievements[1].Badge);
        Assert.Null((await retro.GameAsync(jeu, "m2", default))!.User);
        Assert.Null(await retro.GameAsync(jeu with { Title = "Autre" }, "m1", default));
        Assert.NotNull(await retro.BadgeAsync("250336", default));
        Assert.Null(await retro.BadgeAsync("../x", default));

        (bool Available, string? User, int Points) progressionLue;

        if ((await retro.MeAsync("m1", default)) is var progression)
        {
            progressionLue = (progression.Available, progression.User, progression.Points);
        }
        else
        {
            progressionLue = default;
        }

        Assert.Equal((true, "Ana", 120), progressionLue);

        Assert.DoesNotContain("clesecrete", JsonSerializer.Serialize(retro.Admin()));
        Directory.Delete(dossier, true);
    }

    // ---------- EmuMovies ----------
    [Fact]
    public async Task EmuMovies_finds_the_right_region_and_hides_its_token()
    {
        var dossier = DossierTemporaire();
        using var image = new SKBitmap(300, 400);
        var photo = image.Encode(SKEncodedImageFormat.Jpeg, 80).ToArray();

        var reseau = new Net(requete =>
        {
            var requeteCourante = Uri.UnescapeDataString(requete.RequestUri!.Query);

            static HttpResponseMessage Data(params string[] donnees) =>
                Ok(
                    JsonSerializer.Serialize(
                        new
                        {
                            message = "found",
                            returnStatus = true,
                            data = donnees,
                        }
                    )
                );

            return requete.RequestUri.AbsolutePath switch
            {
                "/api/Systems" => Data("Nintendo_DS", "Microsoft_DOS", "Arcade"),
                "/api/Media/MediaTypes" => Data("Box", "Logos", "Snap"),
                "/api/Media/MediaSets" => Data("default"),
                "/api/Media/MediaList" when requeteCourante.Contains("Arcade") => Data("clone.png"),
                "/api/Media/MediaList" => Data(
                    "Mon Jeu (USA).jpg",
                    "Mon Jeu (Europe) (En,Fr).jpg",
                    "Mon Jeu 2 (USA).jpg"
                ),
                "/api/User/authenticate" => Ok("""{"returnStatus":true,"data":{"accessToken":"jeton-emumovies"}}"""),
                "/api/Media/Download"
                    when requeteCourante.Contains("accessToken=jeton-emumovies")
                        && requete.Headers.Authorization?.Parameter == "cle" => Ok(photo),
                _ => new(HttpStatusCode.BadRequest) { Content = new StringContent("{}") },
            };
        });

        var config = new ConfigurationServeur(Path.Combine(dossier, "data"), dossier);
        var media = new MagasinVisuels(Path.Combine(dossier, "data"));

        using var fournisseurs = new ServiceVisuels(
            Path.Combine(dossier, "data"),
            media,
            new GestionnaireRepertoires(config, media),
            new Bibliotheque(config, NullLogger<Bibliotheque>.Instance),
            NullLogger<ServiceVisuels>.Instance,
            reseau
        );

        fournisseurs.Set(
            "emumovies",
            new(
                true,
                new()
                {
                    ["key"] = "cle",
                    ["user"] = "moi",
                    ["password"] = MotsDePasseEssai.Pour("emumovies"),
                }
            )
        );

        await fournisseurs.TestAsync("emumovies", default);
        Assert.Empty(await fournisseurs.SearchAsync(TypesRepertoire.Games, "Mon jeu", default)); // sans console, pas de recherche au hasard
        var trouve = await fournisseurs.SearchAsync(TypesRepertoire.Games, "Mon jeu", default, "Nintendo DS");
        Assert.Equal(["Mon Jeu", "Mon Jeu 2"], trouve.Select(candidat => candidat.Title));
        await fournisseurs.ApplyAsync("game:a", trouve[0].Token, default);

        Assert.Contains(reseau.Asked, adresse =>
            Uri.UnescapeDataString(adresse).Contains("filename=Mon Jeu (Europe) (En,Fr).jpg")
        );

        Assert.True(media.Get("game:a") is { Cover: not null, Logo: not null, Shots.Count: 1 });

        Assert.Equal(
            "Mon jeu (Japon)",
            Assert
                .Single(
                    await fournisseurs.SearchAsync(TypesRepertoire.Games, "Mon jeu (Japon)", default, "Arcade", "clone")
                )
                .Title
        );

        Assert.DoesNotContain("jeton-emumovies", JsonSerializer.Serialize(trouve));
        Directory.Delete(dossier, true);
    }

    [Fact]
    public async Task Only_founders_manage_services()
    {
        essai.Store.AddUser(essai.Founder(), new("chef-serv", "", MotsDePasseEssai.Pour("chef"), Roles.Admin));

        using var chef = new ConnexionServeur(
            essai.Address,
            essai.Fingerprint,
            essai.Store.Login(new("chef-serv", MotsDePasseEssai.Pour("chef"), "PC"))!.Token
        );

        Assert.Equal(IdentifiantsEmulateurs.All, (await chef.ToolsAsync()).Select(emulateur => emulateur.Id));

        Assert.Equal(
            HttpStatusCode.Forbidden,
            (
                await Assert.ThrowsAsync<ErreurServeurException>(() =>
                    chef.InstallToolAsync(IdentifiantsEmulateurs.Mame)
                )
            ).Status
        );

        Assert.False((await chef.RetroMeAsync()).Available);
        Assert.Null(await chef.RetroGameAsync("zip"));
        using var invite = new ConnexionServeur(essai.Address, essai.Fingerprint, essai.Store.Guest(new("PC")).Token);

        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await Assert.ThrowsAsync<ErreurServeurException>(() => invite.LinkRetroAsync("Ana"))).Status
        );

        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await Assert.ThrowsAsync<ErreurServeurException>(() => invite.ToolsAsync())).Status
        );
    }
}
