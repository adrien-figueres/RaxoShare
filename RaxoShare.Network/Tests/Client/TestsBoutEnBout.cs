using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.Network.Tests;

public class TestsBoutEnBout(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    static async Task AttendreQue(Func<bool> termine)
    {
        for (var i = 0; i < 200 && !termine(); i++)
        {
            await Task.Delay(50);
        }

        Assert.True(termine(), "délai dépassé");
    }

    [Fact]
    public async Task Catalog_only_contains_games_from_Emulateurs()
    {
        using var serveur = essai.Connect("cat", out _);
        var catalogue = await serveur.CatalogAsync();
        Assert.Equal(["Jeu disque", "Jeu zip"], catalogue.Games.Select(jeu => jeu.Title));
        Assert.Equal(2, (await serveur.GameAsync("cue")).Files.Count);

        Assert.Equal(
            ["Emulateurs/Emu/config.ini", "Emulateurs/Emu/emu.exe", "Emulateurs/Emu/vide.txt"],
            (await serveur.EmulatorAsync("e1")).Files.Select(fichier => fichier.Path).Order()
        );
    }

    [Theory]
    [InlineData("Secret/secret.txt")]
    [InlineData("Launchbox/Data/Emulators.xml")]
    [InlineData("Emulateurs/../Secret/secret.txt")]
    public async Task Files_outside_manifests_are_refused(string chemin)
    {
        using var serveur = essai.Connect("files", out _);
        var erreur = await Assert.ThrowsAsync<ErreurServeurException>(() => serveur.OpenFileAsync(chemin, 0, default));
        Assert.Equal(HttpStatusCode.NotFound, erreur.Status);
    }

    [Fact]
    public async Task Untrusted_certificate_or_missing_token_is_refused()
    {
        using var sansEmpreinte = new ConnexionServeur(essai.Address, null, null);
        await Assert.ThrowsAsync<HttpRequestException>(() => sansEmpreinte.InfoAsync());
        using var mauvaiseEmpreinte = new ConnexionServeur(essai.Address, "00:11", null);
        await Assert.ThrowsAsync<HttpRequestException>(() => mauvaiseEmpreinte.InfoAsync());
        using var sansJeton = new ConnexionServeur(essai.Address, essai.Fingerprint, null);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await Assert.ThrowsAsync<ErreurServeurException>(() => sansJeton.CatalogAsync())).Status
        );

        Assert.Null(essai.Store.Login(new(ServeurEssai.User, "faux", null)));

        Assert.DoesNotContain(
            ServeurEssai.Password,
            File.ReadAllText(Path.Combine(essai.Dir, "data", "raxoshare.json"))
        );
    }

    [Fact]
    public async Task Web_session_uses_protected_cookie_and_blocks_csrf()
    {
        using var http = new HttpClient(
            new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true }
        )
        {
            BaseAddress = essai.Address,
        };

        var reponse = await http.PostAsJsonAsync(
            "api/login",
            new DemandeConnexion(ServeurEssai.User, ServeurEssai.Password, null)
        );

        var cookie = Assert.Single(reponse.Headers.GetValues("Set-Cookie"));
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=strict", cookie);
        Assert.Null((await reponse.Content.ReadFromJsonAsync<ReponseConnexion>())!.Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsync("api/logout", null)).StatusCode);

        using var zip = new ZipArchive(await http.GetStreamAsync("api/games/cue/zip?emulator=true"));
        Assert.Equal(5, zip.Entries.Count);
        Assert.Equal(3_000_000, zip.GetEntry("Emulateurs/Emu/Roms/Disque/jeu piste.bin")!.Length);
    }

    [Fact]
    public async Task Remote_install_resume_launch_and_uninstall()
    {
        var racine = Path.Combine(essai.Dir, "pc2");
        // Transfert interrompu et réglage local existant.
        using var serveur = essai.Connect("pc2", out var appareil);
        var fichierBin = (await serveur.GameAsync("cue")).Files.Single(fichier => fichier.Path.EndsWith(".bin"));
        var local = Path.Combine(racine, "Emulateurs/Emu/Roms/Disque/jeu piste.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(local)!);
        File.WriteAllText($"{local}.{fichierBin.Mtime:x}.raxopart", new string('b', 1_000_000));
        File.WriteAllText(Path.Combine(racine, "Emulateurs/Emu/config.ini"), "local");

        using var jeux = new GestionnaireJeux(serveur, racine);
        using var agent = new AgentDistant(serveur, jeux);
        // Commande envoyée pendant que la machine est hors ligne.
        var moi = essai.Owner();
        essai.Store.Send(moi, appareil, new(TypesCommande.Install, "cue"));
        essai.Store.Report(appareil, new(0, [], []));
        agent.Start();
        await AttendreQue(() => jeux.IsInstalled("cue") && jeux.ActiveJob("cue") is null);
        Assert.Equal(new string('b', 3_000_000), File.ReadAllText(local));
        Assert.Equal("local", File.ReadAllText(Path.Combine(racine, "Emulateurs/Emu/config.ini")));
        Assert.True(File.Exists(Path.Combine(racine, "Emulateurs/Emu/vide.txt")));

        await AttendreQue(() =>
            essai.Store.Devices(moi).Single(appareilCourant => appareilCourant.Id == appareil)
                is { Online: true, Pending: 0, State.Installed: ["cue"] }
        );

        jeux.Install("zip", "Jeu zip");
        await AttendreQue(() => jeux.IsInstalled("zip"));
        var debut = jeux.Prepare("zip");
        Assert.StartsWith("-f -g \"", debut.Arguments);
        Assert.EndsWith("jeu.rom\"", debut.Arguments);

        essai.Store.Send(moi, appareil, new(TypesCommande.Uninstall, "cue"));
        await AttendreQue(() => !jeux.IsInstalled("cue"));
        Assert.False(Directory.Exists(Path.GetDirectoryName(local)));
        Assert.True(File.Exists(Path.Combine(racine, "Emulateurs/Emu/emu.exe")));

        var revoque = false;
        agent.Revoked += () => revoque = true;
        essai.Store.RemoveDevice(moi, appareil);
        await AttendreQue(() => revoque);
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("a/../../x")]
    [InlineData("C:/x")]
    [InlineData("/x")]
    [InlineData("a\\..\\x")]
    public void Client_refuses_paths_leaving_the_games_folder(string chemin) =>
        Assert.Throws<InvalidDataException>(() => GestionnaireJeux.SafePath(@"D:\Jeux", chemin));

    [Fact]
    public void Settings_are_encrypted_on_disk()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var fichier = Path.Combine(essai.Dir, "settings.dat");
        var reglages = new ReglagesLauncher("https://x/", "AA", "jeton-secret", @"D:\Jeux");
        reglages.Save(fichier);
        Assert.Equal(reglages, ReglagesLauncher.Load(fichier));
        Assert.DoesNotContain("jeton-secret", File.ReadAllText(fichier));
    }
}
