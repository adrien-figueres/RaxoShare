using RaxoShare.Network.Client.ImportRomStation;

namespace RaxoShare.Network.Tests;

public sealed class TestsSurveillanceRomStation : IDisposable
{
    readonly BacImport _bac = new();

    public void Dispose()
    {
        _bac.Dispose();
    }

    [Fact]
    public void Les_reglages_sont_gardes_et_un_fichier_abime_rend_ceux_d_origine()
    {
        var surveillance = new SurveillanceRomStation(_bac.Dossiers);
        Assert.Equal(new ReglagesSurveillance(), surveillance.Lire());
        Assert.Null(surveillance.DernierImport());

        var reglages = new ReglagesSurveillance
        {
            Actif = false,
            DelaiSecondes = 600,
            RedemarrerLaunchBox = false,
            Notifications = false,
            RomStation = @"F:\Jeux é",
        };

        var avant = surveillance.Empreinte();
        surveillance.Enregistrer(reglages);
        Assert.Equal(reglages, surveillance.Lire());
        Assert.NotEqual(avant, surveillance.Empreinte());

        _bac.Ecrire("LaunchBox/Surveillance.json", "{ abîmé");
        Assert.Equal(new ReglagesSurveillance(), surveillance.Lire());

        _bac.Ecrire(
            "LaunchBox/Logs/dernier-import.json",
            """{ "Date": "2026-12-25T16:12:00+01:00", "Ajoutes": 2, "Retires": 1 }"""
        );

        Assert.Equal(2, surveillance.DernierImport()!.Ajoutes);
    }

    [Fact]
    public async Task Le_dossier_de_RomStation_choisi_sert_aussitot_a_la_page()
    {
        var fichier = _bac.Ecrire("Autre/games/downloads/Metal Slug - 1/files/1/mslug.zip", "jeu");
        var choisi = DossiersImport.DossierRomStation(_bac.Chemin("Autre"));
        Assert.Equal(_bac.Chemin("Autre/games"), choisi);
        Assert.Equal(choisi, DossiersImport.DossierRomStation(_bac.Chemin("Autre/games/downloads")));
        Assert.Equal(choisi, DossiersImport.DossierRomStation(choisi));

        var atelier = new AtelierImport(_bac.Dossiers);
        Assert.Empty(atelier.JeuxEnAttente());

        // Désactivé : le test ne lance pas la vraie tâche planifiée de ce PC.
        await atelier.ReglerAutomatiqueAsync(new ReglagesSurveillance { Actif = false, RomStation = choisi });
        Assert.Equal([fichier], Assert.Single(atelier.JeuxEnAttente()).Fichiers);
        Assert.Single(new AtelierImport(_bac.Dossiers).JeuxEnAttente());
    }
}
