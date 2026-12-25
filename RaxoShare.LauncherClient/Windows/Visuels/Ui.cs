using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>Couleurs et petits éléments communs à toutes les pages.</summary>
static class Ui
{
    /// <summary>Teintes d'ambiance : Mood change leur couleur, tout l'écran suit.</summary>
    public static readonly SolidColorBrush Bg = new();
    public static readonly SolidColorBrush Deep = new();
    public static readonly SolidColorBrush Solid = new();
    public static readonly SolidColorBrush Mut = new();

    /// <summary>Couleurs du thème, changées par ThemeLauncher.Apply.</summary>
    public static readonly SolidColorBrush Panel = new();
    public static readonly SolidColorBrush Ink = new();
    public static readonly SolidColorBrush Shade = new();
    public static readonly SolidColorBrush Acc = new();
    public static readonly SolidColorBrush AccInk = new();
    public static readonly SolidColorBrush Sun = new();
    public static readonly SolidColorBrush Ok = new();
    public static readonly SolidColorBrush Bad = new();

    public static FontFamily Display => ThemeLauncher.Current.Display;
    public static FontFamily Body => ThemeLauncher.Current.Body;

    /// <summary>Arrondi, plus ou moins marqué selon le thème.</summary>
    public static CornerRadius R(double taille) => new(Math.Round(taille * ThemeLauncher.Current.Round));

    /// <summary>Voile discret, clair ou foncé selon le thème.</summary>
    public static IBrush Veil(double alpha) =>
        new SolidColorBrush(ThemeLauncher.Alpha(ThemeLauncher.Current.Veil, alpha)).ToImmutable();

    public static IBrush Hex(string couleur) => new SolidColorBrush(Color.Parse(couleur)).ToImmutable();

    public static string Size(long nombre)
    {
        string[] unites = ["o", "Ko", "Mo", "Go", "To"];
        double valeur = nombre;
        var i = 0;

        while (valeur >= 1024 && i < 4)
        {
            valeur /= 1024;
            i++;
        }

        return $"{(i > 0 && valeur < 10 ? valeur.ToString("0.#") : valeur.ToString("0"))} {unites[i]}";
    }

    public static string Time(long secondes)
    {
        if (secondes < 60)
        {
            return "moins d'une minute";
        }

        if (secondes < 3600)
        {
            return $"{secondes / 60} min";
        }

        if (secondes < 36_000)
        {
            return $"{secondes / 3600} h {secondes / 60 % 60:00}";
        }

        return $"{secondes / 3600} h";
    }

    public static string Plural(long nombre, string un, string pluriel) => $"{nombre} {(nombre < 2 ? un : pluriel)}";

    public static string When(DateTimeOffset date)
    {
        var local = date.LocalDateTime;
        var jours = (DateTime.Today - local.Date).Days;

        return jours switch
        {
            0 => $"aujourd'hui à {local:HH:mm}",
            1 => $"hier à {local:HH:mm}",
            _ => local.ToString("d MMMM yyyy"),
        };
    }

    public static string Day(DateTimeOffset date)
    {
        var local = date.LocalDateTime;
        var jours = (DateTime.Today - local.Date).Days;

        var texte = jours switch
        {
            0 => "Aujourd'hui",
            1 => "Hier",
            _ => local.ToString(
                local.Year == DateTime.Today.Year ? "dddd d MMMM" : "dddd d MMMM yyyy",
                System.Globalization.CultureInfo.GetCultureInfo("fr-FR")
            ),
        };

        return char.ToUpper(texte[0]) + texte[1..];
    }

    /// <summary>Nom du rôle, ou null pour un simple membre.</summary>
    public static string? Staff(string role, InsigneRole? insigne = null) =>
        insigne?.Name ?? (Roles.AtLeast(role, Roles.Moderator) ? Roles.Name(role) : null);

