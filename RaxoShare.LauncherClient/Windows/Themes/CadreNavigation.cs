using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Cadre de l'application : une navigation différente par thème, autour de la page en cours. Les boutons sont habillés
/// dans Navigation.axaml.
/// </summary>
static class CadreNavigation
{
    public static Control Build(ElementsCadre elements) =>
        ThemeLauncher.Current.Nav switch
        {
            TypeNavigation.Tabs => Onglets(elements),
            TypeNavigation.Blades => Lames(elements),
            TypeNavigation.Cross => Croix(elements),
            TypeNavigation.Channels => Chaines(elements),
            TypeNavigation.Ground => Sol(elements),
            TypeNavigation.Slant => Slant(elements),
            TypeNavigation.Pause => Pause(elements),
            TypeNavigation.Book => Livre(elements),
            TypeNavigation.Side => Cote(elements),
            TypeNavigation.Top => Haut(elements),
            TypeNavigation.Keys => Touches(elements),
            _ => Dock(elements),
        };

    static T CentrerVerticalement<T>(this T controle)
        where T : Control
    {
        controle.VerticalAlignment = VerticalAlignment.Center;
        return controle;
    }

    static T Placer<T>(this T controle, int rangee, int colonne = 0)
        where T : Control
    {
        Grid.SetRow(controle, rangee);
        Grid.SetColumn(controle, colonne);
        return controle;
    }

    static Border Ligne(string couleur, double alpha = 1) =>
        new() { Height = 1, Background = new SolidColorBrush(ThemeLauncher.Alpha(couleur, alpha)) };

