using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Accueils plein écran, un par thème. Chacun se parcourt à la souris et aux flèches ; Entrée ouvre le jeu.
/// </summary>
static class Accueils
{
    public static Control Build(ContexteAccueil contexte) =>
        ThemeLauncher.Current.Home switch
        {
            TypeAccueil.Flow => new AccueilDefilant(contexte),
            TypeAccueil.Blade => Lame(contexte),
            TypeAccueil.Cross => new AccueilCroix(contexte),
            TypeAccueil.Channels => new AccueilChaines(contexte),
            TypeAccueil.Map => new AccueilCarte(contexte),
            TypeAccueil.Strips => new AccueilBandes(contexte),
            TypeAccueil.Collage => Collage(contexte),
            TypeAccueil.Slots => new AccueilEmplacements(contexte),
            TypeAccueil.Index => new AccueilIndex(contexte),
            _ => new AccueilTableau(contexte),
        };

    public static T At<T>(
        this T controle,
        HorizontalAlignment horizontal,
        VerticalAlignment vertical,
        Thickness marge = default
    )
        where T : Control
    {
        controle.HorizontalAlignment = horizontal;
        controle.VerticalAlignment = vertical;
        controle.Margin = marge;
        return controle;
    }

    public static T Cell<T>(this T controle, int rangee, int colonne = 0, int rangees = 1, int colonnes = 1)
        where T : Control
    {
        Grid.SetRow(controle, rangee);
        Grid.SetColumn(controle, colonne);
        Grid.SetRowSpan(controle, rangees);
        Grid.SetColumnSpan(controle, colonnes);
        return controle;
    }

    /// <summary>Bouton sans habillage, pour un élément dessiné par l'accueil.</summary>
    public static Button Plain(Control contenu, Action auClic, string nom, params string[] classes)
    {
        var bouton = new Button { Content = contenu };
        bouton.Classes.AddRange(["brut", .. classes]);
        AutomationProperties.SetName(bouton, nom);
        bouton.Click += (_, _) => auClic();
        return bouton;
    }

    /// <summary>Fond qui garde le texte lisible sur un décor chargé.</summary>
    public static Border Plate(Control contenu, double alpha = .82, double marge = 24) =>
        new()
        {
            Child = contenu,
            Background = new SolidColorBrush(ThemeLauncher.Alpha(ThemeLauncher.Current.Deep, alpha)),
            CornerRadius = Ui.R(20),
            Padding = new(marge),
        };

    public static TextBlock Short(
        string texte,
        double taille,
        IBrush? couleur = null,
        int lignes = 1,
        FontWeight graisse = FontWeight.SemiBold
    ) =>
        new()
        {
            Text = texte,
            FontSize = taille * ThemeLauncher.Current.TextScale,
            Foreground = couleur ?? Ui.Ink,
            MaxLines = lignes,
            FontWeight = graisse,
            TextWrapping = lignes > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

    public static TextBlock? Notes(InfosJeu jeu, int lignes, double taille = 16)
    {
        if (string.IsNullOrEmpty(jeu.Notes))
        {
            return null;
        }

        return new()
        {
            Text = jeu.Notes.ReplaceLineEndings(" "),
            FontSize = taille * ThemeLauncher.Current.TextScale,
            LineHeight = taille * 1.6,
            MaxLines = lignes,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.WordEllipsis,
            Foreground = Ui.Mut,
        };
    }

    public static Control Glyph(string id, double taille, IBrush couleur)
    {
        var icone = Bureau.Sections.First(rubrique => rubrique.Id == id).Icon;

        if (icone == "")
        {
            icone = "M12 12.4a4.2 4.2 0 1 0 0-8.4 4.2 4.2 0 0 0 0 8.4zM4 21a8 8 0 0 1 16 0";
        }

        return new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(icone),
            Stroke = couleur,
            StrokeThickness = 1.8 * taille / 24,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Width = taille,
            Height = taille,
            Stretch = Stretch.Uniform,
        };
    }

