using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.Network.Tests;

public sealed class TestsEmulateursPortables : IDisposable
{
    readonly string _dossier = Directory.CreateTempSubdirectory("raxo-portables-").FullName;

    public void Dispose()
    {
        Directory.Delete(_dossier, true);
    }

    ReglagesEmulateurs Pc()
    {
        return new(dossier => Path.Combine(_dossier, "profil", dossier.ToString()));
    }

    string Profil(Environment.SpecialFolder racine, string relatif)
    {
        return Path.Combine(_dossier, "profil", racine.ToString(), relatif);
    }

    string Emulateur(string relatif)
    {
        return Path.Combine(_dossier, "emulateur", relatif);
    }

    static void Ecrire(string chemin, string texte)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
        File.WriteAllText(chemin, texte);
    }

    [Fact]
    public void Settings_and_saves_are_copied_next_to_the_program()
    {
        const Environment.SpecialFolder racine = Environment.SpecialFolder.LocalApplicationData;
        var executable = Emulateur("duckstation-qt.exe");
        var cartes = Profil(racine, "DuckStation") + @"\memcards";
        Ecrire(executable, "MZ");
        Ecrire(Emulateur("bios/a.bin"), "bios de l'émulateur");
        Ecrire(Emulateur("settings.ini"), "ancien");
        Ecrire(Profil(racine, "DuckStation/settings.ini"), $"[MemoryCards]\nDirectory = {cartes}\nToken = mon-jeton\n");
        Ecrire(Profil(racine, "DuckStation/memcards/carte.mcd"), "ma partie");
        Ecrire(Profil(racine, "DuckStation/bios/a.bin"), "autre bios");
        Ecrire(Profil(racine, "DuckStation/bios/b.bin"), "bios du profil");
        Ecrire(Profil(racine, "DuckStation/cache/x"), "cache");

        Assert.True(Pc().MakePortable("Emulateurs/Duck/duckstation-qt.exe", executable));
        Assert.True(File.Exists(Emulateur("portable.txt")));
        Assert.Equal("ma partie", File.ReadAllText(Emulateur("memcards/carte.mcd")));
        Assert.Equal("bios de l'émulateur", File.ReadAllText(Emulateur("bios/a.bin")));
        Assert.Equal("bios du profil", File.ReadAllText(Emulateur("bios/b.bin")));
        Assert.Equal("ancien", File.ReadAllText(Emulateur("settings.ini.raxo-avant")));
        Assert.False(Directory.Exists(Emulateur("cache")));
        Assert.False(Directory.Exists(Emulateur(".raxo-portable")));

        // Les chemins suivent, et le compte de ce PC reste.
        var reglages = File.ReadAllText(Emulateur("settings.ini"));
        Assert.Contains($@"Directory = {Emulateur("")}", reglages);
        Assert.DoesNotContain(Profil(racine, ""), reglages);
        Assert.Contains("Token = mon-jeton", reglages);

        // Rien n'est effacé du profil, et un second passage ne touche à rien.
        Assert.Contains(cartes, File.ReadAllText(Profil(racine, "DuckStation/settings.ini")));
        Assert.True(File.Exists(Profil(racine, "DuckStation/memcards/carte.mcd")));
        Ecrire(Emulateur("memcards/carte.mcd"), "partie suivante");
        Assert.False(Pc().MakePortable("Emulateurs/Duck/duckstation-qt.exe", executable));
        Assert.Equal("partie suivante", File.ReadAllText(Emulateur("memcards/carte.mcd")));
    }

    [Theory]
    [InlineData("Dolphin.exe", Environment.SpecialFolder.ApplicationData, "Dolphin Emulator/Config/Dolphin.ini", "User/Config/Dolphin.ini")]
    [InlineData("PPSSPPWindows64.exe", Environment.SpecialFolder.MyDocuments, "PPSSPP/PSP/SYSTEM/ppsspp.ini", "memstick/PSP/SYSTEM/ppsspp.ini")]
    [InlineData("eden.exe", Environment.SpecialFolder.ApplicationData, "eden/config/qt-config.ini", "user/config/qt-config.ini")]
    [InlineData("eglantine.exe", Environment.SpecialFolder.ApplicationData, "eglantine/config/qt-config.ini", "user/config/qt-config.ini")]
    [InlineData("azahar.exe", Environment.SpecialFolder.ApplicationData, "Azahar/config/qt-config.ini", "user/config/qt-config.ini")]
    [InlineData("pcsx2-qt.exe", Environment.SpecialFolder.MyDocuments, "PCSX2/inis/PCSX2.ini", "inis/PCSX2.ini")]
    public void Each_emulator_has_its_own_portable_folder(
        string programme,
        Environment.SpecialFolder racine,
        string avant,
        string apres
    )
    {
        Ecrire(Emulateur(programme), "MZ");
        Ecrire(Emulateur("installed.txt"), "");
        Ecrire(Profil(racine, avant), "a = 1\n");

        Assert.True(Pc().MakePortable("Emulateurs/Emu/" + programme, Emulateur(programme)));
        Assert.Equal("a = 1\n", File.ReadAllText(Emulateur(apres)));
        Assert.True(ProfilEmulateur.Trouver(programme)!.EstPortable(Emulateur("")));

        // Le serveur ne donne pas ces réglages tels quels.
        Assert.True(FichiersPersonnels.Contains(programme, apres));
    }

    [Theory]
    [InlineData("duckstation-qt.exe", "memcards/carte.mcd", true)]
    [InlineData("duckstation-qt.exe", "Settings.ini", true)]
    [InlineData("duckstation-qt.exe", "bios/a.bin", false)]
    [InlineData("duckstation-qt.exe", "resources/settings.ini", false)]
    [InlineData("pcsx2-qt.exe", "resources/GameIndex.yaml", false)]
    [InlineData("rpcs3.exe", "config/rpcn.yml", true)]
    [InlineData("rpcs3.exe", "config/config.yml", false)]
    [InlineData("rpcs3.exe", "dev_hdd0/home/00000001/savedata/a", true)]
    [InlineData("rpcs3.exe", "dev_hdd0/home/00000001/exdata/a.rap", false)]
    [InlineData("xenia_canary.exe", "content/E030000006E63F55/a", true)]
    [InlineData("xenia_canary.exe", "content/0000000000000000/a", false)]
    [InlineData("inconnu.exe", "memcards/a", false)]
    [InlineData("inconnu.exe", "a.ini.raxo-avant", true)]
    public void Personal_files_are_recognized(string programme, string relatif, bool personnel)
    {
        Assert.Equal(personnel, FichiersPersonnels.Contains(programme, relatif));
    }

    [Fact]
    public async Task Server_sends_clean_settings_but_never_the_personal_files()
    {
        var essai = new ServeurEssai();
        await essai.InitializeAsync();

        try
        {
            var fiches = Path.Combine(essai.Dir, "lib/Launchbox/Data/Emulators.xml");
            var emulateur = Path.Combine(essai.Dir, "lib/Emulateurs/Emu");
            File.WriteAllText(Path.Combine(emulateur, "duckstation-qt.exe"), "MZ");
            File.WriteAllText(fiches, File.ReadAllText(fiches).Replace("emu.exe", "duckstation-qt.exe"));
            Ecrire(Path.Combine(emulateur, "portable.txt"), "");
            Ecrire(Path.Combine(emulateur, "memcards/carte.mcd"), "ma partie");
            Ecrire(Path.Combine(emulateur, "bios/a.bin"), "bios");
            Ecrire(Path.Combine(emulateur, "settings.ini"), "[Pad1]\nCross = SDL-0/A\n[Cheevos]\nToken = jeton-secret\n");

            using var serveur = essai.Connect("pc", out _);
            var manifeste = await serveur.EmulatorAsync("e1");
            var chemins = manifeste.Files.Select(fichier => fichier.Path).ToList();
            Assert.Contains("Emulateurs/Emu/bios/a.bin", chemins);
            Assert.DoesNotContain(chemins, chemin => chemin.Contains("memcards"));
            Assert.DoesNotContain("Emulateurs/Emu/settings.ini", chemins);
            Assert.DoesNotContain("Emulateurs/Emu/portable.txt", chemins);

            await Assert.ThrowsAsync<ErreurServeurException>(() =>
                serveur.OpenFileAsync("Emulateurs/Emu/settings.ini", 0, CancellationToken.None)
            );

            var infos = Assert.Single(await serveur.EmulatorSettingsListAsync());
            Assert.True(infos.Library);
            var reglages = Assert.Single((await serveur.EmulatorSettingsAsync("e1"))!.Files);
            Assert.Contains("Cross = SDL-0/A", reglages.Content);
            Assert.DoesNotContain("jeton-secret", reglages.Content);

            // Ni en parcourant les dossiers partagés.
            var partages = await serveur.SharesAsync();
            var parcourus = 0;

            foreach (var partage in partages)
            {
                try
                {
                    var contenu = await serveur.ShareItemsAsync(partage.Id, "Emu");
                    var noms = contenu.Items.Select(element => element.Name).ToList();
                    Assert.DoesNotContain("settings.ini", noms);
                    Assert.DoesNotContain("memcards", noms);
                    Assert.Contains("duckstation-qt.exe", noms);
                    parcourus++;
                }
                catch (ErreurServeurException)
                {
                    // Partage sans dossier « Emu ».
                }
            }

            Assert.Equal(1, parcourus);

            // Un nouveau PC reçoit le tout en mode portable, sans rien écrire dans son profil.
            using var jeux = new GestionnaireJeux(serveur, Path.Combine(_dossier, "jeux")) { EmulatorSettings = Pc() };
            jeux.Install("zip", "Jeu zip");

            for (var attente = 0; attente < 200 && jeux.ActiveJob("zip") is not null; attente++)
            {
                await Task.Delay(50);
            }

            Assert.True(jeux.IsInstalled("zip"));
            var installe = Path.Combine(_dossier, "jeux/Emulateurs/Emu");
            Assert.True(File.Exists(Path.Combine(installe, "portable.txt")));
            Assert.Contains("Cross = SDL-0/A", File.ReadAllText(Path.Combine(installe, "settings.ini")));
            Assert.Equal("bios", File.ReadAllText(Path.Combine(installe, "bios/a.bin")));
            Assert.False(Directory.Exists(Path.Combine(_dossier, "profil")));
        }
        finally
        {
            await essai.DisposeAsync();
        }
    }
}
