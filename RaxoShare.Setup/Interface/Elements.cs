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

    public static Panel Lueurs()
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

        return new Panel
        {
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
    }

    public static Control Page(string titre, string introduction, params Control?[] elements)
    {
        var corps = Colonne(
            22,
            [Colonne(10, TitrePrincipal(titre, 42), Texte(introduction, 17, Attenue)), .. elements]
        );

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
