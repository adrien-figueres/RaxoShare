using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using RaxoShare.Network.Client.ImportRomStation;

namespace RaxoShare.LauncherClient;

/// <summary>Ajout ou modification d'un émulateur de ce PC.</summary>
sealed class PageEmulateurImport : Page
{
    readonly AtelierImport _atelier;
    readonly CatalogueLaunchBox _catalogue = CatalogueLaunchBox.Vide;

    /// <summary>Émulateur à ajouter, ou null pendant une modification.</summary>
    readonly NouvelEmulateur? _nouveau;

    /// <summary>Émulateur à modifier, ou null pendant un ajout.</summary>
    readonly Emulateur? _modifie;

    readonly TextBox _nom = Champ();
    readonly TextBox _extensions = Champ();
    readonly TextBox _options = Champ();
    readonly TextBlock _dossierJeux = Ui.Text("", 16, null, true);
    readonly TextBlock _probleme = Ui.Text("", 16, Ui.Bad, true);

    readonly ComboBox _console = new()
    {
        PlaceholderText = "Choisir la console",
        MinHeight = 50,
        MaxDropDownHeight = 420,
        HorizontalAlignment = HorizontalAlignment.Stretch,
    };

    readonly Control _questionJeux;
    bool _deplacerEmulateur;
    bool _deplacerJeux = true;

    /// <summary>Vrai si l'utilisateur a choisi lui-même le dossier des jeux : on ne le change plus à sa place.</summary>
    bool _dossierChoisi;

    PageEmulateurImport(Bureau bureau, AtelierImport atelier)
        : base(bureau)
    {
        _atelier = atelier;

        _questionJeux = Ui.Switch(
            "Déplacer aussi les jeux déjà rangés",
            _deplacerJeux,
            valeur => _deplacerJeux = valeur
        );

        _questionJeux.IsVisible = false;
        _probleme.IsVisible = false;
        AutomationProperties.SetName(_nom, "Nom");
        AutomationProperties.SetName(_console, "Console");
        AutomationProperties.SetName(_extensions, "Types de fichiers");
        AutomationProperties.SetName(_options, "Options de lancement");
    }

    public PageEmulateurImport(Bureau bureau, AtelierImport atelier, NouvelEmulateur nouveau, CatalogueLaunchBox catalogue)
        : this(bureau, atelier)
    {
        _nouveau = nouveau;
        _catalogue = catalogue;
        _nom.Text = nouveau.NomPropose;
        _nom.IsEnabled = !nouveau.DejaPresent;

        // Les consoles que l'émulateur sait faire tourner viennent en premier.
        var prisesEnCharge = nouveau.Connu?.Consoles.Select(console => console.Nom).ToList() ?? [];
        var toutes = catalogue.Consoles.Select(console => console.Nom);
        _console.ItemsSource = prisesEnCharge.Union(toutes).ToList();
        _console.SelectionChanged += (_, _) => RemplirReglages();
        ProposerDossierJeux();

        if (prisesEnCharge.Count == 1)
        {
            _console.SelectedIndex = 0;
        }
    }

    public PageEmulateurImport(Bureau bureau, AtelierImport atelier, Emulateur emulateur)
        : this(bureau, atelier)
    {
        _modifie = emulateur;
        _dossierJeux.Text = atelier.Dossiers.JeuxDe(emulateur);
        _extensions.Text = string.Join(' ', emulateur.Extensions);
        _options.Text = emulateur.Options;
    }

    public override string Section => "romstation";

    protected override string Key()
    {
        return "";
    }

    static TextBox Champ()
    {
        return new TextBox { MinHeight = 50, VerticalContentAlignment = VerticalAlignment.Center };
    }

