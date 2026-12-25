using System.Net;
using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.Network.Tests;

public sealed class TestsReglagesEmulateurs(ServeurEssai essai) : IClassFixture<ServeurEssai>, IDisposable
{
    const string Programme = "Emulateurs/pcsx2/pcsx2-qt.exe";
    readonly string _dossier = Directory.CreateTempSubdirectory("raxo-reglages-").FullName;

    public void Dispose() => Directory.Delete(_dossier, true);

    ReglagesEmulateurs Pc(string nom) => new(dossier => Path.Combine(_dossier, nom, dossier.ToString()));

    string Reglages(string pc) => Path.Combine(_dossier, pc, nameof(Environment.SpecialFolder.MyDocuments), "PCSX2");

    string Reglage(string pc, string relatif) => Path.Combine(Reglages(pc), relatif);

    string Executable(string pc) => Path.GetFullPath(Path.Combine(_dossier, pc, "Jeux", Programme));

    void Ecrire(string pc, string relatif, string texte)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Reglage(pc, relatif))!);
        File.WriteAllText(Reglage(pc, relatif), texte);
    }

    List<FichierReglages> Partager()
    {
        Ecrire(
            "a",
            "inis/PCSX2.ini",
            $"""
            [Folders]
            Bios = E:\Emulateurs\pcsx2\Bios
            Cartes = {Reglages("a")}\memcards
            Barres = {Reglages("a").Replace('\\', '/')}/snaps
            Doubles = {Reglages("a").Replace(@"\", @"\\")}\\logs
            Ailleurs = C:\Users\Quelqu'un\Documents
            [Achievements]
            Enabled = true
            Username = adrien-prive
            Token = jeton-secret
            [Pad1]
            Cross = SDL-0/A
            AnalogInverseDeadzone = 0.1
            DisableMailboxPresentation = true
            """
        );

        Ecrire("a", "inis/secrets.ini", "Token = jeton-secret");
        Ecrire("a", "gamesettings/JEU.ini", "[EmuCore]\nZoom = 2\n");
        Ecrire("a", "memcards/carte.ini", "non partagé");
        return Pc("a").Read(Programme, null);
    }

    [Fact]
    public void Shared_settings_have_no_account_and_follow_the_folders_of_each_pc()
    {
        var fichiers = Partager();
        Assert.Equal(["gamesettings/JEU.ini", "inis/PCSX2.ini"], fichiers.Select(fichier => fichier.Path).Order());
        var envoye = string.Concat(fichiers.Select(fichier => fichier.Content));

        foreach (var prive in new[] { "jeton-secret", "adrien-prive", "Quelqu'un", _dossier })
        {
            Assert.DoesNotContain(prive, envoye, StringComparison.OrdinalIgnoreCase);
        }

        Assert.True(Pc("b").Write(Programme, Executable("b"), fichiers, remplacer: false));
        var pose = File.ReadAllText(Reglage("b", "inis/PCSX2.ini"));
        Assert.Contains($@"Bios = {Path.GetDirectoryName(Executable("b"))}\Bios", pose);
        Assert.Contains($@"Cartes = {Reglages("b")}\memcards", pose);
        Assert.Contains($"Barres = {Reglages("b").Replace('\\', '/')}/snaps", pose);
        Assert.Contains($@"Doubles = {Reglages("b").Replace(@"\", @"\\")}\\logs", pose);
        Assert.Contains("Cross = SDL-0/A", pose);
        // Ces noms contiennent « login » et « email » par hasard.
        Assert.Contains("AnalogInverseDeadzone", pose);
        Assert.Contains("DisableMailboxPresentation", pose);
        Assert.DoesNotContain("{raxo:", pose);
    }

    [Fact]
    public void Local_settings_are_only_replaced_on_request_and_keep_the_local_account()
    {
        var fichiers = Partager();
        const string local = "[Achievements]\nUsername = moi\nToken = mon-jeton\n[Pad1]\nCross = Clavier\n";
        Ecrire("b", "inis/PCSX2.ini", local);

        Assert.False(Pc("b").Write(Programme, Executable("b"), fichiers, remplacer: false));
        Assert.Equal(local, File.ReadAllText(Reglage("b", "inis/PCSX2.ini")));
        Assert.False(File.Exists(Reglage("b", "gamesettings/JEU.ini")));

        Assert.True(Pc("b").Write(Programme, Executable("b"), fichiers, remplacer: true));
        Assert.True(Pc("b").Write(Programme, Executable("b"), fichiers, remplacer: true));
        var pose = File.ReadAllText(Reglage("b", "inis/PCSX2.ini"));
        Assert.Contains("[Achievements]\nUsername = moi\nToken = mon-jeton\nEnabled = true\n", pose);
        Assert.Contains("Cross = SDL-0/A", pose);
        Assert.DoesNotContain("Clavier", pose);
        Assert.Equal(local, File.ReadAllText(Reglage("b", "inis/PCSX2.ini.raxo-avant")));
    }

    [Fact]
    public void Unexpected_files_are_never_written()
    {
        Pc("b").Write(
            Programme,
            Executable("b"),
            [new("memcards/x.ini", "x"), new("inis/PCSX2.exe", "x"), new("autre.ini", "x")],
            remplacer: true
        );

        Assert.False(Directory.Exists(Path.Combine(_dossier, "b")));

        Assert.Throws<InvalidDataException>(() =>
            Pc("b").Write(Programme, Executable("b"), [new("gamesettings/../../../x.ini", "x")], remplacer: true)
        );
    }

    [Fact]
    public async Task Server_keeps_settings_and_refuses_bad_ones()
    {
        using var serveur = essai.Connect("pc-reglages", out _);
        Assert.Null(await serveur.EmulatorSettingsAsync("e1"));
        await serveur.ShareEmulatorSettingsAsync("e1", [new("config/a.ini", "x = 1")]);
        Assert.Equal("x = 1", Assert.Single((await serveur.EmulatorSettingsAsync("e1"))!.Files).Content);
        Assert.Equal("e1", Assert.Single(await serveur.EmulatorSettingsListAsync()).Id);

        foreach (var chemin in new[] { "../a.ini", "a/../b.ini", "/a.ini", "C:/a.ini", @"a\b.ini", "a.exe" })
        {
            var erreur = await Assert.ThrowsAsync<ErreurServeurException>(() =>
                serveur.ShareEmulatorSettingsAsync("e1", [new(chemin, "x")])
            );

            Assert.Equal(HttpStatusCode.BadRequest, erreur.Status);
        }

        await serveur.RemoveEmulatorSettingsAsync("e1");
        Assert.Null(await serveur.EmulatorSettingsAsync("e1"));
    }

    [Fact]
    public async Task Only_administrators_share_settings()
    {
        essai.Store.AddUser(essai.Founder(), new("simple", "", MotsDePasseEssai.Pour("membre"), Roles.Member));
        var connexion = essai.Store.Login(new("simple", MotsDePasseEssai.Pour("membre"), "pc-membre"))!;
        using var membre = new ConnexionServeur(essai.Address, essai.Fingerprint, connexion.Token);

        var erreur = await Assert.ThrowsAsync<ErreurServeurException>(() =>
            membre.ShareEmulatorSettingsAsync("e1", [new("a.ini", "x")])
        );

        Assert.Equal(HttpStatusCode.Forbidden, erreur.Status);
        erreur = await Assert.ThrowsAsync<ErreurServeurException>(() => membre.RemoveEmulatorSettingsAsync("e1"));
        Assert.Equal(HttpStatusCode.Forbidden, erreur.Status);
    }

    [Fact]
    public async Task Installing_a_game_brings_the_shared_settings()
    {
        // Même serveur, mais son émulateur est PCSX2.
        var autre = new ServeurEssai();
        await autre.InitializeAsync();

        try
        {
            var fiches = Path.Combine(autre.Dir, "lib/Launchbox/Data/Emulators.xml");
            File.WriteAllText(Path.Combine(autre.Dir, "lib/Emulateurs/Emu/pcsx2-qt.exe"), "MZ");
            File.WriteAllText(fiches, File.ReadAllText(fiches).Replace("emu.exe", "pcsx2-qt.exe"));
            using var serveur = autre.Connect("pc", out _);
            await serveur.ShareEmulatorSettingsAsync("e1", Partager());

            using var jeux = new GestionnaireJeux(serveur, Path.Combine(_dossier, "jeux"))
            {
                EmulatorSettings = Pc("b"),
            };

            // Installé en mode portable : ses réglages sont à côté de lui.
            var installe = Path.Combine(_dossier, "jeux", "Emulateurs", "Emu", "inis", "PCSX2.ini");
            jeux.Install("zip", "Jeu zip");

            for (var i = 0; i < 200 && !(jeux.IsInstalled("zip") && jeux.ActiveJob("zip") is null); i++)
            {
                await Task.Delay(50);
            }

            Assert.True(jeux.IsInstalled("zip"));
            Assert.Contains("Cross = SDL-0/A", File.ReadAllText(installe));

            var emulateur = Assert.Single((await serveur.CatalogAsync()).Emulators);
            File.WriteAllText(installe, "[Pad1]\nCross = Clavier\n");
            await jeux.TakeSettingsAsync(emulateur);
            Assert.Contains("Cross = SDL-0/A", File.ReadAllText(installe));

            // Envoi automatique depuis ce PC.
            var memoire = Path.Combine(_dossier, "envoyes.json");
            var partage = new PartageReglages(serveur, jeux, memoire);
            async Task<int> Passer() => (await partage.SynchronizeAsync([emulateur])).Count;

            async Task<string> SurServeur() =>
                string.Concat((await serveur.EmulatorSettingsAsync("e1"))!.Files.Select(fichier => fichier.Content));

            void Regler(string touche) =>
                File.WriteAllText(installe, $"[Pad1]\nCross = {touche}\n");

            Regler("Un");
            Assert.Equal(0, await Passer()); // peut-être encore en cours d'écriture
            Assert.Equal(1, await Passer());
            Assert.Contains("Cross = Un", await SurServeur());
            Assert.Equal(0, await Passer());

            // Après un redémarrage, rien n'est renvoyé sans changement.
            partage = new PartageReglages(serveur, jeux, memoire);
            Assert.Equal("0, 0", string.Join(", ", new List<int> { await Passer(), await Passer() }));
            Regler("Deux");
            Assert.Equal("0, 1", string.Join(", ", new List<int> { await Passer(), await Passer() }));
            Assert.Contains("Cross = Deux", await SurServeur());

            // Retirés depuis un autre PC : ils ne reviennent pas tout seuls.
            await serveur.RemoveEmulatorSettingsAsync("e1");
            Regler("Trois");
            Assert.Equal("0, 0, 0", string.Join(", ", new List<int> { await Passer(), await Passer(), await Passer() }));
            Assert.Null(await serveur.EmulatorSettingsAsync("e1"));

            // Un partage à la main relance l'envoi automatique.
            await partage.ShareAsync(emulateur);
            Regler("Quatre");
            Assert.Equal("0, 1", string.Join(", ", new List<int> { await Passer(), await Passer() }));
            await partage.RemoveAsync(emulateur);
            Regler("Cinq");
            Assert.Equal("0, 0", string.Join(", ", new List<int> { await Passer(), await Passer() }));
            Assert.Null(await serveur.EmulatorSettingsAsync("e1"));
        }
        finally
        {
            await autre.DisposeAsync();
        }
    }
}