    /// <summary>L'accueil reçoit les flèches dès son affichage.</summary>
    public static void Listen(this Control controle, Func<Key, bool> appuyer)
    {
        controle.Focusable = true;
        controle.AttachedToVisualTree += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => controle.Focus());

        controle.KeyDown += (_, evenement) =>
        {
            evenement.Handled = appuyer(evenement.Key);

            // Entrée ouvre une page, qui a son propre son.
            if (evenement.Handled && evenement.Key != Key.Enter)
            {
                SonsInterface.Play(GesteInterface.Survol);
            }
        };
    }

    public static TransformOperations Move(double x, double y, double echelle = 1) =>
        TransformOperations.Parse(
            string.Create(CultureInfo.InvariantCulture, $"scale({echelle}) translate({x}px, {y}px)")
        );

    public static Transitions Glide(int millisecondes = 320) =>
        [
            new TransformOperationsTransition
            {
                Property = Visual.RenderTransformProperty,
                Duration = TimeSpan.FromMilliseconds(millisecondes),
                Easing = new CubicEaseOut(),
            },
            new DoubleTransition
            {
                Property = Visual.OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(millisecondes),
            },
        ];

    // ---------- Lames : menu à gauche, vedette et carte du joueur à droite ----------
    static Control Lame(ContexteAccueil contexte)
    {
        var jeu = contexte.Games[contexte.First];

        Control Ligne(string rubrique, string texte, string note)
        {
            var icone = Glyph(rubrique, 26, Ui.Ink);
            var mots = Ui.Column(1, Short(texte, 18), Short(note, 14, null, 1, FontWeight.Normal));

            mots[!Avalonia.Controls.Documents.TextElement.ForegroundProperty] = mots[
                !Avalonia.Controls.Documents.TextElement.ForegroundProperty
            ];

            foreach (var texteCourant in mots.Children.OfType<TextBlock>())
            {
                texteCourant.ClearValue(TextBlock.ForegroundProperty);
            }

            var rangee = new Grid
            {
                ColumnDefinitions = new("44,*"),
                ColumnSpacing = 14,
                Children = { icone.At(HorizontalAlignment.Center, VerticalAlignment.Center), mots.Cell(0, 1) },
            };

            var bouton = new Button { Content = rangee, Classes = { "ligne", "nav" } };
            icone.ClearValue(Avalonia.Controls.Shapes.Shape.StrokeProperty);
            AutomationProperties.SetName(bouton, texte);
            bouton.Click += (_, _) => contexte.Shell.Open(rubrique);
            return bouton;
        }

        var communaute = contexte.S.Community;

        string nombreStore;

        if (contexte.S.Catalog is { } catalogue)
        {
            nombreStore = Ui.Plural(catalogue.Games.Count, "jeu sur le serveur", "jeux sur le serveur");
        }
        else
        {
            nombreStore = "Hors ligne";
        }

        string presence;

        if (communaute is null)
        {
            presence = "Hors ligne";
        }
        else
        {
            presence =
                $"{communaute.Online.Count} en ligne, {Ui.Plural(communaute.Members.Count, "membre", "membres")}";
        }

        string messages;

        if (contexte.S.Me is { Unread: > 0 } membre)
        {
            messages = Ui.Plural(membre.Unread, "non lu", "non lus");
        }
        else
        {
            messages = "Aucun nouveau message";
        }

        var liste = Ui.Column(
            8,
            Ligne("store", "Store", nombreStore),
            Ligne(
                "library",
                "Bibliothèque",
                Ui.Plural(contexte.S.Games.InstalledGames().Count, "jeu sur ce PC", "jeux sur ce PC")
            ),
            Ligne("community", "Communauté", presence),
            Ligne("messages", "Messages", messages),
            Ligne("captures", "Captures", Ui.Plural(contexte.S.Games.Tracker.Captures().Count, "image", "images")),
            Ligne("settings", "Réglages", "Affichage, son, mot de passe")
        );

        var boite = new Boite3D(contexte.S, jeu, 1.45) { VerticalAlignment = VerticalAlignment.Bottom };
        var face = Plain(boite, () => contexte.Open(jeu), jeu.Title);
        boite.Follow(face);

        var motsCourants = Ui.Column(
            12,
            Ui.Text("À la une", 15, Ui.Sun, true),
            Ui.Title(jeu.Title, 27),
            Short(jeu.Platform, 15, Ui.Mut),
            contexte.Actions(jeu)
        );

        motsCourants.VerticalAlignment = VerticalAlignment.Bottom;

        var place = new Border
        {
            Background = Ui.Solid,
            CornerRadius = Ui.R(20),
            ClipToBounds = true,
            MinHeight = 330,
            Child = new Panel
            {
                Children =
                {
                    VisuelsJeu.Backdrop(contexte.S, jeu, 960),
                    new Border { Background = Ui.Deep, Opacity = .82 },
                    new Grid
                    {
                        ColumnDefinitions = new("Auto,*"),
                        ColumnSpacing = 30,
                        Margin = new(30),
                        Children =
                        {
                            face.At(HorizontalAlignment.Left, VerticalAlignment.Bottom),
                            motsCourants.Cell(0, 1),
                        },
                    },
                },
            },
        };

        var moi = contexte.S.Me;

        var carte = new Border
        {
            Background = Ui.Solid,
            CornerRadius = Ui.R(20),
            Padding = new(22),
            Child = Ui.Row(
                20,
                new Border
                {
                    CornerRadius = new(8),
                    ClipToBounds = true,
                    Child = Ui.Avatar(contexte.S, moi?.Name ?? "?", moi?.Color ?? Palette.Colors[0], moi?.Avatar, 74),
                },
                Ui.Column(
                    3,
                    Ui.Title(moi?.Name ?? "Hors ligne", 23),
                    Ui.Text(moi is null ? "" : moi.Badge?.Name ?? Roles.Name(moi.Role), 15, Ui.Mut),
                    Ui.Text($"{Ui.Plural(contexte.Games.Count, "jeu à découvrir", "jeux à découvrir")}", 15, Ui.Mut)
                )
            ),
        };

        var suite = new GrilleCartes(
            96,
            contexte
                .Games
                .Where(jeuCourant => jeuCourant != jeu)
                .Take(4)
                .Select(jeuCourant =>
                {
                    var b3 = new Boite3D(contexte.S, jeuCourant, .62)
                    {
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Bottom,
                    };

                    var bouton = Plain(
                        new Panel { Height = 124, Children = { b3 } },
                        () => contexte.Open(jeuCourant),
                        jeuCourant.Title
                    );

                    b3.Follow(bouton);
                    return (Control)bouton;
                })
        );

        var droite = Ui.Column(18, place, carte, suite);

        var grille = new Grid
        {
            ColumnDefinitions = new("5*,6*"),
            ColumnSpacing = 44,
            Margin = new(44, 18, 44, 30),
            MaxWidth = 1400,
            Children = { Ui.Column(26, Ui.Title(contexte.Hello, 38), liste), droite.Cell(0, 1) },
        };

        return new ScrollViewer { Content = grille };
    }

    // ---------- Vice : planche de vignettes ----------
    static readonly (int Row, int Column, int Rows, int Columns)[] Panneaux =
    [
        (0, 0, 2, 4),
        (0, 4, 2, 4),
        (0, 8, 3, 4),
        (2, 0, 2, 3),
        (4, 0, 2, 3),
        (3, 8, 3, 4),
        (2, 3, 4, 5),
    ];

    static Control Collage(ContexteAccueil contexte)
    {
        var grille = new Grid
        {
            RowDefinitions = new("*,*,*,*,*,*"),
            ColumnDefinitions = new("*,*,*,*,*,*,*,*,*,*,*,*"),
            RowSpacing = 9,
            ColumnSpacing = 9,
        };

        var jeux = contexte
            .Games
            .Where(VisuelsJeu.IsWide)
            .Concat(contexte.Games.Where(jeu => !VisuelsJeu.IsWide(jeu)))
            .ToList();

        var largeur = 0;

        // La grande vignette du centre montre la boîte du premier jeu.
        for (var i = 0; i < Panneaux.Length; i++)
        {
            var (ligne, colonne, lignes, colonnes) = Panneaux[i];
            var vedette = i == Panneaux.Length - 1;
            var jeu = vedette ? jeux[0] : jeux[(largeur = largeur % Math.Max(1, jeux.Count) + 1) % jeux.Count];

            var nom = new Border
            {
                Background = Ui.Hex("#D9100022"),
                Padding = new(12, 7),
                Child = Short(jeu.Title, 15),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
            };

            Control visuel;

            if (vedette)
            {
                visuel = new Panel
                {
                    Background = new LinearGradientBrush
                    {
                        StartPoint = new(0, 0, RelativeUnit.Relative),
                        EndPoint = new(1, 1, RelativeUnit.Relative),
                        GradientStops = { new(Color.Parse("#ff5fae"), 0), new(Color.Parse("#4a2bd6"), 1) },
                    },
                    Children =
                    {
                        new Viewbox
                        {
                            Margin = new(34, 30, 34, 52),
                            Child = new Boite3D(contexte.S, jeu, 1.9) { Margin = new(20) },
                        },
                    },
                };
            }
            else
            {
                visuel = new Panel
                {
                    Children =
                    {
                        VisuelsJeu.Backdrop(contexte.S, jeu, 640),
                        new Border
                        {
                            Background = new LinearGradientBrush
                            {
                                StartPoint = new(0, 0, RelativeUnit.Relative),
                                EndPoint = new(0, 1, RelativeUnit.Relative),
                                GradientStops = { new(Color.Parse("#40ff5fae"), 0), new(Color.Parse("#73250a5e"), 1) },
                            },
                        },
                    },
                };
            }

            grille.Children.Add(
                Plain(
                        new Border
                        {
                            ClipToBounds = true,
                            Child = new Panel { Children = { visuel, nom } },
                        },
                        () =>
                        {
                            contexte.Seen(jeu.Id);
                            contexte.Open(jeu);
                        },
                        jeu.Title,
                        "grandit"
                    )
                    .Cell(ligne, colonne, lignes, colonnes)
            );
        }

        var feuille = new Border
        {
            Background = Ui.Hex("#0d0018"),
            Padding = new(9),
            Child = grille,
            BoxShadow = BoxShadows.Parse("0 20 60 0 #80000000"),
        };

        var titre = Ui.Title(contexte.Hello, 50);
        titre.Foreground = Ui.Hex("#ffffff");

        titre.Effect = new DropShadowEffect
        {
            Color = Color.Parse("#ff2f95"),
            BlurRadius = 22,
            OffsetX = 0,
            OffsetY = 0,
            Opacity = 1,
        };

        titre.TextAlignment = TextAlignment.Center;
        var premier = jeux[0];

        var carte = Plate(
            Ui.Column(
                12,
                Ui.Text("À l'affiche", 15, Ui.Sun, true),
                Short(premier.Title, 22, null, 2, FontWeight.Bold),
                Ui.Text($"{VisuelsJeu.Facts(premier with { HasLogo = false })}, {contexte.State(premier)}", 15, Ui.Mut),
                contexte.Actions(premier)
            ),
            .8
        );

        carte.VerticalAlignment = VerticalAlignment.Bottom;

        var cote = new Panel
        {
            Children = { titre.At(HorizontalAlignment.Stretch, VerticalAlignment.Top, new(0, 26, 0, 0)), carte },
        };

        return new Grid
        {
            ColumnDefinitions = new("7*,3*"),
            ColumnSpacing = 40,
            Margin = new(40, 26, 40, 34),
            Children = { feuille, cote.Cell(0, 1) },
        };
    }
}
