using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using RaxoShare.Network.Client.ImportRomStation;

namespace RaxoShare.LauncherClient;

/// <summary>Réglages de l'import automatique. Chaque changement est enregistré aussitôt.</summary>
sealed class CarteImportAutomatique : UserControl
{
    static readonly (int Secondes, string Nom)[] Delais =
    [
        (150, "2 minutes et demie"),
        (300, "5 minutes"),
        (600, "10 minutes"),
        (1800, "30 minutes"),
    ];

    readonly Bureau _bureau;
    readonly AtelierImport _atelier;
    readonly ReglagesSurveillance _reglages;

    public CarteImportAutomatique(Bureau bureau, AtelierImport atelier)
    {
        _bureau = bureau;
        _atelier = atelier;
        _reglages = atelier.ReglagesAutomatiques();

        var principal = Ui.Column(
            14,
            Ui.Title("Import automatique"),
            Ui.Switch(
                "Ranger et importer les nouveaux jeux tout seul",
                _reglages.Actif,
                valeur => Changer(reglages => reglages with { Actif = valeur })
            ),
            Etat(),
            Dossier()
        );

        if (!_reglages.Actif)
        {
            Content = Ui.Card(principal);
            return;
        }

        Content = Ui.Card(new GrilleCartes(440, [principal, Options()], 44));
    }

    TextBlock Etat()
    {
        var enMarche = _atelier.SurveillanceEnMarche();
        var couleur = Ui.Mut;
        string texte;

        if (!_reglages.Actif && enMarche)
        {
            texte = "Arrêt en cours, dans moins d'une minute.";
        }
        else if (!_reglages.Actif)
        {
            texte = "Désactivé. Les jeux attendent que vous lanciez l'import.";
        }
        else if (enMarche)
        {
            texte = "Actif, même quand RaxoShare est fermé.";
            couleur = Ui.Ok;
        }
        else
        {
            texte = "Démarrage…";
        }

        if (_atelier.DernierImport() is { } dernier)
        {
            texte += $"\nDernier import {Ui.When(dernier.Date)} : {Ui.Plural(dernier.Ajoutes, "jeu ajouté", "jeux ajoutés")}.";
        }

        return Ui.Text(texte, 15, couleur);
    }

    Control Dossier()
    {
        var changer = ElementsForum.Small("Changer", ChoisirDossier);
        AutomationProperties.SetName(changer, "Changer le dossier de RomStation");
        DockPanel.SetDock(changer, Dock.Right);

        var textes = Ui.Column(
            3,
            Ui.Text("Dossier de téléchargement de RomStation", 15, Ui.Mut),
            Ui.Text(_atelier.Dossiers.Telechargements, 15, null, true)
        );

        return new DockPanel { Children = { changer, textes } };
    }

    Control Options()
    {
        var delais = Delais.ToList();

        // Délai écrit à la main dans le fichier : il reste choisi.
        if (delais.All(delai => delai.Secondes != _reglages.DelaiSecondes))
        {
            delais.Add((_reglages.DelaiSecondes, $"{_reglages.DelaiSecondes} secondes"));
        }

        var liste = new ComboBox
        {
            ItemsSource = delais.Select(delai => delai.Nom).ToList(),
            SelectedIndex = delais.FindIndex(delai => delai.Secondes == _reglages.DelaiSecondes),
            MinHeight = 48,
            MinWidth = 220,
            VerticalAlignment = VerticalAlignment.Center,
        };

        AutomationProperties.SetName(liste, "Attente après un téléchargement");

        liste.SelectionChanged += (_, _) =>
            Changer(reglages => reglages with { DelaiSecondes = delais[liste.SelectedIndex].Secondes });

        DockPanel.SetDock(liste, Dock.Right);
        var libelle = Ui.Text("Attente après un téléchargement", 16);
        libelle.VerticalAlignment = VerticalAlignment.Center;

        return Ui.Column(
            14,
            new DockPanel { Children = { liste, libelle } },
            Ui.Switch(
                "Redémarrer LaunchBox s'il est ouvert",
                _reglages.RedemarrerLaunchBox,
                valeur => Changer(reglages => reglages with { RedemarrerLaunchBox = valeur })
            ),
            Ui.Text(
                "Jamais pendant une partie. Sinon, l'import attend que vous fermiez LaunchBox.",
                14,
                Ui.Mut
            ),
            Ui.Switch(
                "M'avertir par une notification Windows",
                _reglages.Notifications,
                valeur => Changer(reglages => reglages with { Notifications = valeur })
            )
        );
    }

    async void ChoisirDossier()
    {
        var choisis = await TopLevel
            .GetTopLevel(this)!
            .StorageProvider.OpenFolderPickerAsync(new() { Title = "Choisir le dossier de RomStation" });

        if (choisis.FirstOrDefault()?.TryGetLocalPath() is { } dossier)
        {
            Changer(reglages => reglages with { RomStation = DossiersImport.DossierRomStation(dossier) });
        }
    }

    /// <summary>
    /// Part des réglages enregistrés, pas de ceux affichés : un autre a pu changer juste avant. La page se reconstruit
    /// d'elle-même en voyant le fichier modifié.
    /// </summary>
    void Changer(Func<ReglagesSurveillance, ReglagesSurveillance> changement)
    {
        _bureau.Run(() => _atelier.ReglerAutomatiqueAsync(changement(_atelier.ReglagesAutomatiques())));
    }
}
