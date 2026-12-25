using RaxoShare.Network.Client.ImportRomStation;

namespace RaxoShare.Network.Tests;

public sealed class TestsImportEmulateurs : IDisposable
{
    readonly BacImport _bac = new();

    public void Dispose()
    {
        _bac.Dispose();
    }

    SaisieEmulateur Saisir(NouvelEmulateur nouveau, string console, string extensions, bool deplacer = false)
    {
        var dossierJeux = _bac.Gestionnaire.DossierJeuxPropose(nouveau, console, deplacer);

        return new SaisieEmulateur(nouveau.NomPropose, console, dossierJeux, extensions, "", deplacer);
    }

    [Fact]
    public void Un_emulateur_connu_est_deplace_et_ajoute()
    {
        var nouveau = _bac.Preparer(_bac.Ecrire("ailleurs/Flycast 2/flycast-x64.exe", "MZ"));
        Assert.Equal("Flycast", nouveau.NomPropose);
        Assert.True(nouveau.Deplacable);

        _bac.Gestionnaire.Ajouter(nouveau, Saisir(nouveau, "Sega Dreamcast", "gdi, *.CDI .zip", true), BacImport.Catalogue);

        var ajoute = _bac.Depot.Lire()[^1];
        Assert.Equal("Flycast 2", ajoute.Dossier);
        Assert.Equal([".gdi", ".cdi"], ajoute.Extensions);
        Assert.Equal("Disc", ajoute.Detection);
        Assert.Equal("Native", ajoute.Archives);
        Assert.Equal("true", ajoute.ReglagesLaunchBox!["NoSpace"]);
        Assert.Null(ajoute.DossierJeux);
        Assert.True(File.Exists(_bac.Dossiers.ProgrammeDe(ajoute)));
        Assert.True(Directory.Exists(_bac.Dossiers.JeuxDe(ajoute)));
        Assert.False(Directory.Exists(_bac.Chemin("ailleurs/Flycast 2")));
    }

    [Fact]
    public void Un_emulateur_d_arcade_recoit_le_nom_des_jeux()
    {
        var nouveau = _bac.Preparer(_bac.Ecrire("Emulateurs/FBNeo/fbneo64.exe", "MZ"));
        Assert.False(nouveau.Deplacable);

        _bac.Gestionnaire.Ajouter(nouveau, Saisir(nouveau, "Arcade", ".zip"), BacImport.Catalogue);

        var ajoute = _bac.Depot.Lire()[^1];
        Assert.Equal("Mame", ajoute.Detection);
        Assert.Equal([".zip", ".7z"], ajoute.Extensions);
        Assert.Equal("true", ajoute.ReglagesLaunchBox!["FileNameWithoutExtensionAndPath"]);
    }

    [Fact]
    public void Une_deuxieme_console_a_son_propre_dossier_de_jeux()
    {
        var nouveau = _bac.Preparer(_bac.Chemin("Emulateurs/Melon/melonDS.exe"));
        Assert.True(nouveau.DejaPresent);

        _bac.Gestionnaire.Ajouter(nouveau, Saisir(nouveau, "Nintendo DSi", ".dsi"), BacImport.Catalogue);
        Assert.Equal(_bac.Chemin("Emulateurs/Melon/Roms - Nintendo DSi"), _bac.Depot.Lire()[^1].DossierJeux);

        Assert.Throws<ProblemeException>(() =>
            _bac.Gestionnaire.Ajouter(nouveau, Saisir(nouveau, "Nintendo DS", ".nds"), BacImport.Catalogue)
        );
    }

    [Theory]
    [InlineData("", ".gdi")]
    [InlineData("Sega/Dreamcast", ".gdi")]
    [InlineData("Sega Dreamcast", " ")]
    public void Une_saisie_incomplete_ne_change_rien(string console, string extensions)
    {
        var programme = _bac.Ecrire("ailleurs/Flycast/flycast.exe", "MZ");
        var nouveau = _bac.Preparer(programme);

        Assert.Throws<ProblemeException>(() =>
            _bac.Gestionnaire.Ajouter(nouveau, Saisir(nouveau, console, extensions, true), BacImport.Catalogue)
        );

        Assert.Single(_bac.Depot.Lire());
        Assert.True(File.Exists(programme));
    }

