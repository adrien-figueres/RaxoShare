using System.Net;
using System.Security.Cryptography;
using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.Network.Tests;

public sealed class TestsBiosEmulateurs : IAsyncLifetime
{
    const string Programme = "Emulateurs/Emu/duckstation-qt-x64-ReleaseLTCG.exe";
    const string NomBios = "ps-30e.bin";

    readonly string _dossier = Directory.CreateTempSubdirectory("raxo-bios-").FullName;
    readonly ServeurEssai _essai = new();
    readonly byte[] _contenuBios = RandomNumberGenerator.GetBytes(524288);

    public async Task InitializeAsync()
    {
        await _essai.InitializeAsync();

        // Même serveur d'essai, mais son émulateur est DuckStation.
        var fiches = Path.Combine(_essai.Dir, "lib/Launchbox/Data/Emulators.xml");
        File.WriteAllText(Path.Combine(_essai.Dir, "lib", Programme), "MZ");
        File.WriteAllText(fiches, File.ReadAllText(fiches).Replace("emu.exe", Path.GetFileName(Programme)));
    }

    public async Task DisposeAsync()
    {
        await _essai.DisposeAsync();
        Directory.Delete(_dossier, true);
    }

    ReglagesEmulateurs Pc(string nom)
    {
        return new(dossier => Path.Combine(_dossier, nom, dossier.ToString()));
    }

    string Chemin(string pc, string relatif)
    {
        return Path.Combine(_dossier, pc, nameof(Environment.SpecialFolder.LocalApplicationData), "DuckStation", relatif);
    }

    /// <summary>Fichier de l'émulateur installé par le launcher, en mode portable.</summary>
    string Installe(string pc, string relatif)
    {
        return Path.Combine(_dossier, "jeux-" + pc, "Emulateurs", "Emu", relatif);
    }