    /// <summary>
    /// Rôle dans une pastille de sa couleur, avec son icône ; simple texte avec un serveur qui n'envoie pas d'insigne.
    /// </summary>
    public static Control? Badge(string role, InsigneRole? insigne, double taille)
    {
        if (insigne is null || !Color.TryParse(insigne.Color, out var couleur))
        {
            return Staff(role, insigne) is { } nom ? Text(nom, taille, Sun, true) : null;
        }

        var texte = Text(insigne.Name, taille, Brushes.White, true);
        texte.VerticalAlignment = VerticalAlignment.Center;

        return new Border
        {
            Background = new SolidColorBrush(couleur),
            CornerRadius = R(12),
            Padding = new(9, 3, 11, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = Row(6, IconeRole(insigne.Icon, taille + 2), texte),
        };
    }

    static Control? IconeRole(string trace, double taille)
    {
        Geometry dessin;

        try
        {
            dessin = Geometry.Parse(trace);
        }
        catch (Exception)
        {
            return null; // tracé illisible : le nom suffit
        }

        var forme = new Avalonia.Controls.Shapes.Path
        {
            Data = dessin,
            Stroke = Brushes.White,
            StrokeThickness = 2,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
        };

        return new Viewbox
        {
            Width = taille,
            Height = taille,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Canvas { Width = 24, Height = 24, Children = { forme } },
        };
    }

    public static TextBlock Text(string? texte, double taille = 14, IBrush? couleur = null, bool gras = false) =>
        new()
        {
            Text = texte,
            FontSize = taille * ThemeLauncher.Current.TextScale,
            Foreground = couleur ?? Ink,
            TextWrapping = TextWrapping.Wrap,
            FontWeight = gras ? FontWeight.Bold : FontWeight.Medium,
        };

    public static TextBlock Title(string texte, double taille = 27) =>
        new()
        {
            Text = ThemeLauncher.Current.Caps ? texte.ToUpper() : texte,
            FontSize = taille * ThemeLauncher.Current.TitleScale,
            Foreground = Ink,
            FontFamily = Display,
            FontWeight = ThemeLauncher.Current.TitleWeight,
            TextWrapping = TextWrapping.Wrap,
        };

    public static Button Button(string texte, Action auClic, bool principal = false)
    {
        var bouton = new Button
        {
            Content = texte,
            MinHeight = 48,
            Padding = new(24, 8),
            FontSize = 16,
            VerticalContentAlignment = VerticalAlignment.Center,
            CornerRadius = Ui.R(24),
            Classes = { "pilule" },
        };

        if (principal)
        {
            bouton.Classes.Add("main");
        }

        bouton.Click += (_, _) => auClic();
        return bouton;
    }

    /// <summary>Zone cliquable au clavier et à la souris, sans l'habillage d'un bouton.</summary>
    public static Button Tile(Control contenu, Action auClic, string nom)
    {
        var bouton = new Button { Content = contenu, Classes = { "tile" } };
        Avalonia.Automation.AutomationProperties.SetName(bouton, nom);
        bouton.Click += (_, _) => auClic();
        return bouton;
    }

    public static StackPanel Column(double espacement, params Control?[] elements) =>
        Remplir(new() { Spacing = espacement }, elements);

    public static StackPanel Row(double espacement, params Control?[] elements) =>
        Remplir(new() { Spacing = espacement, Orientation = Orientation.Horizontal }, elements);

    static StackPanel Remplir(StackPanel panneau, Control?[] elements)
    {
        foreach (var element in elements)
        {
            if (element is not null)
            {
                panneau.Children.Add(element);
            }
        }

        return panneau;
    }

    public static WrapPanel Wrap(double ecart, IEnumerable<Control> elements)
    {
        var panneau = new WrapPanel { ItemSpacing = ecart, LineSpacing = ecart };
        panneau.Children.AddRange(elements);
        return panneau;
    }

    public static Border Card(Control contenu, double marge = 30) =>
        new()
        {
            Child = contenu,
            Background = Panel,
            CornerRadius = Ui.R(26),
            Padding = new(marge),
        };

    /// <summary>Réglage oui/non : le texte à gauche, l'interrupteur à droite.</summary>
    public static Control Switch(string texte, bool valeur, Action<bool> definir)
    {
        var interrupteur = new ToggleSwitch
        {
            IsChecked = valeur,
            OnContent = null,
            OffContent = null,
            VerticalAlignment = VerticalAlignment.Center,
        };

        Avalonia.Automation.AutomationProperties.SetName(interrupteur, texte);
        interrupteur.IsCheckedChanged += (_, _) => definir(interrupteur.IsChecked == true);
        var libelle = Text(texte, 16);
        libelle.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(interrupteur, Dock.Right);
        return new DockPanel { MinHeight = 46, Children = { interrupteur, libelle } };
    }

    /// <summary>Image chargée en arrière-plan.</summary>
    public static Image Picture(Task<Bitmap?> source, Stretch etirement = Stretch.UniformToFill)
    {
        var image = new Image { Stretch = etirement };

        async void Charger() => image.Source = await source;

        Charger();
        return image;
    }

    public static Control Avatar(SessionLauncher session, string nom, string couleur, string? media, double taille)
    {
        var lettre = nom.StartsWith("Invité ") ? "?" : nom[..1].ToUpper();

        return new Border
        {
            Width = taille,
            Height = taille,
            CornerRadius = new(taille / 2),
            ClipToBounds = true,
            Background = Hex(couleur),
            Child = new Panel
            {
                Children =
                {
                    new TextBlock
                    {
                        Text = lettre,
                        FontSize = taille * .46,
                        FontFamily = Display,
                        FontWeight = FontWeight.Bold,
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                    Picture(session.Media(media, 256)),
                },
            },
        };
    }
}
