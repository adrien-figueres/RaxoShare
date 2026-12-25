using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Trace = Avalonia.Controls.Shapes.Path;

namespace RaxoShare.LauncherClient;

/// <summary>Boutons réduire, agrandir et fermer, posés en haut à droite à la place de la barre de titre de Windows.</summary>
sealed class DecorationFenetre : Panel
{
    /// <summary>Hauteur à laisser libre en haut des cadres qui n'ont pas de place pour les boutons.</summary>
    public const double Bande = 40;

    /// <summary>Largeur à laisser libre à droite d'une barre placée tout en haut.</summary>
    public const double Largeur = 156;

    const string TraitReduire = "M1 6H11";
    const string TraitAgrandir = "M1.5 1.5H10.5V10.5H1.5Z";
    const string TraitRestaurer = "M1 4H8V11H1ZM4 4V1H11V8H8";
    const string TraitFermer = "M1.5 1.5 10.5 10.5M10.5 1.5 1.5 10.5";

    readonly Window _fenetre;
    readonly Button _agrandir;
    readonly Trace _dessinAgrandir;

    public DecorationFenetre(Window fenetre)
    {
        Button reduire = CreerBouton("Réduire", TraitReduire);
        Button fermer = CreerBouton("Fermer", TraitFermer);

        _fenetre = fenetre;
        _agrandir = CreerBouton("Agrandir", TraitAgrandir);
        _dessinAgrandir = (Trace)_agrandir.Content!;

        reduire.Click += (_, _) => _fenetre.WindowState = WindowState.Minimized;
        _agrandir.Click += (_, _) => BasculerAgrandissement();
        fermer.Classes.Add("fermer");
        fermer.Click += (_, _) => _fenetre.Close();

        var fond = new Border
        {
            Background = Ui.Solid,
            CornerRadius = new(16),
            Opacity = .8,
        };

        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Top;
        Children.Add(fond);
        Children.Add(Ui.Row(0, reduire, _agrandir, fermer));
        SuivreTheme();
    }

    /// <summary>Le dock de RaxoShare a une barre haute : les boutons s'alignent sur son contenu.</summary>
    public void SuivreTheme()
    {
        if (ThemeLauncher.Current.Nav == TypeNavigation.Dock)
        {
            Margin = new(0, 20, 20, 0);
        }
        else
        {
            Margin = new(0, 4, 8, 0);
        }
    }

    /// <summary>En plein écran les boutons disparaissent ; agrandie, la fenêtre propose de se restaurer.</summary>
    public void SuivreEtat()
    {
        string nom = "Agrandir";
        string trait = TraitAgrandir;

        if (_fenetre.WindowState == WindowState.Maximized)
        {
            nom = "Restaurer";
            trait = TraitRestaurer;
        }

        IsVisible = _fenetre.WindowState != WindowState.FullScreen;
        _dessinAgrandir.Data = Geometry.Parse(trait);
        Nommer(_agrandir, nom);
    }

    public void BasculerAgrandissement()
    {
        if (_fenetre.WindowState == WindowState.Maximized)
        {
            _fenetre.WindowState = WindowState.Normal;
        }
        else
        {
            _fenetre.WindowState = WindowState.Maximized;
        }
    }

    static Button CreerBouton(string nom, string trait)
    {
        var bouton = new Button
        {
            Classes = { "fenetre" },
            Focusable = false, // comme les boutons de Windows, ils ne prennent pas la saisie en cours
            Content = new Trace
            {
                Data = Geometry.Parse(trait),
                StrokeThickness = 1.8,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round,
                Width = 12,
                Height = 12,
            },
        };

        Nommer(bouton, nom);
        return bouton;
    }

    static void Nommer(Button bouton, string nom)
    {
        AutomationProperties.SetName(bouton, nom);
        ToolTip.SetTip(bouton, nom);
    }
}
