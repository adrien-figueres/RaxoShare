using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using RaxoShare.Network.Client;

namespace RaxoShare.LauncherClient;

/// <summary>Tous les jeux d'une boutique liée, avec une recherche.</summary>
sealed class PageJeuxBoutique : Page
{
    /// <summary>Une bibliothèque peut compter des milliers de jeux : ils s'affichent par paquets.</summary>
    const int Paquet = 60;

    readonly BoutiqueExterne _boutique;
    readonly ContentControl _resultats = new();
    int _affiches = Paquet;

    readonly DispatcherTimer _attente = new() { Interval = TimeSpan.FromMilliseconds(250) };

    readonly TextBox _recherche = new()
    {
        PlaceholderText = "Chercher un jeu",
        MinHeight = 50,
        Width = 420,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalContentAlignment = VerticalAlignment.Center,
    };

    public PageJeuxBoutique(Bureau bureau, BoutiqueExterne boutique)
        : base(bureau)
    {
        _boutique = boutique;
        AutomationProperties.SetName(_recherche, "Chercher un jeu");

        // La liste suit la frappe, sans se redessiner à chaque lettre.
        _recherche.TextChanged += (_, _) =>
        {
            _attente.Stop();
            _attente.Start();
        };

        _attente.Tick += (_, _) =>
        {
            _attente.Stop();
            _affiches = Paquet;
            Afficher();
        };
    }

    public override string Section => "library";

    protected override string Key() => SessionLauncher.Libraries.Version.ToString();

    protected override void Tick() => ActualiserBoutiques();

    protected override Control Build()
    {
        var parent = _recherche.Parent as Panel;
        var ancien = _resultats.Parent as Panel;

        parent?.Children.Remove(_recherche);
        ancien?.Children.Remove(_resultats);
        Ambiance.Rest();
        Afficher();

        return Ui.Column(
            30,
            Ui.Row(0, Ui.Button("Retour", Shell.Back)),
            Ui.Title(_boutique.Name, 50),
            _recherche,
            _resultats
        );
    }

    void Afficher()
    {
        var jeux = Chercher((_recherche.Text ?? "").Trim());
        var vignettes = new List<Control>();
        var contenu = Ui.Column(30);

        foreach (var jeu in jeux.Take(_affiches))
        {
            vignettes.Add(StoreTile(jeu));
        }

        if (jeux.Count == 0)
        {
            contenu.Children.Add(Ui.Text("Aucun jeu ne correspond.", 16, Ui.Mut));
        }
        else
        {
            contenu.Children.Add(Ui.Text(Ui.Plural(jeux.Count, "jeu", "jeux"), 16, Ui.Mut));
            contenu.Children.Add(new Etagere(vignettes, true));
        }

        if (jeux.Count > _affiches)
        {
            contenu.Children.Add(Ui.Row(0, Ui.Button("Afficher plus de jeux", AfficherPlus)));
        }

        _resultats.Content = contenu;
    }

    void AfficherPlus()
    {
        _affiches += Paquet;
        Afficher();
    }

    List<JeuExterne> Chercher(string recherche)
    {
        var trouves = new List<JeuExterne>();
        var compte = SessionLauncher.Libraries.Account(_boutique.Id);

        if (compte is null)
        {
            return trouves;
        }

        foreach (var jeu in compte.Games)
        {
            if (jeu.Title.Contains(recherche, StringComparison.CurrentCultureIgnoreCase))
            {
                trouves.Add(jeu);
            }
        }

        trouves.Sort((premier, second) =>
            string.Compare(premier.Title, second.Title, StringComparison.CurrentCultureIgnoreCase)
        );

        return trouves;
    }
}