    void Ecrire(string pc, string relatif, byte[] contenu)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Chemin(pc, relatif))!);
        File.WriteAllBytes(Chemin(pc, relatif), contenu);
    }

    void Regler(string pc, string texte)
    {
        Ecrire(pc, "settings.ini", System.Text.Encoding.UTF8.GetBytes(texte));
    }

    async Task<InfosEmulateur> PartagerAsync(ConnexionServeur serveur)
    {
        Regler("a", "[Main]\nSetupWizardIncomplete = false\n");
        Ecrire("a", "bios/" + NomBios, _contenuBios);
        Ecrire("a", "bios/programme.exe", [1, 2, 3]);

        using var jeux = new GestionnaireJeux(serveur, Path.Combine(_dossier, "jeux-a")) { EmulatorSettings = Pc("a") };
        var emulateur = Assert.Single((await serveur.CatalogAsync()).Emulators);
        var partage = new PartageReglages(serveur, jeux, Path.Combine(_dossier, "envoyes.json"));
        await partage.ShareAsync(emulateur);
        return emulateur;
    }

    async Task InstallerAsync(ConnexionServeur serveur, string pc)
    {
        using var jeux = new GestionnaireJeux(serveur, Path.Combine(_dossier, "jeux-" + pc)) { EmulatorSettings = Pc(pc) };
        jeux.Install("zip", "Jeu zip");

        for (var essai = 0; essai < 200 && jeux.ActiveJob("zip") is not null; essai++)
        {
            await Task.Delay(50);
        }

        Assert.True(jeux.IsInstalled("zip"));
    }

    [Fact]
    public async Task Installing_a_game_brings_the_settings_and_the_bios()
    {
        using var serveur = _essai.Connect("pc", out _);
        await PartagerAsync(serveur);
        await InstallerAsync(serveur, "b");

        Assert.Contains("SetupWizardIncomplete = false", File.ReadAllText(Installe("b", "settings.ini")));
        Assert.Equal(_contenuBios, File.ReadAllBytes(Installe("b", "bios/" + NomBios)));
        Assert.False(File.Exists(Installe("b", "bios/programme.exe")));
    }

    [Fact]
    public async Task An_emulator_already_set_up_still_receives_the_missing_bios()
    {
        const string local = "[BIOS]\nSearchDirectory = mes-bios\n";
        using var serveur = _essai.Connect("pc", out _);
        await PartagerAsync(serveur);
        Regler("b", local);
        await InstallerAsync(serveur, "b");

        Assert.Equal(local, File.ReadAllText(Installe("b", "settings.ini")));
        Assert.Equal(_contenuBios, File.ReadAllBytes(Installe("b", "mes-bios/" + NomBios)));

        // Un BIOS présent n'est jamais remplacé.
        Regler("c", "[Main]\n");
        Ecrire("c", "bios/" + NomBios, [9]);
        await InstallerAsync(serveur, "c");
        Assert.Equal([9], File.ReadAllBytes(Installe("c", "bios/" + NomBios)));
    }

    [Fact]
    public void Bios_copied_with_the_emulator_are_not_sent_twice()
    {
        var executable = Path.GetFullPath(Path.Combine(_dossier, "a", "Jeux", Programme));
        var dossierBios = Path.Combine(Path.GetDirectoryName(executable)!, "bios");
        Directory.CreateDirectory(dossierBios);
        File.WriteAllBytes(Path.Combine(dossierBios, NomBios), _contenuBios);
        Regler("a", $"[BIOS]\nSearchDirectory = {dossierBios}\n");
        Assert.Empty(Pc("a").ReadBios(Programme, executable));

        // Dossier choisi ailleurs sur le disque : ses BIOS sont partagés.
        var ailleurs = Path.Combine(_dossier, "ailleurs");
        Directory.CreateDirectory(ailleurs);
        File.WriteAllBytes(Path.Combine(ailleurs, NomBios), _contenuBios);
        Regler("a", $"[BIOS]\nSearchDirectory = {ailleurs}\n");
        Assert.Equal(NomBios, Assert.Single(Pc("a").ReadBios(Programme, executable)).Bios.Name);
    }

    [Fact]
    public async Task Server_checks_bios_and_forgets_them_with_the_settings()
    {
        using var serveur = _essai.Connect("pc", out _);
        var emulateur = await PartagerAsync(serveur);
        var partages = (await serveur.EmulatorSettingsAsync(emulateur.Id))!;
        var bios = Assert.Single(partages.Bios!);

        // Un launcher trop ancien ne parle pas des BIOS : ils restent partagés.
        await serveur.ShareEmulatorSettingsAsync(emulateur.Id, partages.Files);
        Assert.Single((await serveur.EmulatorSettingsAsync(emulateur.Id))!.Bios!);

        var erreur = await Assert.ThrowsAsync<ErreurServeurException>(() =>
            serveur.SendEmulatorBiosAsync(emulateur.Id, bios.Sha256, [1, 2, 3])
        );

        Assert.Equal(HttpStatusCode.BadRequest, erreur.Status);

        foreach (var nom in new[] { "../a.bin", "a.exe", @"a\b.bin", "C:a.bin" })
        {
            erreur = await Assert.ThrowsAsync<ErreurServeurException>(() =>
                serveur.ShareEmulatorSettingsAsync(emulateur.Id, partages.Files, bios: [bios with { Name = nom }])
            );

            Assert.Equal(HttpStatusCode.BadRequest, erreur.Status);
        }

        _essai.Store.AddUser(_essai.Founder(), new("simple", "", MotsDePasseEssai.Pour("membre"), Roles.Member));
        var connexion = _essai.Store.Login(new("simple", MotsDePasseEssai.Pour("membre"), "pc-membre"))!;
        using var membre = new ConnexionServeur(_essai.Address, _essai.Fingerprint, connexion.Token);

        erreur = await Assert.ThrowsAsync<ErreurServeurException>(() =>
            membre.SendEmulatorBiosAsync(emulateur.Id, bios.Sha256, _contenuBios)
        );

        Assert.Equal(HttpStatusCode.Forbidden, erreur.Status);

        await serveur.RemoveEmulatorSettingsAsync(emulateur.Id);
        Assert.Empty(Directory.GetFiles(Path.Combine(_essai.Dir, "data", "bios-emulateurs")));

        erreur = await Assert.ThrowsAsync<ErreurServeurException>(() =>
            serveur.EmulatorBiosAsync(emulateur.Id, bios.Sha256)
        );

        Assert.Equal(HttpStatusCode.NotFound, erreur.Status);
    }
}