    // ---------- contenu ----------
    protected override Control Build()
    {
        Ambiance.Rest();
        var titre = "Ajouter un émulateur";
        var chemin = _nouveau?.Chemin;
        Control? nom = Partie("Nom", _nom);
        var console = Partie("Console", _console);

        if (_modifie is not null)
        {
            titre = $"Modifier {_modifie.Nom}";
            chemin = _atelier.Dossiers.ProgrammeDe(_modifie);
            nom = null;
            console = Partie("Console", Ui.Text(string.Join(", ", _modifie.Consoles), 16, null, true));
        }

        Control? deplacement = null;

        if (_nouveau is { Deplacable: true })
        {
            deplacement = Ui.Switch(
                $"Déplacer tout le dossier « {Path.GetDirectoryName(_nouveau.Chemin)} » dans {_atelier.Dossiers.Emulateurs}",
                false,
                ChangerDeplacement
            );
        }

        var changer = Ui.Button("Changer", ChoisirDossierJeux);
        AutomationProperties.SetName(changer, "Changer le dossier des jeux");

        var formulaire = Ui.Column(
            22,
            nom,
            console,
            Partie("Dossier de ses jeux", Ui.Column(10, _dossierJeux, Ui.Row(0, changer), _questionJeux)),
            deplacement,
            Partie("Types de fichiers des jeux, séparés par une espace", _extensions),
            Partie("Options de lancement (plein écran…)", _options)
        );

        var corps = Ui.Column(
            26,
            Ui.Row(0, Ui.Button("Retour", Shell.Back)),
            Ui.Title(titre, 50),
            Ui.Text(chemin, 16, Ui.Mut),
            Ui.Card(formulaire),
            _probleme,
            Ui.Row(0, Ui.Button("Enregistrer", Enregistrer, true))
        );

        corps.MinWidth = 620;
        corps.MaxWidth = 860;
        corps.HorizontalAlignment = HorizontalAlignment.Left;

        return corps;
    }

    static Control Partie(string titre, Control contenu)
    {
        return Ui.Column(8, Ui.Text(titre, 15, Ui.Mut), contenu);
    }

    // ---------- saisie ----------
    void RemplirReglages()
    {
        ProposerDossierJeux();
        var console = _console.SelectedItem as string;
        var reglages = _nouveau?.Connu?.Consoles.Find(connue => connue.Nom == console);

        if (reglages is not null)
        {
            _extensions.Text = string.Join(' ', reglages.Extensions);
            _options.Text = reglages.Options;
        }
    }

    void ChangerDeplacement(bool valeur)
    {
        _deplacerEmulateur = valeur;
        ProposerDossierJeux();
    }

    void ProposerDossierJeux()
    {
        if (_nouveau is null || _dossierChoisi)
        {
            return;
        }

        var console = _console.SelectedItem as string ?? "";
        _dossierJeux.Text = _atelier.DossierJeuxPropose(_nouveau, console, _deplacerEmulateur);
    }

    async void ChoisirDossierJeux()
    {
        var choisis = await TopLevel
            .GetTopLevel(this)!
            .StorageProvider.OpenFolderPickerAsync(new() { Title = "Choisir où ranger les jeux de cet émulateur" });

        if (choisis.FirstOrDefault()?.TryGetLocalPath() is not { } dossier)
        {
            return;
        }

        _dossierChoisi = true;
        _dossierJeux.Text = dossier;
        _questionJeux.IsVisible = _modifie is not null && _atelier.ChangeDossierNonVide(_modifie, dossier);
    }

    // ---------- enregistrement ----------
    async void Enregistrer()
    {
        var saisie = new SaisieEmulateur(
            _nom.Text?.Trim() ?? "",
            _console.SelectedItem as string ?? "",
            _dossierJeux.Text!,
            _extensions.Text ?? "",
            _options.Text?.Trim() ?? "",
            _deplacerEmulateur
        );

        _probleme.IsVisible = false;
        IsEnabled = false;

        try
        {
            if (_nouveau is not null)
            {
                await _atelier.AjouterAsync(_nouveau, saisie, _catalogue);
            }
            else
            {
                await _atelier.ModifierAsync(_modifie!, saisie, _questionJeux.IsVisible && _deplacerJeux);
            }

            Shell.Open("romstation");
        }
        catch (Exception erreur)
        {
            _probleme.Text = erreur.Message;
            _probleme.IsVisible = true;
        }
        finally
        {
            IsEnabled = true;
        }
    }
}
