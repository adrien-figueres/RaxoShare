using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace RaxoShare.Setup.Interface;

/// <summary>Couleurs, polices et éléments communs aux installateurs.</summary>
public static class Elements
{
    public static readonly IBrush Encre = Hex("#fff8f1");
    public static readonly IBrush Attenue = Hex("#dcc6d0");
    public static readonly IBrush Accent = Hex("#ff7d55");
    public static readonly IBrush Soleil = Hex("#ffc861");
    public static readonly IBrush Correct = Hex("#86e5b4");
    public static readonly IBrush Erreur = Hex("#ff9c8a");
    public static readonly IBrush Panneau = Hex("#17FFF6EE");
    public static readonly IBrush Sombre = Hex("#2b0d04");

    public static readonly FontFamily Titrage = new("avares://RaxoShare.Setup.Interface/Assets#Fredoka");
    public static readonly FontFamily Corps = new("avares://RaxoShare.Setup.Interface/Assets#Nunito");

    /// <summary>Taille de la fenêtre à l'ouverture : les lueurs sont dessinées pour elle.</summary>
    public const double LargeurFenetre = 1060;
    public const double HauteurFenetre = 720;

    // Au-delà, sur une fenêtre agrandie, les lignes seraient trop longues à lire.
    const double LargeurPageMaximale = 900;

    public const string Coche = "M5 12.6 10 17.4 19 7.4";

    public static IBrush Hex(string couleur) => new SolidColorBrush(Color.Parse(couleur)).ToImmutable();

    public static TextBlock Texte(string texte, double taille = 16, IBrush? couleur = null, bool gras = false) =>
        new()
        {
            Text = texte,
            FontSize = taille,
            Foreground = couleur ?? Encre,
            TextWrapping = TextWrapping.Wrap,
            FontWeight = gras ? FontWeight.Bold : FontWeight.Medium,
        };

    public static TextBlock TitrePrincipal(string texte, double taille) =>
        new()
        {
            Text = texte,
            FontSize = taille,
            Foreground = Encre,
            FontFamily = Titrage,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        };

    /// <summary>Nom RaxoShare dont le premier R est le symbole de couleur.</summary>
    public static Control Marque()
    {
        var symbole = new Path
        {
            Data = Geometry.Parse("M18 50V14h16a12 12 0 0 1 4 23l9 13H36l-8-12v12zM36 26a4 4 0 1 0-8 0 4 4 0 1 0 8 0z"),
            Fill = Accent,
            Stroke = Accent,
            StrokeThickness = 1.6,
            StrokeJoin = PenLineJoin.Round,
            Width = 24,
            Height = 29,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new(0, 0, 0, 9), // pose le symbole sur la ligne du texte
        };

        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Children = { symbole, TitrePrincipal("axoShare", 34) },
        };
    }

    public static StackPanel Colonne(double ecart, params Control?[] elements)
    {
        var panneau = new StackPanel { Spacing = ecart };

        foreach (var element in elements)
        {
            if (element is not null)
            {
                panneau.Children.Add(element);
            }
        }

        return panneau;
    }

    public static Path Repere(string donnees, double taille, IBrush couleur) =>
        new()
        {
            Data = Geometry.Parse(donnees),
            Stroke = couleur,
            StrokeThickness = 2.6,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Width = taille,
            Height = taille,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

    public static Border Carte(Control enfant) =>
        new()
        {
            Child = enfant,
            Background = Panneau,
            CornerRadius = new(24),
            Padding = new(26, 22),
        };

    /// <summary>Fond de la fenêtre, étiré avec elle quand elle est agrandie.</summary>
    public static Control Lueurs()
    {
        static Border Lumiere(string couleur, double taille, Thickness marge) =>
            new()
            {
                Width = taille,
                Height = taille,
                Margin = marge,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new RadialGradientBrush
                {
                    GradientStops = { new(Color.Parse("#B0" + couleur), 0), new(Color.Parse("#00" + couleur), 1) },
                },
            };

        var fond = new Panel
        {
            Width = LargeurFenetre,
            Height = HauteurFenetre,
            Background = new LinearGradientBrush
            {
                StartPoint = new(0, 0, RelativeUnit.Relative),
                EndPoint = new(1, 1, RelativeUnit.Relative),
                GradientStops = { new(Color.Parse("#54304a"), 0), new(Color.Parse("#2a1a26"), 1) },
            },
            Children =
            {
                Lumiere("9c3f63", 900, new(-380, -480, 0, 0)),
                Lumiere("a5482f", 800, new(620, 180, 0, 0)),
                Lumiere("5a3f96", 720, new(140, 380, 0, 0)),
            },
        };

        return new Viewbox { Stretch = Stretch.Fill, Child = fond };
    }

    public static Control Page(string titre, string introduction, params Control?[] elements)
    {
        var corps = Colonne(
            22,
            [Colonne(10, TitrePrincipal(titre, 42), Texte(introduction, 17, Attenue)), .. elements]
        );

        corps.MaxWidth = LargeurPageMaximale;
        return new ScrollViewer { Content = corps, Padding = new(56, 54, 56, 20) };
    }

    public static TextBox Saisie(string nom, string valeur, Action<string> definir, bool secret = false)
    {
        var saisie = new TextBox { Text = valeur, PasswordChar = secret ? '•' : default };
        AutomationProperties.SetName(saisie, nom);
        saisie.TextChanged += (_, _) => definir(saisie.Text ?? "");
        return saisie;
    }

    public static Control Champ(string libelle, Control saisie) => Colonne(8, Texte(libelle, 15, Attenue, true), saisie);

    /// <summary>Ligne « vérifié / à corriger » sous un champ.</summary>
    public static (Control Line, Action<string?, string> Set) Verifier()
    {
        var texte = Texte("", 15, null, true);

        void Definir(string? probleme, string correct)
        {
            texte.Text = probleme ?? correct;
            texte.Foreground = probleme is null ? Correct : Erreur;
        }

        return (texte, Set: Definir);
    }

    /// <summary>Ligne avec une grande icône, un titre et une explication.</summary>
    public static Control RangeeIcone(string icone, string titre, string texte)
    {
        var repere = new Border
        {
            Width = 50,
            Height = 50,
            CornerRadius = new(17),
            Background = Hex("#33000000"),
            Child = Repere(icone, 23, Soleil),
            Margin = new(0, 0, 18, 0),
            VerticalAlignment = VerticalAlignment.Top,
        };

        DockPanel.SetDock(repere, Dock.Left);

        return new DockPanel
        {
            Children = { repere, Colonne(2, Texte(titre, 17, null, true), Texte(texte, 15, Attenue)) },
        };
    }

    /// <summary>Ligne « libellé, valeur » du résumé avant l'installation.</summary>
    public static Control RangeeResume(string libelle, string valeur)
    {
        var nom = Texte(libelle, 16, Attenue);
        nom.Width = 150;
        DockPanel.SetDock(nom, Dock.Left);
        return new DockPanel { Children = { nom, Texte(valeur, 16, null, true) } };
    }
}
