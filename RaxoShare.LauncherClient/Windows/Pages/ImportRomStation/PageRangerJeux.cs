using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using RaxoShare.Network.Client.ImportRomStation;

namespace RaxoShare.LauncherClient;

/// <summary>Jeux choisis : l'utilisateur vérifie la console de chacun, puis les range.</summary>
sealed class PageRangerJeux : Page
{
    readonly AtelierImport _atelier;
    readonly JeuEnAttente? _origine;
    readonly List<Destination> _destinations;

    /// <summary>Destination choisie pour chaque fichier ; null tant que sa console est inconnue.</summary>
    readonly Dictionary<string, Destination?> _choix = [];

    bool _garder;
    int _version;

    public PageRangerJeux(
        Bureau bureau,
        AtelierImport atelier,
        List<JeuDetecte> jeux,
        Emulateur? emulateur,
        JeuEnAttente? origine
    )
        : base(bureau)
    {
        _atelier = atelier;
        _origine = origine;

        _destinations = atelier
            .Emulateurs()
            .SelectMany(present => present.Consoles.Select(console => new Destination(present.Nom, console)))
            .ToList();

        foreach (var jeu in jeux)
        {
            var voulue = DestinationVoulue(jeu, emulateur);
            _choix[jeu.Fichier] = _destinations.Find(destination => destination == voulue);
        }
    }

    public override string Section => "romstation";

    protected override string Key()
    {
        return $"{_version}|{_atelier.Occupe}";
    }

    static Destination DestinationVoulue(JeuDetecte jeu, Emulateur? emulateur)
    {
        if (emulateur is null)
        {
            return new Destination(jeu.Emulateur, jeu.Console);
        }

        // Déposé sur un émulateur : c'est lui, même si le jeu n'est pas reconnu.
        if (emulateur.Consoles.Count == 1)
        {
            return new Destination(emulateur.Nom, emulateur.Consoles[0]);
        }

        return new Destination(emulateur.Nom, jeu.Console);
    }

    protected override Control Build()
    {
        Ambiance.Rest();
        var inconnus = _choix.Values.Count(destination => destination is null);
        var aide = "Vérifiez la console de chaque jeu, puis rangez-les.";

        if (inconnus > 0)
        {
            aide = Ui.Plural(
                inconnus,
                "jeu non reconnu : choisissez sa console dans la liste.",
                "jeux non reconnus : choisissez leur console dans la liste."
            );
        }

        var lignes = _choix.Keys.Select(Ligne).ToArray();
        var ranger = Ui.Button("Ranger les jeux", Ranger, true);
        ranger.IsEnabled = inconnus == 0 && !_atelier.Occupe;

        var corps = Ui.Column(
            26,
            Ui.Row(0, Ui.Button("Retour", Shell.Back)),
            Ui.Title("Ranger ces jeux", 50),
            Ui.Text(aide, 16, Ui.Mut),
            Ui.Card(Ui.Column(16, lignes)),
            Ui.Card(Ui.Switch("Garder aussi les fichiers d'origine", _garder, valeur => _garder = valeur), 24),
            Ui.Row(0, ranger)
        );

        corps.MaxWidth = 1000;
        corps.HorizontalAlignment = HorizontalAlignment.Left;

        return corps;
    }

    Control Ligne(string fichier)
    {
        var nom = Path.GetFileName(Path.TrimEndingDirectorySeparator(fichier));

        var texte = Ui.Text(nom, 16, null, true);
        texte.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(texte, fichier);

        var liste = new ComboBox
        {
            ItemsSource = _destinations,
            SelectedItem = _choix[fichier],
            PlaceholderText = "Choisir la console",
            MinHeight = 48,
            MaxDropDownHeight = 420,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };

        AutomationProperties.SetName(liste, $"Console de {nom}");

        liste.SelectionChanged += (_, _) =>
        {
            _choix[fichier] = liste.SelectedItem as Destination;
            Reconstruire();
        };

        var enlever = ElementsForum.Small("Enlever", () => Enlever(fichier));
        AutomationProperties.SetName(enlever, $"Enlever {nom}");
        Grid.SetColumn(liste, 1);
        Grid.SetColumn(enlever, 2);

        return new Grid
        {
            ColumnDefinitions = new("*,360,Auto"),
            ColumnSpacing = 16,
            MinWidth = 820,
            Children = { texte, liste, enlever },
        };
    }

    void Enlever(string fichier)
    {
        _choix.Remove(fichier);

        if (_choix.Count == 0)
        {
            Shell.Back();
            return;
        }

        Reconstruire();
    }

    void Reconstruire()
    {
        _version++;
        Update();
    }

    void Ranger()
    {
        var jeux = _choix
            .Select(paire => new JeuDetecte(paire.Key, paire.Value!.Console, paire.Value.Emulateur))
            .ToList();

        Shell.Run(async () =>
        {
            var rangement = _atelier.RangerAsync(jeux, _garder, _origine);
            Shell.Open("romstation");
            await rangement;
            Shell.Notify(_atelier.Etat.Split('\n')[0]);
        });
    }
}
