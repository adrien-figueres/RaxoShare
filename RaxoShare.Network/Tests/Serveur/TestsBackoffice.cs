using System.IO.Compression;
using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using RaxoShare.Commun;
using RaxoShare.Network.Client;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

public class TestsBackoffice(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    static async Task VerifierRefus(HttpStatusCode code, Func<Task> action) =>
        Assert.Equal(code, (await Assert.ThrowsAsync<ErreurServeurException>(action)).Status);

    async Task<(ConnexionServeur Server, string Id)> Inscrire(string utilisateur, string role = Roles.Member)
    {
        essai.Store.AddUser(essai.Founder(), new(utilisateur, utilisateur, MotsDePasseEssai.Pour(utilisateur), role));

        var serveur = new ConnexionServeur(
            essai.Address,
            essai.Fingerprint,
            essai.Store.Login(new(utilisateur, MotsDePasseEssai.Pour(utilisateur), "PC-" + utilisateur))!.Token
        );

        return (serveur, (await serveur.MeAsync()).Id!);
    }

    [Fact]
    public async Task Forum_rights_follow_roles()
    {
        var (ana, _) = await Inscrire("ana");
        var (bob, _) = await Inscrire("bob");
        var (moderateur, _) = await Inscrire("mod", Roles.Moderator);
        var forum = (await ana.ForumsAsync())[0];
        var sujet = (await ana.CreateTopicAsync(forum.Id, new("Bonjour", "Premier message"))).Id;
        var reponse = (await bob.ReplyAsync(sujet, "Réponse")).Id;
        await VerifierRefus(HttpStatusCode.Forbidden, () => ana.EditPostAsync(reponse, "détourné"));
        await VerifierRefus(HttpStatusCode.Forbidden, () => ana.DeletePostAsync(reponse));
        await VerifierRefus(HttpStatusCode.Forbidden, () => bob.EditTopicAsync(sujet, new(Pinned: true)));
        await VerifierRefus(HttpStatusCode.BadRequest, () => bob.ReplyAsync(sujet, "   "));
        await bob.EditPostAsync(reponse, "Corrigé");
        var page = await ana.TopicAsync(sujet);
        Assert.Equal(["Premier message", "Corrigé"], page.Posts.Select(message => message.Text));

        Assert.True(
            page.Posts[1].Edited
                && !page.CanModerate
                && page.Posts[0].Mine
        );

        await moderateur.EditTopicAsync(sujet, new(Locked: true));
        await VerifierRefus(HttpStatusCode.Forbidden, () => bob.ReplyAsync(sujet, "trop tard"));
        await ana.ReportContentAsync(TypesSignalement.Post, reponse, "hors sujet");
        Assert.Equal(1, (await moderateur.MeAsync()).Reports);
        await VerifierRefus(HttpStatusCode.Forbidden, () => ana.ReportsAsync());

        await moderateur.CloseReportAsync(
            (await moderateur.ReportsAsync()).Single(signalement => signalement.Text == "Corrigé").Id,
            true
        );

        Assert.Single((await ana.TopicAsync(sujet)).Posts);
        await moderateur.DeletePostAsync((await ana.TopicAsync(sujet)).Posts[0].Id);
        await VerifierRefus(HttpStatusCode.NotFound, () => ana.TopicAsync(sujet));
    }

    [Fact]
    public async Task Login_can_be_changed_with_the_password()
    {
        var (nina, _) = await Inscrire("nina", Roles.Admin);
        await Inscrire("prise");
        Assert.Equal("nina", (await nina.StatusAsync()).Login);
        var session = essai.Store.Authenticate(essai.Store.Login(new("nina", MotsDePasseEssai.Pour("nina"), null))!.Token)!;
        Assert.Throws<RefusException>(() => essai.Store.ChangeLogin(session, new("nina2", "faux")));
        Assert.Throws<RefusException>(() => essai.Store.ChangeLogin(session, new("PRISE", MotsDePasseEssai.Pour("nina"))));
        Assert.Throws<RefusException>(() => essai.Store.ChangeLogin(session, new("  ", MotsDePasseEssai.Pour("nina"))));
        essai.Store.ChangeLogin(session, new("nina2", MotsDePasseEssai.Pour("nina")));
        Assert.Null(essai.Store.Login(new("nina", MotsDePasseEssai.Pour("nina"), null)));
        Assert.NotNull(essai.Store.Login(new("nina2", MotsDePasseEssai.Pour("nina"), null)));
        Assert.Equal("nina2", (await nina.StatusAsync()).Login); // l'appareil reste connecté
    }

    [Fact]
    public async Task Private_messages_stay_between_two_people()
    {
        var (cleo, cleoId) = await Inscrire("cleo");
        var (dan, danId) = await Inscrire("dan");
        var (eve, _) = await Inscrire("eve");
        var id = (await cleo.SendMessageAsync(danId, "secret")).Id;
        Assert.Equal(1, (await dan.MeAsync()).Unread);
        Assert.Empty(await eve.ConversationsAsync());
        Assert.Empty((await eve.ConversationAsync(cleoId)).Messages);
        await VerifierRefus(HttpStatusCode.NotFound, () => eve.ReportContentAsync(TypesSignalement.Message, id, ""));
        await VerifierRefus(HttpStatusCode.NotFound, () => cleo.ReportContentAsync(TypesSignalement.Message, id, ""));
        Assert.Equal("secret", (await dan.ConversationAsync(cleoId)).Messages.Single().Text);
        Assert.Equal(0, (await dan.MeAsync()).Unread);
        Assert.True((await cleo.ConversationAsync(danId)).Messages.Single().Read);
        using var invite = new ConnexionServeur(essai.Address, essai.Fingerprint, essai.Store.Guest(new("PC")).Token);
        await VerifierRefus(HttpStatusCode.Forbidden, () => invite.SendMessageAsync(danId, "x"));

        for (var i = 0; i < 11; i++)
        {
            await cleo.SendMessageAsync(danId, "rafale");
        }

        await VerifierRefus(HttpStatusCode.TooManyRequests, () => cleo.SendMessageAsync(danId, "de trop"));
    }

    [Fact]
    public async Task Only_founders_change_server_settings()
    {
        var (admin, _) = await Inscrire("chef", Roles.Admin);
        Assert.False((await admin.StatusAsync()).CanEditSettings);
        await VerifierRefus(HttpStatusCode.Forbidden, () => admin.SetPlaceAsync(Emplacements.Backups, essai.Dir));
        await VerifierRefus(HttpStatusCode.Forbidden, () => admin.SetBackupPlanAsync(new(true, 1, 1, 1, [])));
        var (membre, _) = await Inscrire("simple");
        await VerifierRefus(HttpStatusCode.Forbidden, () => membre.StatusAsync());
        await VerifierRefus(HttpStatusCode.Forbidden, () => membre.BackupsAsync());
        await VerifierRefus(HttpStatusCode.Forbidden, () => membre.SetCommunityAsync(new(false, false, false, 0)));

        Assert.Throws<RefusException>(() =>
            essai.Store.AddUser(
                essai.Store.Authenticate(essai.Store.Login(new("chef", MotsDePasseEssai.Pour("chef"), null))!.Token)!,
                new("intrus", "", MotsDePasseEssai.Pour("intrus"), Roles.Founder)
            )
        );
    }

    [Fact]
    public async Task Website_is_a_showcase_and_a_backoffice()
    {
        using var http = new HttpClient(
            new HttpClientHandler
            {
                AllowAutoRedirect = false,
                ServerCertificateCustomValidationCallback = (_, _, _, _) => true,
            }
        )
        {
            BaseAddress = essai.Address,
        };

        Assert.Contains("/download/launcher\"", await http.GetStringAsync("/"));
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/admin.html")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await http.GetAsync("/app.html")).StatusCode);

        using var telephone = new HttpRequestMessage(HttpMethod.Get, "/app.html")
        {
            Headers = { { "User-Agent", "Mozilla/5.0 RaxoShareAndroid" } },
        };

        Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(telephone)).StatusCode);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await http.GetAsync("/api/admin/backups/raxoshare-20260101-000000-auto.zip")).StatusCode
        );
    }

    static (
        DepotMembres Store,
        ConfigurationServeur Config,
        ServiceSauvegardes Backups,
        SessionCompte Founder,
        string Dir
    ) Alone()
    {
        var dossier = Directory.CreateTempSubdirectory("raxo-seul-").FullName;
        Directory.CreateDirectory(Path.Combine(dossier, "lib/Launchbox/Data/Platforms"));
        File.WriteAllText(Path.Combine(dossier, "lib/Launchbox/Data/Emulators.xml"), "<LaunchBox/>");
        Directory.CreateDirectory(Path.Combine(dossier, "lib/Emulateurs"));
        var config = new ConfigurationServeur(Path.Combine(dossier, "data"), Path.Combine(dossier, "lib"));
        var depot = new DepotMembres(Path.Combine(dossier, "data"), config);
        depot.Setup(new(depot.SetupCode, "chef", MotsDePasseEssai.Pour("fondateur")));

        return (
            depot,
            config,
            new(
                config,
                depot,
                new(
                    config.Place(Emplacements.Backups) + "-vitrine",
                    new(config, NullLogger<Bibliotheque>.Instance),
                    new(config, new(dossier)),
                    depot
                ),
                NullLogger<ServiceSauvegardes>.Instance
            ),
            depot.Authenticate(depot.Login(new("chef", MotsDePasseEssai.Pour("fondateur"), null))!.Token)!,
            dossier
        );
    }

    [Fact]
    public void Images_follow_their_folder_and_bad_folders_are_refused()
    {
        var (depot, config, _, fondateur, dossier) = Alone();
        var capture = depot.AddCapture(fondateur, Png, null, null);
        var face = depot.SetImage(fondateur, false, Png);
        var destination = Path.Combine(dossier, "captures");
        depot.SetPlace(fondateur, Emplacements.Captures, destination);
        Assert.Equal(Path.Combine(destination, capture), depot.MediaPath(capture));
        Assert.Equal(Path.Combine(dossier, "data", "media", face), depot.MediaPath(face));

        Assert.Throws<RefusException>(() =>
            depot.SetPlace(fondateur, Emplacements.Images, Path.Combine(dossier, "absent"))
        );

        Assert.Throws<RefusException>(() => depot.SetPlace(fondateur, Emplacements.LaunchBox, dossier));
        Assert.Throws<RefusException>(() => depot.SetPlace(fondateur, Emplacements.Images, "relatif"));

        Assert.Throws<RefusException>(() =>
            depot.SetPlace(fondateur, Emplacements.Backups, Path.Combine(dossier, "lib/Emulateurs/copies"))
        );

        // Le dossier parent est accepté pour LaunchBox.
        depot.SetPlace(fondateur, Emplacements.LaunchBox, Path.Combine(dossier, "lib"));
        Assert.Equal(Path.Combine(dossier, "lib", "Launchbox"), config.Place(Emplacements.LaunchBox));
        depot.SetPlace(fondateur, Emplacements.Captures, null);
        Assert.Equal(Path.Combine(dossier, "data", "media", capture), depot.MediaPath(capture));

        Assert.Equal(
            config.Place(Emplacements.Photos),
            new ConfigurationServeur(Path.Combine(dossier, "data"), Path.Combine(dossier, "lib")).Place(
                Emplacements.Photos
            )
        );

        Directory.Delete(dossier, true);
    }

    [Fact]
    public async Task Video_is_offered_when_the_library_has_one()
    {
        using var serveur = essai.Connect("video", out _);
        var jeux = (await serveur.CatalogAsync()).Games;
        Assert.True(jeux.Single(jeu => jeu.Id == "zip") is { HasVideo: true, HasManual: false });

        Assert.Equal(
            "film",
            File.ReadAllText(
                await serveur.DownloadExtraAsync("zip", ImagesJeu.Video, Path.Combine(essai.Dir, "extras"))
            )
        );

        await VerifierRefus(HttpStatusCode.NotFound, () =>
            serveur.DownloadExtraAsync("zip", ImagesJeu.Manual, essai.Dir)
        );
    }

    [Fact]
    public void Games_can_live_in_moved_folders()
    {
        var (depot, config, _, fondateur, dossier) = Alone();

        string Ecrire(string relatif)
        {
            var chemin = Path.Combine(dossier, relatif);
            Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
            File.WriteAllText(chemin, "x");
            return chemin;
        }

        Ecrire("ailleurs/Emus/Emu/emu.exe");
        Ecrire("ailleurs/Emus/Emu/Roms/a.rom");
        var entier = Ecrire("mes jeux/Console/Mon jeu/disque.iso");
        Ecrire("mes jeux/Console/Mon jeu/piste.bin");
        Ecrire("hors.iso");

        File.WriteAllText(
            Path.Combine(dossier, "lib/Launchbox/Data/Emulators.xml"),
            @"<LaunchBox><Emulator><ID>E</ID><Title>Emu</Title><ApplicationPath>..\Emulateurs\Emu\emu.exe</ApplicationPath></Emulator></LaunchBox>"
        );

        File.WriteAllText(
            Path.Combine(dossier, "lib/Launchbox/Data/Platforms/Console.xml"),
            $@"<LaunchBox>
            <Game><ID>A</ID><Title>A</Title><Platform>Console</Platform><Emulator>E</Emulator><ApplicationPath>..\Emulateurs\Emu\Roms\a.rom</ApplicationPath></Game>
            <Game><ID>B</ID><Title>B</Title><Platform>Console</Platform><Emulator>E</Emulator><ApplicationPath>{entier}</ApplicationPath></Game>
            <Game><ID>C</ID><Title>C</Title><Platform>Console</Platform><ApplicationPath>{Path.Combine(dossier, "hors.iso")}</ApplicationPath></Game></LaunchBox>"
        );

        depot.SetPlace(fondateur, Emplacements.Emulators, Path.Combine(dossier, "ailleurs/Emus"));
        depot.SetPlace(fondateur, Emplacements.Games, Path.Combine(dossier, "mes jeux"));
        var instantane = new Bibliotheque(config, NullLogger<Bibliotheque>.Instance).Get();
        Assert.Equal("Emulateurs/Emu/Roms/a.rom", instantane.Games["a"].MainFile);
        Assert.Equal("Emulateurs/Emu/emu.exe", instantane.Games["a"].Launch!.Exe);

        Assert.Equal(
            ["Jeux/Console/Mon jeu/disque.iso", "Jeux/Console/Mon jeu/piste.bin"],
            instantane.Games["b"].Files.Select(fichier => fichier.Path).Order()
        );

        Assert.False(instantane.Games.ContainsKey("c"));
        Directory.Delete(dossier, true);
    }

    [Fact]
    public void Backup_restores_everything_and_rotates()
    {
        var (depot, config, sauvegardes, fondateur, dossier) = Alone();
        File.WriteAllText(Path.Combine(dossier, "lib/Emulateurs/jeu.rom"), "rom");
        var capture = depot.AddCapture(fondateur, Png, null, null);
        var forum = depot.Forums(fondateur)[0].Id;
        depot.CreateTopic(fondateur, forum, new("Gardé", "texte"));
        sauvegardes.SetPlan(new(true, 4, 1, 2, [Emplacements.LaunchBox, Emplacements.Emulators]));
        sauvegardes.Run(ServiceSauvegardes.Manual, default);
        Assert.Null(sauvegardes.Status.Error);
        var dossierCourant = config.Place(Emplacements.Backups);

        Assert.Equal(
            "rom",
            File.ReadAllText(Path.Combine(dossierCourant, "contenu", Emplacements.Emulators, "jeu.rom"))
        );

        Assert.True(File.Exists(Path.Combine(dossierCourant, "contenu", Emplacements.LaunchBox, "Emulators.xml")));
        var nom = sauvegardes.Info().Files.Single().Name;

        using (var zip = ZipFile.OpenRead(Path.Combine(dossierCourant, nom)))
        {
            Assert.DoesNotContain(zip.Entries, entree => entree.Name.EndsWith(".pfx")); // la clé privée ne quitte pas le serveur
        }

        depot.RemoveCapture(fondateur, capture);
        depot.CreateTopic(fondateur, forum, new("Perdu", "texte"));
        depot.AddUser(fondateur, new("tard", "", MotsDePasseEssai.Pour("tard"), Roles.Member));
        sauvegardes.Restore(nom);
        Assert.Equal(["Gardé"], depot.Topics(fondateur, forum, 1).Topics.Select(sujet => sujet.Title));
        Assert.NotNull(depot.MediaPath(capture));
        Assert.Null(depot.Login(new("tard", MotsDePasseEssai.Pour("tard"), null)));
        Assert.Contains(sauvegardes.Info().Files, sauvegarde => sauvegarde.Kind == ServiceSauvegardes.Safety);
        Assert.Throws<RefusException>(() => sauvegardes.Find("..\\data\\raxoshare.json"));

        foreach (var jour in new[] { "20260101", "20260102", "20260103" })
        {
            File.WriteAllText(Path.Combine(dossierCourant, $"raxoshare-{jour}-040000-auto.zip"), "");
        }

        sauvegardes.Run(ServiceSauvegardes.Auto, default);
        Assert.Equal(2, sauvegardes.Info().Files.Count(sauvegarde => sauvegarde.Kind == ServiceSauvegardes.Auto));
        Assert.Contains(sauvegardes.Info().Files, sauvegarde => sauvegarde.Kind == ServiceSauvegardes.Manual);
        Directory.Delete(dossier, true);
    }

    [Fact]
    public void Backup_schedule()
    {
        static DateTimeOffset Moment(int jour, int heure) =>
            new(new DateTime(2026, 6, jour, heure, 0, 0, DateTimeKind.Local));

        var plan = new PlanSauvegarde(true, 4, 1, 7, []);
        Assert.Equal(Moment(11, 4), ServiceSauvegardes.Next(plan, null, Moment(10, 12)));
        Assert.Equal(Moment(10, 4), ServiceSauvegardes.Next(plan, null, Moment(10, 1)));
        Assert.Equal(Moment(11, 4), ServiceSauvegardes.Next(plan, Moment(10, 4), Moment(1, 0)));
        Assert.Equal(Moment(17, 4), ServiceSauvegardes.Next(plan with { EveryDays = 7 }, Moment(10, 23), Moment(1, 0)));
        Assert.Null(ServiceSauvegardes.Next(plan with { Enabled = false }, null, Moment(10, 1)));
    }

    [Fact]
    public void Installer_wins_over_older_network_settings()
    {
        var dossier = Directory.CreateTempSubdirectory("raxo-reseau-").FullName;
        new ConfigurationServeur(dossier, dossier, 8443).SetNetwork(new(9000, true));
        Assert.Equal(new(9000, true), new ConfigurationServeur(dossier, dossier, 8443).Network);
        Assert.Equal(new(9100, false), new ConfigurationServeur(dossier, dossier, 9100).Network);
        Directory.Delete(dossier, true);
    }
}
