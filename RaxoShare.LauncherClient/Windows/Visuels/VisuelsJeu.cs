using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>Fonds, logos et cartes de jeux, communs aux pages.</summary>
static class VisuelsJeu
{
    public static bool IsWide(InfosJeu jeu) => jeu.HasBackdrop || jeu.Shots > 0;

    static IBrush Masque(bool vertical, params (double Alpha, double At)[] etapesDegrade)
    {
        var degrade = new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative),
            EndPoint = vertical ? new(0, 1, RelativeUnit.Relative) : new(1, 0, RelativeUnit.Relative),
        };

        foreach (var (opacite, position) in etapesDegrade)
        {
            degrade.GradientStops.Add(new(Color.FromArgb((byte)(opacite * 255), 0, 0, 0), position));
        }

        return degrade.ToImmutable();
    }

    static readonly IBrush Cote = Masque(false, (1, 0), (.62, .42), (0, .8));
    static readonly IBrush Large = Masque(false, (1, 0), (.86, .5), (.12, 1));
    static readonly IBrush Proche = Masque(false, (1, .08), (.35, .62), (0, 1));
    static readonly IBrush Fondu = Masque(true, (1, .5), (0, .98));

    public static readonly IBrush Veil = Masque(true, (.9, .1), (0, 1));
    public static readonly IBrush Band = Masque(true, (0, 0), (1, .3), (1, .6), (0, 1));

    /// <summary>Voile de la couleur d'ambiance, plus ou moins dense selon le masque.</summary>
    public static Border Tint(IBrush masque) =>
        new()
        {
            Background = Ui.Deep,
            OpacityMask = masque,
            IsHitTestVisible = false,
        };

    /// <summary>Fond d'un jeu ; une simple jaquette est floutée, car elle n'a pas le bon format.</summary>
    public static Control Backdrop(SessionLauncher session, InfosJeu jeu, int largeur)
    {
        Task<Bitmap?> source;

        if (jeu.HasBackdrop)
        {
            source = session.Art(jeu, ImagesJeu.Background, largeur);
        }
        else if (jeu.Shots > 0)
        {
            source = session.Art(jeu, ImagesJeu.Shot(0), largeur);
        }
        else
        {
            source = session.Blur(jeu);
        }

        return new Panel
        {
            Background = Ui.Shade,
            ClipToBounds = true,
            Children = { Ui.Picture(source) },
        };
    }

    /// <summary>Grand fond assombri à gauche et fondu vers le bas.</summary>
    public static Control Scenery(SessionLauncher session, InfosJeu jeu) =>
        new Panel
        {
            OpacityMask = Fondu,
            Children = { Backdrop(session, jeu, 1600), Tint(ThemeLauncher.Current.FollowsGame ? Cote : Large) },
        };

    public static Control Scenery(Task<Bitmap?> image) =>
        new Panel
        {
            OpacityMask = Fondu,
            Children =
            {
                new Panel
                {
                    Background = Ui.Shade,
                    ClipToBounds = true,
                    Children = { Ui.Picture(image) },
                },
                Tint(ThemeLauncher.Current.FollowsGame ? Cote : Large),
            },
        };

    /// <summary>Logo du jeu, ou son titre s'il n'en a pas.</summary>
    public static Control Heading(SessionLauncher session, InfosJeu jeu, double hauteur, double taille)
    {
        if (!jeu.HasLogo)
        {
            return Ui.Title(jeu.Title, taille);
        }

        var logo = Ui.Picture(session.Art(jeu, ImagesJeu.Logo, 520), Stretch.Uniform);
        logo.MaxHeight = hauteur;
        logo.MaxWidth = hauteur * 2.7;
        logo.HorizontalAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetName(logo, jeu.Title);
        return logo;
    }

    public static string Facts(InfosJeu jeu) =>
        string.Join(
            ", ",
            new[] { jeu.HasLogo ? jeu.Title : null, jeu.Platform, jeu.Year, jeu.Genre?.Split(';')[0].Trim() }.Where(
                valeur => !string.IsNullOrEmpty(valeur)
            )
        );

    /// <summary>Carte large : la boîte du jeu dépasse de son décor.</summary>
    public static Button Wide(SessionLauncher session, InfosJeu jeu, string? note, Action auClic)
    {
        const double largeur = 400;
        const double hauteur = 206;
        var boite = new Boite3D(session, jeu, 1.12) { VerticalAlignment = VerticalAlignment.Bottom };
        var texte = Ui.Column(6, Heading(session, jeu, 74, 21), note is null ? null : Ui.Text(note, 14, Ui.Mut));
        texte.VerticalAlignment = VerticalAlignment.Bottom;
        texte.MaxWidth = largeur - boite.Width - 76;
        var rangee = Ui.Row(22, boite, texte);
        rangee.Margin = new(26, 0, 26, 22);
        rangee.VerticalAlignment = VerticalAlignment.Bottom;

        var scene = new Border
        {
            Height = hauteur,
            CornerRadius = Ui.R(26),
            ClipToBounds = true,
            VerticalAlignment = VerticalAlignment.Bottom,
            Child = new Panel { Children = { Backdrop(session, jeu, 480), Tint(Proche) } },
        };

        var bouton = Bare(
            new Panel
            {
                Width = largeur,
                Height = hauteur + 34,
                Children = { scene, rangee },
            },
            auClic,
            jeu.Title
        );

        boite.Follow(bouton);
        return bouton;
    }

    /// <summary>Couleur d'une console, éclaircie sur les thèmes clairs pour que le texte foncé reste lisible.</summary>
    static Color Nuance(double clair, double chroma, double teinte)
    {
        if (ThemeLauncher.Current.Light)
        {
            return Ambiance.Oklch(clair + .36, chroma * .45, teinte);
        }

        return Ambiance.Oklch(clair, chroma, teinte);
    }

    /// <summary>Carte d'une console : trois de ses boîtes en éventail.</summary>
    public static Button Console(
        SessionLauncher session,
        string plateforme,
        List<InfosJeu> jeux,
        Action auClic,
        string? modele = null
    )
    {
        const double largeur = 400;
        const double hauteur = 206;
        var teinte = Boitier.For(modele ?? plateforme).Hue;

        var eventail = new Canvas
        {
            Width = 230,
            Height = hauteur,
            HorizontalAlignment = HorizontalAlignment.Right,
        };

        var trois = jeux
            .OrderByDescending(jeu => jeu.HasCover)
            .Take(3)
            .ToList();

        for (var i = 0; i < trois.Count; i++)
        {
            var rang = i + 3 - trois.Count;
            var boite = new Boite3D(session, trois[i], Boitier.For(modele ?? plateforme).W > 136 ? .64 : .74);

            boite.Turn(
                rang switch
                {
                    0 => 34,
                    1 => 24,
                    _ => 14,
                },
                true
            );

            boite.RenderTransform = new RotateTransform(
                rang switch
                {
                    0 => -9,
                    1 => 0,
                    _ => 8,
                }
            );

            Canvas.SetRight(boite, 26 + (2 - rang) * 46);
            Canvas.SetBottom(boite, rang == 1 ? 38 : 28);
            eventail.Children.Add(boite);
        }

        var texte = Ui.Column(
            5,
            Ui.Title(plateforme, 26),
            Ui.Text(Ui.Plural(jeux.Count, "jeu", "jeux"), 15, null, true)
        );

        texte.VerticalAlignment = VerticalAlignment.Bottom;
        texte.HorizontalAlignment = HorizontalAlignment.Left;
        texte.Margin = new(26, 0, 0, 24);
        texte.MaxWidth = 160;

        var carte = new Border
        {
            Width = largeur,
            Height = hauteur,
            CornerRadius = Ui.R(26),
            Background = new LinearGradientBrush
            {
                StartPoint = new(0, 0, RelativeUnit.Relative),
                EndPoint = new(1, 1, RelativeUnit.Relative),
                GradientStops = { new(Nuance(.52, .15, teinte), 0), new(Nuance(.38, .13, teinte + 34), 1) },
            },
            Child = new Panel { Children = { eventail, texte } },
        };

        return Bare(carte, auClic, plateforme);
    }

    /// <summary>Carte cliquable qui se soulève, sans fond propre.</summary>
    public static Button Bare(Control contenu, Action auClic, string nom)
    {
        var bouton = Ui.Tile(contenu, auClic, nom);
        bouton.Classes.Remove("tile");
        bouton.Classes.Add("jeu");
        bouton.Classes.Add("pop");
        return bouton;
    }

    public static Button Round(string icone, string nom, Action auClic)
    {
        var bouton = new Button
        {
            Width = 48,
            Height = 48,
            CornerRadius = Ui.R(24),
            Classes = { "round" },
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(icone),
                [!Avalonia.Controls.Shapes.Shape.StrokeProperty] =
                    new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("OnInk"),
                StrokeThickness = 3.4,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round,
                Width = 14,
                Height = 16,
                Stretch = Stretch.Uniform,
            },
        };

        AutomationProperties.SetName(bouton, nom);
        bouton.Click += (_, _) => auClic();
        return bouton;
    }

    public const string Left = "M8 1 1 8 8 15";
    public const string Right = "M1 1 8 8 1 15";
}
