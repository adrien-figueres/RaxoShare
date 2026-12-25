using System.Net;
using RaxoShare.Commun;
using RaxoShare.Network.Client;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

public class TestsCommunaute(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    ConnexionServeur Avec(ReponseConnexion reponse) => new(essai.Address, essai.Fingerprint, reponse.Token);

    ReponseConnexion Inscrire(string utilisateur, string? appareil = null) =>
        essai.Store.Register(
            new(
                essai.Store.Admin(essai.Founder()).Invite,
                utilisateur,
                utilisateur.ToUpper(),
                "mot de passe " + utilisateur,
                appareil
            )
        );

    static async Task<HttpStatusCode> VerifierRefus(Func<Task> action) =>
        (await Assert.ThrowsAsync<ErreurServeurException>(action)).Status;

    [Fact]
    public async Task Guests_browse_but_cannot_install_or_have_a_profile()
    {
        using var anonyme = new ConnexionServeur(essai.Address, essai.Fingerprint, null);
        using var invite = Avec(await anonyme.GuestAsync("PC-SECRET"));
        var moi = await invite.MeAsync();
        Assert.True(moi is { Guest: true, Id: null, CanInstall: false });
        Assert.NotEmpty((await invite.CatalogAsync()).Games);
        Assert.Equal(HttpStatusCode.Forbidden, await VerifierRefus(() => invite.GameAsync("zip")));

        Assert.Equal(
            HttpStatusCode.Forbidden,
            await VerifierRefus(() => invite.OpenFileAsync("Emulateurs/Emu/emu.exe", 0, default))
        );

        Assert.Equal(HttpStatusCode.Forbidden, await VerifierRefus(() => invite.AdminAsync()));
        Assert.Equal(HttpStatusCode.Forbidden, await VerifierRefus(() => invite.SetImageAsync(false, Png)));
        var communaute = await invite.CommunityAsync();

        Assert.Contains(communaute.Online, presence =>
            presence.Guest
            && presence.Name == moi.Name
            && presence.Launcher
        );

        Assert.DoesNotContain("PC-SECRET", System.Text.Json.JsonSerializer.Serialize(communaute));

        essai.Store.SetAdmin(essai.Founder(), new(true, true));
        Assert.Equal("Jeu zip", (await invite.GameAsync("zip")).Game.Title);
        essai.Store.SetAdmin(essai.Founder(), new(false, false));
        Assert.Equal(HttpStatusCode.Unauthorized, await VerifierRefus(() => invite.MeAsync()));
        essai.Store.SetAdmin(essai.Founder(), new(true, false));
    }

    [Fact]
    public async Task Theme_belongs_to_the_account_and_follows_it_on_every_device()
    {
        using var ines = Avec(Inscrire("ines", "PC-1"));
        Assert.Equal(ThemesDisponibles.Default, (await ines.MeAsync()).Theme);

        foreach (var id in ThemesDisponibles.All)
        {
            await ines.SetThemeAsync(id);
        }

        await ines.SetThemeAsync("xmb");
        using var autre = Avec(essai.Store.Login(new("ines", "mot de passe ines", "PC-2"))!);
        Assert.Equal("xmb", (await autre.MeAsync()).Theme);
        Assert.Equal(HttpStatusCode.BadRequest, await VerifierRefus(() => ines.SetThemeAsync("../pirate")));
        Assert.Equal("xmb", (await ines.MeAsync()).Theme);

        using var anonyme = new ConnexionServeur(essai.Address, essai.Fingerprint, null);
        using var invite = Avec(await anonyme.GuestAsync("PC-3"));
        Assert.Null((await invite.MeAsync()).Theme);
        Assert.Equal(HttpStatusCode.Forbidden, await VerifierRefus(() => invite.SetThemeAsync("xmb")));
    }

    [Fact]
    public async Task Members_need_an_invitation_and_only_control_their_own_devices()
    {
        Assert.Throws<RefusException>(() => essai.Store.Register(new("FAUX", "lea", "Léa", "mot de passe long", null)));
        using var lea = Avec(Inscrire("lea", "PC-LEA"));
        Assert.Throws<RefusException>(() => Inscrire("LEA"));
        Assert.Equal("LEA", (await lea.MeAsync()).Name);
        Assert.Equal(HttpStatusCode.Forbidden, await VerifierRefus(() => lea.AdminAsync()));
        using var proprietaire = essai.Connect("PC-ADRIEN", out var appareil);
        var session = essai.Store.Authenticate(essai.Store.Login(new("lea", "mot de passe lea", null))!.Token)!;
        Assert.Equal(["PC-LEA"], essai.Store.Devices(session).Select(appareilCourant => appareilCourant.Name));

        Assert.Equal(
            404,
            Assert
                .Throws<RefusException>(() => essai.Store.Send(session, appareil, new(TypesCommande.Uninstall, "zip")))
                .Status
        );

        Assert.Equal(404, Assert.Throws<RefusException>(() => essai.Store.RemoveDevice(session, appareil)).Status);
    }

    [Fact]
    public async Task Profile_shows_hours_history_achievements_captures_and_showcases()
    {
        using var tom = Avec(Inscrire("tom", "PC-TOM"));
        var id = (await tom.MeAsync()).Id!;
        var debut = DateTimeOffset.UtcNow.AddHours(-5);

        List<Partie> envoyes =
        [
            new("a", "zip", debut, 7200),
            new("b", "zip", debut.AddHours(2), 3600),
            new("c", "inconnu", debut, 60),
            new("d", "zip", debut, -5),
        ];

        await tom.SendSessionsAsync(envoyes, default);
        await tom.SendSessionsAsync(envoyes, default); // un renvoi ne compte pas deux fois
        var capture = (await tom.PublishCaptureAsync(Png, "zip", "Victoire")).Media;

        await tom.EditProfileAsync(
            new(
                "Tom <b>",
                "Salut",
                Palette.Colors[2],
                true,
                true,
                [new("games", "Favoris", ["zip"]), new("captures", "Mes images", [capture]), new("pirate", "x", [])]
            )
        );

        using var lecteur = essai.Connect("vue", out _);
        var profil = await lecteur.ProfileAsync(id);
        Assert.Equal((10800L, 2, 2), (profil.Seconds, profil.Games.Single().Count, profil.History.Count));

        Assert.Equal(
            ["first", "photo", "decorator"],
            profil.Achievements.Where(succes => succes.Unlocked is not null).Select(succes => succes.Id)
        );

        Assert.Equal("Jeu zip", profil.Captures.Single().GameTitle);
        Assert.Equal(2, profil.Showcases.Count);
        Assert.Equal(Png, await lecteur.MediaAsync(capture));

        Assert.Contains((await lecteur.CommunityAsync()).Games, statistiques =>
            statistiques is { GameId: "zip", Seconds: 10800 }
        );

        // Vie privée : l'activité et la présence disparaissent pour les autres, pas pour soi.
        await tom.EditProfileAsync(new("Tom", "", Palette.Colors[2], false, false, []));
        profil = await lecteur.ProfileAsync(id);

        Assert.True(
            profil
                is {
                    ActivityHidden: true,
                    Seconds: 0,
                    Online: false,
                    Games.Count: 0,
                    History.Count: 0,
                    Achievements.Count: 0
                }
        );

        var communaute = await lecteur.CommunityAsync();
        Assert.DoesNotContain(communaute.Online, presence => presence.UserId == id);
        Assert.Equal(0, communaute.Members.Single(membre => membre.Id == id).Seconds);
        Assert.Equal(10800, (await tom.ProfileAsync(id)).Seconds);

        await tom.DeleteCaptureAsync(capture);
        Assert.Equal(HttpStatusCode.NotFound, await VerifierRefus(() => lecteur.MediaAsync(capture)));
    }

    [Fact]
    public async Task Game_art_is_served_by_name_only()
    {
        using var serveur = essai.Connect("art", out _);
        var jeux = (await serveur.CatalogAsync()).Games;

        Assert.True(
            jeux.Single(jeu => jeu.Id == "zip")
                is { HasBackdrop: true, HasLogo: true, Shots: 2, HasSpine: true, HasBack: true }
        );

        Assert.True(
            jeux.Single(jeu => jeu.Id == "cue")
                is { HasBackdrop: false, HasLogo: false, Shots: 0, HasSpine: false, HasBack: false }
        );

        async Task<string> LireAsync(string nom) =>
            System.Text.Encoding.UTF8.GetString(await serveur.ArtAsync("zip", nom));

        Assert.Equal(
            ["fond", "logo fr", "capture", "fond 2"],
            [
                await LireAsync("background"),
                await LireAsync("logo"),
                await LireAsync("shot-0"),
                await LireAsync("shot-1"),
            ]
        );

        foreach (var erreur in new[] { "shot-2", "..%2F..%2FData%2FEmulators.xml" })
        {
            Assert.Equal(HttpStatusCode.NotFound, await VerifierRefus(() => serveur.ArtAsync("zip", erreur)));
        }
    }

    [Fact]
    public async Task Uploads_must_really_be_images()
    {
        using var serveur = essai.Connect("img", out _);

        Assert.Equal(
            HttpStatusCode.BadRequest,
            await VerifierRefus(() => serveur.SetImageAsync(false, "<script>alert(1)</script>"u8.ToArray()))
        );

        Assert.Equal(
            HttpStatusCode.RequestEntityTooLarge,
            await VerifierRefus(() => serveur.PublishCaptureAsync(new byte[DepotMembres.MaxImageBytes + 1], null, ""))
        );

        Assert.Equal(HttpStatusCode.NotFound, await VerifierRefus(() => serveur.MediaAsync("../raxoshare.json")));
    }

    [Fact]
    public void Version_0_1_data_is_migrated_and_backed_up()
    {
        var dossier = Path.Combine(essai.Dir, "ancien");
        Directory.CreateDirectory(dossier);
        var fichier = Path.Combine(dossier, "raxoshare.json");
        // Compte et machine écrits par la version 0.1 (empreintes calculées avec le mot de passe « mot de passe test
        // »).
        var sel = new byte[16];

        var empreinte = Convert.ToBase64String(
            System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(
                "mot de passe test",
                sel,
                210_000,
                System.Security.Cryptography.HashAlgorithmName.SHA512,
                32
            )
        );

        var jeton = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData("jeton"u8));

        File.WriteAllText(
            fichier,
            $$"""{"Account":{"User":"adrien","Salt":"{{Convert.ToBase64String(sel)}}","Hash":"{{empreinte}}"},"Sessions":[{"Hash":"{{jeton}}","DeviceId":"d1","Expires":null}],"Devices":[{"Id":"d1","Name":"PC","LastSeen":null,"State":null,"Pending":[]}]}"""
        );

        var depot = new DepotMembres(dossier);
        Assert.False(depot.NeedsSetup);
        Assert.NotNull(depot.Login(new("Adrien", "mot de passe test", null)));
        var session = depot.Authenticate("jeton")!;
        Assert.Equal(Roles.Founder, depot.Me(session).Role);
        Assert.Equal("PC", Assert.Single(depot.Devices(session)).Name);
        Assert.True(File.Exists(fichier + ".v0.1.bak"));

        Assert.Equal(
            Roles.Founder,
            new DepotMembres(dossier).Me(new DepotMembres(dossier).Authenticate("jeton")!).Role
        );
    }

    [Fact]
    public async Task Play_time_is_measured_and_kept_until_sent()
    {
        var dossier = Path.Combine(essai.Dir, "suivi");

        using (var suivi = new SuiviParties(dossier))
        {
            // Un programme refermé aussitôt n'est pas une partie.
            suivi.Start(new("cmd.exe", "/c exit") { CreateNoWindow = true }, "zip", "Jeu zip");

            for (var i = 0; i < 100 && suivi.PlayingId is not null; i++)
            {
                await Task.Delay(50);
            }

            Assert.Null(suivi.PlayingId);
            Assert.Empty(suivi.Unsent());
            suivi.Start(new("ping.exe", "-n 40 127.0.0.1") { CreateNoWindow = true }, "zip", "Jeu zip");
            Assert.Throws<InvalidOperationException>(() => suivi.Start(new("cmd.exe"), "cue", "Autre"));
            await Task.Delay(16_000);
        }

        using var relance = new SuiviParties(dossier);
        Assert.InRange(Assert.Single(relance.Unsent()).Seconds, 15, 20);
    }
}