    [Fact]
    public void Changer_le_dossier_deplace_les_jeux_et_garde_leur_fiche()
    {
        var fiches = _bac.Ecrire(
            "LaunchBox/Data/Platforms/Nintendo DS.xml",
            """
            <LaunchBox>
              <Game><Title>Ancien</Title><ApplicationPath>..\Emulateurs\Melon\Roms\ancien.nds</ApplicationPath><PlayTime>42</PlayTime></Game>
              <Game><Title>Steam</Title><ApplicationPath>steam://rungameid/1</ApplicationPath></Game>
            </LaunchBox>
            """
        );

        var liens = _bac.Ecrire(
            "LaunchBox/Data/Emulators.xml",
            """
            <LaunchBox>
              <Emulator><ID>1</ID><Title>melonDS</Title><CommandLine>-f</CommandLine></Emulator>
              <EmulatorPlatform><Emulator>1</Emulator><Platform>Nintendo DS</Platform><CommandLine>-f</CommandLine></EmulatorPlatform>
            </LaunchBox>
            """
        );

        var melon = _bac.Depot.Lire()[0];
        var dossierJeux = _bac.Chemin("Mes jeux DS");
        Assert.True(_bac.Gestionnaire.ChangeDossierNonVide(melon, dossierJeux));

        var saisie = new SaisieEmulateur("melonDS", "Nintendo DS", dossierJeux, ".nds .srl", "-f -b", false);
        _bac.Gestionnaire.Modifier(melon, saisie, deplacerJeux: true);

        Assert.True(File.Exists(Path.Combine(dossierJeux, "ancien.nds")));
        Assert.False(Directory.Exists(_bac.Chemin("Emulateurs/Melon/Roms")));

        var texte = File.ReadAllText(fiches);
        Assert.Contains(@"<ApplicationPath>..\Mes jeux DS\ancien.nds</ApplicationPath>", texte);
        Assert.Contains("steam://rungameid/1", texte);
        Assert.Contains("<PlayTime>42</PlayTime>", texte);
        Assert.Contains("<CommandLine>-f -b</CommandLine>", File.ReadAllText(liens));

        var modifie = _bac.Depot.Lire()[0];
        Assert.Equal(dossierJeux, modifie.DossierJeux);
        Assert.Equal([".nds", ".srl"], modifie.Extensions);
        Assert.False(modifie.Autres!["Default"].GetBoolean()); // réglage ajouté à la main : gardé
    }

    [Fact]
    public void Retirer_ne_supprime_aucun_fichier()
    {
        _bac.Gestionnaire.Retirer(_bac.Depot.Lire()[0]);
        Assert.Empty(_bac.Depot.Lire());
        Assert.True(File.Exists(_bac.Chemin("Emulateurs/Melon/Roms/ancien.nds")));
    }

    [Fact]
    public void Un_dossier_personnel_n_est_jamais_deplace_en_entier()
    {
        var profil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        Assert.False(_bac.Dossiers.EstPropreAUnEmulateur(Path.Combine(profil, "Downloads")));
        Assert.False(_bac.Dossiers.EstPropreAUnEmulateur(profil));
        Assert.False(_bac.Dossiers.EstPropreAUnEmulateur(@"D:\"));
        Assert.False(_bac.Dossiers.EstPropreAUnEmulateur(@"C:\Program Files\Emulateur"));
        Assert.False(_bac.Dossiers.EstPropreAUnEmulateur(_bac.Chemin(".")));
        Assert.True(_bac.Dossiers.EstPropreAUnEmulateur(@"D:\Jeux\Flycast"));
    }
}