    static IBrush DegradeVertical(string depart, string bas) =>
        new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative),
            EndPoint = new(0, 1, RelativeUnit.Relative),
            GradientStops = { new(Color.Parse(depart), 0), new(Color.Parse(bas), 1) },
        }.ToImmutable();

    static Control Etat(ElementsCadre elements) =>
        Ui.Row(12, elements.Job, elements.People, elements.Clock).CentrerVerticalement();

    static Control Marque(ElementsCadre elements) => Ui.Row(12, elements.Menu, elements.Playing).CentrerVerticalement();

    static IEnumerable<Button> Tous(ElementsCadre elements, string classe, bool icone) =>
        elements.Sections.Select(rubrique => elements.Button(rubrique.Id, classe, icone));

    // ---------- RaxoShare : dock flottant ----------
    static Control Dock(ElementsCadre elements)
    {
        var droite = Etat(elements);
        DockPanel.SetDock(droite, Avalonia.Controls.Dock.Right);
        var voile = VisuelsJeu.Tint(VisuelsJeu.Veil);
        voile.Height = 104;
        voile.VerticalAlignment = VerticalAlignment.Top;

        var barre = new Border
        {
            Height = 72,
            VerticalAlignment = VerticalAlignment.Top,
            Padding = new(Page.Side - 8, 0, Page.Side, 0),
            Child = new DockPanel { LastChildFill = false, Children = { droite, Marque(elements) } },
        };

        elements.WindowButtons = visibles =>
        {
            double droiteLibre = Page.Side;

            if (visibles)
            {
                droiteLibre = DecorationFenetre.Largeur;
            }

            barre.Padding = new(Page.Side - 8, 0, droiteLibre, 0);
        };

        var dock = Ui.Row(6, [.. Tous(elements, "dock", true)]);

        var boite = new Border
        {
            Child = new Panel
            {
                Children =
                {
                    new Border
                    {
                        Background = Ui.Solid,
                        Opacity = .94,
                        CornerRadius = new(34),
                    },
                    new Border
                    {
                        BorderBrush = Ui.Hex("#24FFFFFF"),
                        BorderThickness = new(1),
                        CornerRadius = new(34),
                        Padding = new(9),
                        Child = dock,
                    },
                },
            },
            CornerRadius = new(34),
            BoxShadow = BoxShadows.Parse("0 18 50 0 #70000000"),
        }.At(HorizontalAlignment.Center, VerticalAlignment.Bottom, new(0, 0, 0, 22));

        return new Panel { Children = { elements.Page, voile, barre, boite } };
    }

    // ---------- Aurora : onglets entre les gâchettes, aide en bas ----------
    static Control Onglets(ElementsCadre elements)
    {
        Button Gachette(string texte, int sens)
        {
            var bouton = new Button
            {
                Content = texte,
                Classes = { "gachette" },
                CornerRadius = sens < 0 ? new(14, 5, 5, 5) : new(5, 14, 5, 5),
            };

            Avalonia.Automation.AutomationProperties.SetName(
                bouton,
                sens < 0 ? "Rubrique précédente" : "Rubrique suivante"
            );

            bouton.Click += (_, _) => elements.Step(sens);
            return bouton.CentrerVerticalement();
        }

        var onglets = Ui.Row(4, [Gachette("LB", -1), .. Tous(elements, "onglet", false), Gachette("RB", 1)])
            .At(HorizontalAlignment.Center, VerticalAlignment.Center);

        var haut = new Grid
        {
            Height = 68,
            ColumnDefinitions = new("Auto,*,Auto"),
            Margin = new(26, 0),
            Children = { Marque(elements), onglets.Placer(0, 1), Etat(elements).Placer(0, 2) },
        };

        static Control Indication(string cle, string texte, string couleur) =>
            Ui.Row(
                    9,
                    new Border
                    {
                        Background = Ui.Hex(couleur),
                        CornerRadius = new(11),
                        Height = 22,
                        MinWidth = 22,
                        Padding = new(8, 0),
                        Child = new TextBlock
                        {
                            Text = cle,
                            FontSize = 12,
                            FontWeight = FontWeight.Bold,
                            Foreground = Ui.Hex("#08110c"),
                            VerticalAlignment = VerticalAlignment.Center,
                        },
                    },
                    Ui.Text(texte, 14)
                )
                .CentrerVerticalement();

        var indications = new Border
        {
            Height = 46,
            Background = Ui.Hex("#8C000000"),
            Child = Ui.Row(
                    34,
                    Indication("Entrée", "Ouvrir", "#86d83c"),
                    Indication("Échap", "Retour", "#ff6b5e"),
                    Indication("Page ↑ ↓", "Rubriques", "#58b7ff"),
                    Indication("F11", "Plein écran", "#ffd23e")
                )
                .At(HorizontalAlignment.Center, VerticalAlignment.Center),
        };

        return new Grid
        {
            RowDefinitions = new("Auto,Auto,*,Auto"),
            Children = { haut, Ligne("#86d83c", .5).Placer(1), elements.Page.Placer(2), indications.Placer(3) },
        };
    }

    // ---------- Lames : les rubriques passées à gauche, les suivantes à droite ----------
    static readonly string[] Feuilles =
    [
        "#6cae1f",
        "#e07a18",
        "#2f8fc4",
        "#8a55b8",
        "#c94b7c",
        "#2aa08f",
        "#c9a21a",
        "#66757d",
        "#7c8b2f",
        "#b0563a",
    ];

    static Control Lames(ElementsCadre elements)
    {
        StackPanel gauche = Ui.Row(-9);
        StackPanel droite = Ui.Row(-9);

        var faits = elements
            .Sections.Select(
                (rubrique, i) =>
                {
                    var bouton = elements.Button(rubrique.Id, "lame", false);
                    bouton.Background = DegradeVertical(Feuilles[i % Feuilles.Length], "#3b464b");

                    if (bouton.Content is Control texte)
                    {
                        bouton.Content = null;

                        bouton.Content = new LayoutTransformControl
                        {
                            LayoutTransform = new RotateTransform(-90),
                            Child = texte,
                        };
                    }

                    return (rubrique.Id, Button: bouton);
                }
            )
            .ToList();

        var bord = new Border { Width = 9 };

        elements.Moved = rubrique =>
        {
            gauche.Children.Clear();
            droite.Children.Clear();
            var position = faits.FindIndex(entree => entree.Id == rubrique);

            for (var i = 0; i < faits.Count; i++)
            {
                var bouton = faits[i].Button;
                bouton.CornerRadius = i <= position ? new(18, 0, 0, 18) : new(0, 18, 18, 0);
                bouton.Width = i == position ? 58 : 46;
                bouton.ZIndex = i <= position ? i : faits.Count - i;
                (i <= position ? gauche : droite).Children.Add(bouton);
            }

            bord.Background =
                position < 0 ? Ui.Mut : new SolidColorBrush(Color.Parse(Feuilles[position % Feuilles.Length]));
        };

        var entete = new Grid
        {
            Height = 62,
            ColumnDefinitions = new("*,Auto"),
            Margin = new(30, 0, 24, 0),
            Children = { Marque(elements), Etat(elements).Placer(0, 1) },
        };

        var feuille = new Border
        {
            Background = Ui.Hex("#A6FFFFFF"),
            BoxShadow = BoxShadows.Parse("0 0 34 0 #55000000"),
            Child = new Grid { RowDefinitions = new("Auto,*"), Children = { entete, elements.Page.Placer(1) } },
        };

        return new Grid
        {
            ColumnDefinitions = new("Auto,Auto,*,Auto"),
            Margin = new(10, 14),
            Children = { gauche, bord.Placer(0, 1), feuille.Placer(0, 2), droite.Placer(0, 3) },
        };
    }

    // ---------- XMB : la croix est sur l'accueil ; ailleurs, un simple rappel de la rubrique ----------
    static Control Croix(ElementsCadre elements)
    {
        var titre = Ui.Title("", 25).CentrerVerticalement();

        var retour = new Button
        {
            Classes = { "lien" },
            Content = Ui.Row(
                16,
                new Avalonia.Controls.Shapes.Path
                {
                    Data = Geometry.Parse("M9 1 1 9 9 17"),
                    Stroke = Ui.Ink,
                    StrokeThickness = 2.4,
                    Width = 10,
                    Height = 18,
                    Stretch = Stretch.Uniform,
                }.CentrerVerticalement(),
                titre
            ),
        }.CentrerVerticalement();

        Avalonia.Automation.AutomationProperties.SetName(retour, "Revenir à la croix");
        retour.Click += (_, _) => elements.Home();

        elements.Moved = rubrique =>
        {
            elements.Menu.IsVisible = rubrique == "home";
            retour.IsVisible = rubrique != "home";
            titre.Text = elements.Sections.FirstOrDefault(rubriqueCourante => rubriqueCourante.Id == rubrique).Name
                ?? "Jeu";
        };

        var haut = new Grid
        {
            Height = 76,
            ColumnDefinitions = new("*,Auto"),
            Margin = new(34, 0),
            Children =
            {
                Ui.Row(12, elements.Menu, retour, elements.Playing).CentrerVerticalement(),
                Etat(elements).Placer(0, 1),
            },
        };

        return new Grid { RowDefinitions = new("Auto,*"), Children = { haut, elements.Page.Placer(1) } };
    }

    // ---------- Chaînes : l'horloge au centre du bas, deux boutons ronds ----------
    sealed class Curve : Control
    {
        static readonly IBrush Remplissage = DegradeVertical("#f3f6f8", "#cfd8dd");
        static readonly IPen Bord = new Pen(Ui.Hex("#2fb4e6"), 4).ToImmutable();

        public override void Render(DrawingContext c)
        {
            double largeur = Bounds.Width;
            double hauteur = Bounds.Height;

            StreamGeometry Forme(bool ferme)
            {
                var geometrie = new StreamGeometry();
                using var trace = geometrie.Open();
                trace.BeginFigure(new(0, 6), ferme);
                trace.LineTo(new(largeur * .17, 6));
                trace.CubicBezierTo(new(largeur * .25, 6), new(largeur * .24, 46), new(largeur * .33, 46));
                trace.LineTo(new(largeur * .67, 46));
                trace.CubicBezierTo(new(largeur * .76, 46), new(largeur * .75, 6), new(largeur * .83, 6));
                trace.LineTo(new(largeur, 6));

                if (ferme)
                {
                    trace.LineTo(new(largeur, hauteur));
                    trace.LineTo(new(0, hauteur));
                }

                trace.EndFigure(ferme);
                return geometrie;
            }

            c.DrawGeometry(Remplissage, null, Forme(true));
            c.DrawGeometry(null, Bord, Forme(false));
        }
    }

    static Control Chaines(ElementsCadre elements)
    {
        // Les autres rubriques sont des chaînes de l'accueil.
        var horloge = new Viewbox { Height = 54, Child = elements.Clock }.At(
            HorizontalAlignment.Center,
            VerticalAlignment.Bottom,
            new(0, 0, 0, 12)
        );

        var gauche = Ui.Row(
                18,
                elements.Button("home", "rond", true).CentrerVerticalement(),
                elements.Menu.CentrerVerticalement(),
                elements.Playing
            )
            .At(HorizontalAlignment.Left, VerticalAlignment.Center, new(46, 14, 0, 0));

        var droite = Ui.Row(
                18,
                elements.Job,
                elements.People,
                elements.Button("messages", "rond", true).CentrerVerticalement()
            )
            .At(HorizontalAlignment.Right, VerticalAlignment.Center, new(0, 14, 46, 0));

        return new Grid
        {
            RowDefinitions = new("*,124"),
            Children = { elements.Page, new Panel { Children = { new Curve(), horloge, gauche, droite } }.Placer(1) },
        };
    }

    // ---------- Monde des blocs : les rubriques sont des blocs posés sur la brique ----------
    sealed class Soil : Control
    {
        public override void Render(DrawingContext c) => Decors.Bricks(c, Bounds.Width, Bounds.Height);
    }

    static Control Sol(ElementsCadre elements)
    {
        var blocs = Ui.Row(16, [.. Tous(elements, "bloc", true)])
            .At(HorizontalAlignment.Center, VerticalAlignment.Top, new(0, -44, 0, 0));

        var haut = new Grid
        {
            Height = 74,
            ColumnDefinitions = new("*,Auto"),
            Margin = new(26, 0),
            Children = { Marque(elements), Etat(elements).Placer(0, 1) },
        };

        return new Grid
        {
            RowDefinitions = new("Auto,*,86"),
            Children =
            {
                haut,
                elements.Page.Placer(1),
                new Panel { ZIndex = 1, Children = { new Soil(), blocs } }.Placer(2),
            },
        };
    }

    // ---------- Zone émeraude : bandeau de plaques inclinées ----------
    static Control Slant(ElementsCadre elements)
    {
        var onglets = Ui.Row(5, [.. Tous(elements, "plaque", false)]).CentrerVerticalement();

        foreach (var bouton in onglets.Children.OfType<Button>())
        {
            bouton.Transitions = null;
            bouton.RenderTransform = new SkewTransform(-16, 0);

            if (bouton.Content is Control texte)
            {
                texte.RenderTransform = new SkewTransform(16, 0);
            }
        }

        var bande = new Border
        {
            Background = DegradeVertical("#1f56c8", "#0b2f86"),
            Margin = new(-60, 0, 0, 0),
            Padding = new(82, 0, 34, 0),
            RenderTransform = new SkewTransform(-16, 0),
            Child = new Border
            {
                Child = elements.Menu.CentrerVerticalement(),
                RenderTransform = new SkewTransform(16, 0),
            },
        };

        var haut = new Grid
        {
            ColumnDefinitions = new("Auto,Auto,*,Auto"),
            ColumnSpacing = 18,
            Children =
            {
                bande,
                onglets.Placer(0, 1),
                elements.Playing.CentrerVerticalement().Placer(0, 2),
                Etat(elements).At(HorizontalAlignment.Right, VerticalAlignment.Center, new(0, 0, 26, 0)).Placer(0, 3),
            },
        };

        var barre = new Border
        {
            Height = 70,
            Background = Ui.Hex("#D9061f5c"),
            ClipToBounds = true,
            Child = haut,
        };

        return new Grid
        {
            RowDefinitions = new("Auto,6,*"),
            Children = { barre, new Border { Background = Ui.Hex("#e5322d") }.Placer(1), elements.Page.Placer(2) },
        };
    }

    // ---------- Vice : menu de pause en grandes capitales ----------
    static Control Pause(ElementsCadre elements)
    {
        var onglets = new Grid { Margin = new(40, 0), ColumnSpacing = 6 };

        foreach (var bouton in Tous(elements, "pause", false))
        {
            onglets.ColumnDefinitions.Add(new(GridLength.Star));
            onglets.Children.Add(bouton.Placer(0, onglets.Children.Count));
        }

        var haut = new Grid
        {
            Height = 66,
            ColumnDefinitions = new("*,Auto"),
            Margin = new(40, 0),
            Children = { Marque(elements), Etat(elements).Placer(0, 1) },
        };

        return new Grid
        {
            RowDefinitions = new("Auto,Auto,*"),
            Children = { haut, onglets.Placer(1), elements.Page.Placer(2) },
        };
    }

    // ---------- Parchemin : signets de tissu ----------
    static Control Livre(ElementsCadre elements)
    {
        var reperes = Ui.Column(7, [.. Tous(elements, "signet", true)]).CentrerVerticalement();

        var haut = new Grid
        {
            Height = 78,
            ColumnDefinitions = new("*,Auto"),
            Margin = new(20, 8, 44, 0),
            Children = { Marque(elements), Etat(elements).Placer(0, 1) },
        };

        return new Grid
        {
            ColumnDefinitions = new("100,*"),
            Children =
            {
                new Panel { Margin = new(22, 0, 0, 0), Children = { reperes } },
                new Grid
                {
                    RowDefinitions = new("Auto,*"),
                    Margin = new(0, 0, 22, 22),
                    Children = { haut, elements.Page.Placer(1) },
                }.Placer(0, 1),
            },
        };
    }

    // ---------- Clair : menu latéral ----------
    static Control Cote(ElementsCadre elements)
    {
        var liste = Ui.Column(4, [.. Tous(elements, "cote", true)]);
        liste.Margin = new(14, 26, 14, 0);
        var pied = Ui.Column(12, elements.Job, elements.Playing, Ui.Row(8, elements.People, elements.Clock))
            .At(HorizontalAlignment.Left, VerticalAlignment.Bottom, new(18, 0, 0, 22));
        elements.Menu.Margin = new(16, 20, 0, 0);

        var cote = new Border
        {
            Background = Ui.Hex("#ffffff"),
            BorderBrush = Ui.Hex("#e3e6eb"),
            BorderThickness = new(0, 0, 1, 0),
            Child = new Panel { Children = { Ui.Column(0, elements.Menu, liste), pied } },
        };

        return new Grid { ColumnDefinitions = new("248,*"), Children = { cote, elements.Page.Placer(0, 1) } };
    }

    // ---------- Nuit : une ligne de mots ----------
    static Control Haut(ElementsCadre elements)
    {
        var mots = Ui.Row(28, [.. Tous(elements, "mot", false)]).CentrerVerticalement();

        var haut = new Grid
        {
            Height = 92,
            ColumnDefinitions = new("Auto,*,Auto"),
            ColumnSpacing = 44,
            Margin = new(Page.Side - 8, 0, Page.Side, 0),
            Children =
            {
                elements.Menu.CentrerVerticalement(),
                Ui.Row(20, mots, elements.Playing).Placer(0, 1),
                Etat(elements).Placer(0, 2),
            },
        };

        return new Grid { RowDefinitions = new("Auto,*"), Children = { haut, elements.Page.Placer(1) } };
    }

    // ---------- Terminal : touches de fonction ----------
    static Control Touches(ElementsCadre elements)
    {
        var cles = new Grid { ColumnSpacing = 8, Margin = new(20, 6) };

        for (var i = 0; i < elements.Sections.Length; i++)
        {
            cles.ColumnDefinitions.Add(new(GridLength.Star));
            var bouton = elements.Button(elements.Sections[i].Id, "touche", false);

            if (bouton.Content is Control texte)
            {
                bouton.Content = null;

                bouton.Content = Ui.Row(
                    8,
                    new TextBlock
                    {
                        Text = "F" + (i + 1),
                        Classes = { "cle" },
                        FontWeight = FontWeight.Bold,
                    }.CentrerVerticalement(),
                    texte
                );
            }

            cles.Children.Add(bouton.Placer(0, i));
        }

        var haut = new Grid
        {
            Height = 54,
            ColumnDefinitions = new("*,Auto"),
            Margin = new(20, 0),
            Children = { Marque(elements), Etat(elements).Placer(0, 1) },
        };

        return new Grid
        {
            RowDefinitions = new("Auto,Auto,*,Auto,Auto"),
            Children =
            {
                haut,
                Ligne("#8dffa9", .55).Placer(1),
                elements.Page.Placer(2),
                Ligne("#8dffa9", .55).Placer(3),
                cles.Placer(4),
            },
        };
    }
}
