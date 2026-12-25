using RaxoShare.Network.Client.ImportRomStation;

namespace RaxoShare.Network.Tests;

/// <summary>Échanges avec le vrai script Ranger-RomStation.py de E:\Launchbox.</summary>
public sealed class TestsImportJeux : IDisposable
{
    readonly BacImport _bac = new();

    public void Dispose()
    {
        _bac.Dispose();
    }

    [Fact]
    public async Task Un_jeu_reconnu_est_range_et_un_doublon_est_refuse()
    {
        if (!File.Exists(_bac.Dossiers.Script("Ranger-RomStation.py")))
        {
            return; // PC sans les scripts d'import : la section n'y est pas affichée
        }

        var jeu = _bac.Ecrire("depot/L'aventure é.nds", "jeu");
        var inconnu = _bac.Ecrire("depot/mystere.xyz", "?");

        var detectes = await _bac.Rangeur.DetecterAsync([jeu, inconnu]);
        Assert.Equal([new JeuDetecte(jeu, "Nintendo DS", "melonDS"), new JeuDetecte(inconnu, "", "")], detectes);

        var etapes = new List<string>();
        var premier = await _bac.Rangeur.RangerAsync([detectes[0]], garderOriginaux: true, _ => { }, etapes.Add);
        Assert.Equal(1, premier.Ranges);
        Assert.NotEmpty(etapes);
        Assert.True(File.Exists(jeu));
        Assert.True(File.Exists(_bac.Chemin("Emulateurs/Melon/Roms/L'aventure é.nds")));

        var second = await _bac.Rangeur.RangerAsync([detectes[0]], garderOriginaux: false, _ => { }, _ => { });
        Assert.Equal(0, second.Ranges);
        Assert.Contains("existe déjà", Assert.Single(second.Problemes));
        Assert.True(File.Exists(jeu));
    }

    [Fact]
    public void Le_bilan_cite_les_emulateurs_de_RomStation()
    {
        var resume = MiseAJourLaunchBox.ResumerRomStation([
            "  émulateur importé : Nestopia (Nintendo Entertainment System)",
            "  émulateur non importé : Truc (programme inconnu de LaunchBox, ajoutez-le à la main)",
            "Jeux RomStation à ranger : 1",
            "   - Tetris - 35121 : console non reconnue",
        ]);

        Assert.Equal(
            "\nÉmulateurs importés :\nNestopia (Nintendo Entertainment System)"
                + "\nRestés dans RomStation :\nTruc (programme inconnu de LaunchBox, ajoutez-le à la main)"
                + "\nTetris - 35121 : console non reconnue",
            resume
        );

        Assert.Equal("", MiseAJourLaunchBox.ResumerRomStation(["Jeux RomStation à ranger : 0"]));
    }

    [Fact]
    public void Les_telechargements_de_RomStation_sont_listes_puis_nettoyes()
    {
        var telechargements = new TelechargementsRomStation(_bac.Dossiers);
        Assert.Empty(telechargements.Lister());

        var fichier = _bac.Ecrire("RomStation/games/downloads/Metal Slug - 1234/files/55/mslug.zip", "jeu");
        _bac.Ecrire("RomStation/games/downloads/Metal Slug - 1234/images/cover.png", "image");
        _bac.Ecrire("RomStation/games/downloads/En cours - 99/images/cover.png", "image");

        var jeu = Assert.Single(telechargements.Lister());
        Assert.Equal("Metal Slug", jeu.Titre);
        Assert.Equal([fichier], jeu.Fichiers);
        Assert.NotNull(jeu.Jaquette);

        telechargements.Nettoyer(jeu);
        Assert.True(File.Exists(fichier)); // pas encore rangé : rien n'est supprimé

        File.Delete(fichier);
        telechargements.Nettoyer(jeu);
        Assert.False(Directory.Exists(jeu.Dossier));
    }
}
