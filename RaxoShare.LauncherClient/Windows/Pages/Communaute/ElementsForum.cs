using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>Éléments communs aux forums et aux messages.</summary>
static class ElementsForum
{
    static readonly string[] Icones =
    [
        "M4 5h16v11.4H11L6.6 20v-3.6H4zM8 9.2h8M8 12.4h5",
        "M7.4 8.4h9.2a4.4 4.4 0 0 1 4.3 5.3l-.6 2.7a2.2 2.2 0 0 1-3.8.9l-1.7-2H9.2l-1.7 2a2.2 2.2 0 0 1-3.8-.9l-.6-2.7a4.4 4.4 0 0 1 4.3-5.3zM8 10.6v3M6.5 12.1h3M15.6 12.1h.1",
        "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM9.6 9.4a2.5 2.5 0 1 1 3.6 2.3c-.8.4-1.2.9-1.2 1.8M12 16.6v.1",
    ];

    static readonly (string From, string To)[] Tons =
    [
        ("#b8453a", "#7d2752"),
        ("#3d58a8", "#553079"),
        ("#24857a", "#2c456e"),
        ("#a8682a", "#7a3040"),
        ("#7a3f9c", "#3f3577"),
    ];

    /// <summary>Dégradé du forum ; les autres thèmes gardent leur propre couleur de carte.</summary>
    static IBrush Nuance(int i)
    {
        if (!ThemeLauncher.Current.FollowsGame)
        {
            return Ui.Panel;
        }

        return new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative),
            EndPoint = new(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new(Color.Parse(Tons[i % Tons.Length].From), 0),
                new(Color.Parse(Tons[i % Tons.Length].To), 1),
            },
        }.ToImmutable();
    }

    public static Avalonia.Controls.Shapes.Path Icon(string donnees, double taille, IBrush couleur) =>
        new()
        {
            Data = Geometry.Parse(donnees),
            Stroke = couleur,
            StrokeThickness = 1.7,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Width = taille,
            Height = taille,
            Stretch = Stretch.Uniform,
        };

    /// <summary>Grande carte d'un forum, avec son dernier sujet.</summary>
    public static Control Forum(Bureau bureau, InfosForum forum, int i)
    {
        var repere = Icon(Icones[i % Icones.Length], 150, Ui.Veil(0.14));
        repere.HorizontalAlignment = HorizontalAlignment.Right;
        repere.VerticalAlignment = VerticalAlignment.Bottom;
        repere.Margin = new(0, 0, -26, -34);
        Control dernier;

        if (forum.Last is { } sujet)
        {
            dernier = Ui.Column(
                2,
                Line(sujet.Title, 16, Ui.Ink, true),
                Line($"{sujet.LastAuthor}, {Ui.When(sujet.LastDate)}", 14, Ui.Veil(0.85))
            );
        }
        else
        {
            dernier = Ui.Text(
                forum.CanCreate ? "Ouvrez le premier sujet." : "Aucun sujet pour l'instant.",
                15,
                Ui.Veil(0.85)
            );
        }

        dernier.VerticalAlignment = VerticalAlignment.Bottom;

        var texte = Ui.Column(
            6,
            Ui.Title(forum.Name, 28),
            Ui.Text(forum.Description, 15, Ui.Veil(0.90)),
            Ui.Text(
                $"{Ui.Plural(forum.Topics, "sujet", "sujets")}, {Ui.Plural(forum.Posts, "message", "messages")}{(forum.Locked ? ", fermé" : "")}",
                14,
                Ui.Sun,
                true
            )
        );

        var carte = new Border
        {
            Height = 226,
            CornerRadius = Ui.R(30),
            ClipToBounds = true,
            Background = Nuance(i),
            Child = new Panel
            {
                Children =
                {
                    repere,
                    new Panel { Margin = new(28, 26), Children = { texte, dernier } },
                },
            },
        };

        var bouton = VisuelsJeu.Bare(carte, () => bureau.Go(new PageForum(bureau, forum.Id)), "Forum " + forum.Name);
        bouton.Classes.Add("pop");
        return bouton;
    }

    public static TextBlock Line(string texte, double taille, IBrush couleur, bool gras = false) =>
        new()
        {
            Text = texte.ReplaceLineEndings(" "),
            FontSize = taille,
            Foreground = couleur,
            FontWeight = gras ? FontWeight.Bold : FontWeight.Medium,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
        };

    /// <summary>Bouton qui demande confirmation dans une bulle.</summary>
    public static Button Confirm(string texte, string avertissement, Action action)
    {
        var bouton = Small(texte, () => { });
        var volet = new Flyout();

        var valider = Ui.Button(
            texte,
            () =>
            {
                volet.Hide();
                action();
            },
            true
        );

        volet.Content = Ui.Column(
            14,
            Ui.Text(avertissement, 15, null, true),
            Ui.Row(10, valider, Ui.Button("Annuler", volet.Hide))
        );

        bouton.Flyout = volet;
        return bouton;
    }

    public static Button Small(string texte, Action auClic)
    {
        var bouton = Ui.Button(texte, auClic);
        bouton.MinHeight = 38;
        bouton.Padding = new(17, 4);
        bouton.FontSize = 14;
        bouton.CornerRadius = Ui.R(19);
        bouton.VerticalAlignment = VerticalAlignment.Center;
        return bouton;
    }

    public static TextBox Editor(string indication, int maximum, double hauteur = 120)
    {
        var saisie = new TextBox
        {
            PlaceholderText = indication,
            MaxLength = maximum,
            MinHeight = hauteur,
            MaxHeight = 320,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalContentAlignment = VerticalAlignment.Top,
        };

        Avalonia.Automation.AutomationProperties.SetName(saisie, indication);
        return saisie;
    }

    /// <summary>Signaler un message : le motif est facultatif.</summary>
    public static Button Report(Bureau bureau, string genre, string id)
    {
        var bouton = Small("Signaler", () => { });
        var volet = new Flyout();

        var motif = new TextBox
        {
            PlaceholderText = "Motif (facultatif)",
            MaxLength = 300,
            Width = 320,
            MinHeight = 48,
        };

        volet.Content = Ui.Column(
            14,
            Ui.Text("Signaler ce message aux modérateurs ?", 15, null, true),
            motif,
            Ui.Row(
                10,
                Ui.Button(
                    "Signaler",
                    () =>
                    {
                        volet.Hide();

                        bureau.Run(async () =>
                        {
                            await bureau.Session.Server.ReportContentAsync(genre, id, motif.Text ?? "");
                            bureau.Notify("Merci, les modérateurs vont le lire.");
                        });
                    },
                    true
                ),
                Ui.Button("Annuler", volet.Hide)
            )
        );

        bouton.Flyout = volet;
        return bouton;
    }

    public static Control Pager(int page, int pages, Action<int> aller)
    {
        if (pages < 2)
        {
            return new Panel();
        }

        return Ui.Wrap(
            8,
            Enumerable
                .Range(1, pages)
                .Select(i =>
                {
                    var bouton = Small(i.ToString(), () => aller(i));
                    bouton.Classes.Set("choisi", i == page);
                    return (Control)bouton;
                })
        );
    }
}
