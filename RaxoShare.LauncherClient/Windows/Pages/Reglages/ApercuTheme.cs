using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Miniature d'un thème : son vrai décor, et le plan de son accueil dessiné par-dessus à l'échelle d'une fenêtre de
/// 1440 x 900.
/// </summary>
sealed class ApercuTheme : Control
{
    const double Largeur = 1440;
    const double Hauteur = 900;

    readonly ThemeLauncher _theme;

    public ApercuTheme(ThemeLauncher theme)
    {
        _theme = theme;
        ClipToBounds = true;
    }

    protected override Size MeasureOverride(Size available) =>
        new(available.Width, Math.Round(available.Width * Hauteur / Largeur));

    static readonly string[] Jaquettes =
    [
        "#e4574c",
        "#3a78d8",
        "#f0b03a",
        "#5aae5c",
        "#8d5cc4",
        "#e07fae",
        "#3fb0a8",
        "#c96b35",
        "#5d6b8a",
    ];

    public override void Render(DrawingContext c)
    {
        using var echelle = c.PushTransform(Matrix.CreateScale(Bounds.Width / Largeur, Bounds.Height / Hauteur));
        using var decoupe = c.PushClip(new Rect(0, 0, Largeur, Hauteur));
        c.FillRectangle(new SolidColorBrush(Color.Parse(_theme.Bg)), new Rect(0, 0, Largeur, Hauteur));
        _theme.Wall(c, Largeur, Hauteur, 12);

        IBrush B(string couleur, double alpha = 1) => new SolidColorBrush(ThemeLauncher.Alpha(couleur, alpha));

        void DessinerBoite(
            double x,
            double y,
            double largeur,
            double hauteur,
            IBrush pinceau,
            double rayon = 0,
            IPen? bord = null
        ) => c.DrawRectangle(pinceau, bord, new RoundedRect(new Rect(x, y, largeur, hauteur), rayon));

        void Cover(int i, double x, double y, double largeur, double hauteur, double rayon = 0) =>
            DessinerBoite(
                x,
                y,
                largeur,
                hauteur,
                B(Jaquettes[i % Jaquettes.Length]),
                rayon,
                new Pen(B("#ffffff", .35), 3)
            );

        void Mots(string texte, double x, double y, double taille, string? couleur = null) =>
            c.DrawText(
                new FormattedText(
                    _theme.Caps ? texte.ToUpper() : texte,
                    System.Globalization.CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(_theme.Display, FontStyle.Normal, _theme.TitleWeight),
                    taille * _theme.TitleScale,
                    B(couleur ?? _theme.Ink)
                ),
                new Point(x, y)
            );

        void DessinerBarres(double x, double y, double largeur, int rang, double alpha = .55)
        {
            for (var i = 0; i < rang; i++)
            {
                DessinerBoite(x, y + i * 30, largeur * (i == rang - 1 ? .6 : 1), 12, B(_theme.Ink, alpha), 6);
            }
        }

        switch (_theme.Nav)
        {
            case TypeNavigation.Dock:
                Mots("Bonsoir", 80, 190, 90);
                DessinerBarres(84, 330, 420, 3);
                DessinerBoite(84, 460, 220, 70, B(_theme.Acc), 35);
                Cover(0, 930, 220, 270, 380, 10);
                DessinerBoite(900, 220, 32, 380, B("#8d2f29"));

                for (var i = 0; i < 6; i++)
                {
                    Cover(i + 1, 90 + i * 130, 610, 84, 116, 5);
                }

                DessinerBoite(420, 770, 600, 92, B(_theme.Solid, .96), 46);
                DessinerBoite(436, 784, 150, 64, B(_theme.Ink), 32);

                for (var i = 0; i < 5; i++)
                {
                    DessinerBoite(620 + i * 78, 794, 44, 44, B(_theme.Ink, .5), 14);
                }

                break;
            case TypeNavigation.Tabs:
                for (var i = 0; i < 6; i++)
                {
                    DessinerBoite(380 + i * 120, 40, 90, 14, B(_theme.Ink, i == 0 ? 1 : .4), 7);
                }

                DessinerBoite(380, 66, 90, 6, B(_theme.Acc));

                for (var i = 4; i >= 1; i--)
                {
                    foreach (var sens in new[] { -1, 1 })
                    {
                        double x = 720 + sens * (170 + i * 105);
                        double largeur = 84;
                        var geometrie = new StreamGeometry();

                        using (var trace = geometrie.Open())
                        {
                            trace.BeginFigure(new(x - sens * largeur / 2, 190), true);
                            trace.LineTo(new(x + sens * largeur / 2, 225));
                            trace.LineTo(new(x + sens * largeur / 2, 565));
                            trace.LineTo(new(x - sens * largeur / 2, 600));
                            trace.EndFigure(true);
                        }

                        c.DrawGeometry(B(Jaquettes[(i * 2 + sens + 9) % 9]), new Pen(B("#ffffff", .3), 2), geometrie);
                    }
                }

                Cover(1, 570, 150, 300, 450);

                using (c.PushOpacity(.25))
                {
                    Cover(1, 570, 606, 300, 90);
                }

                DessinerBoite(520, 730, 400, 26, B(_theme.Ink), 13);
                DessinerBoite(0, 850, Largeur, 50, B("#000000", .6));
                break;
            case TypeNavigation.Blades:
                DessinerBoite(120, 20, 1000, 860, B("#ffffff", .75));
                DessinerBoite(20, 20, 110, 860, B("#6cae1f"), 26);

                for (var i = 0; i < 5; i++)
                {
                    DessinerBoite(
                        1110 + i * 62,
                        20,
                        72,
                        860,
                        B(new[] { "#e07a18", "#2f8fc4", "#8a55b8", "#c94b7c", "#2aa08f" }[i]),
                        26
                    );
                }

                Mots("Bonsoir", 180, 70, 76);

                for (var i = 0; i < 5; i++)
                {
                    DessinerBoite(180, 220 + i * 120, 420, 96, B(_theme.Ink, i == 0 ? .85 : .12), 12);
                }

                Cover(3, 680, 220, 380, 400, 14);
                DessinerBoite(680, 660, 380, 150, B("#ffffff"), 14);
                break;
            case TypeNavigation.Cross:
                for (var i = 0; i < 6; i++)
                {
                    DessinerBoite(
                        150 + i * 190,
                        i == 1 ? 210 : 230,
                        i == 1 ? 110 : 76,
                        i == 1 ? 110 : 76,
                        B("#ffffff", i == 1 ? 1 : .5),
                        20
                    );
                }

                for (var i = 0; i < 5; i++)
                {
                    Cover(i, 350, 370 + i * 100, 66, 80);

                    DessinerBoite(
                        460,
                        396 + i * 100,
                        i == 0 ? 460 : 320,
                        i == 0 ? 30 : 18,
                        B("#ffffff", i == 0 ? 1 : .55),
                        9
                    );
                }

                break;
            case TypeNavigation.Channels:
                for (var i = 0; i < 12; i++)
                {
                    double x = 110 + i % 4 * 312;
                    double y = 50 + i / 4 * 220;

                    DessinerBoite(
                        x,
                        y,
                        284,
                        194,
                        i < 10 ? B(Jaquettes[i % 9]) : B("#dfe6ea"),
                        30,
                        new Pen(B(i == 0 ? "#2fb4e6" : "#b9c5cc"), 8)
                    );
                }

                DessinerBoite(0, 760, Largeur, 140, B("#dbe3e7"));
                DessinerBoite(0, 756, Largeur, 8, B("#2fb4e6"));
                DessinerBoite(60, 780, 100, 100, B("#ffffff"), 50, new Pen(B("#b9c5cc"), 7));
                DessinerBoite(1280, 780, 100, 100, B("#ffffff"), 50, new Pen(B("#b9c5cc"), 7));
                Mots("20:26", 630, 780, 76);
                break;
            case TypeNavigation.Ground:
                DessinerBoite(60, 60, 820, 180, B(_theme.Solid), 8, new Pen(B("#5a2a06"), 9));
                Mots("MONDE 1-1", 100, 116, 84);

                for (var i = 0; i < 6; i++)
                {
                    var y = 560 + 50 * Math.Sin(i * 1.15);

                    DessinerBoite(
                        110 + i * 240,
                        y,
                        120,
                        44,
                        B(i == 0 ? "#ffc22e" : "#d3261f"),
                        22,
                        new Pen(B("#5a2a06"), 7)
                    );

                    Cover(i, 125 + i * 240, y - 150, 92, 136);

                    for (var rang = 0; rang < 3; rang++)
                    {
                        DessinerBoite(250 + i * 240 + rang * 34, y + 14, 14, 14, B("#fff4cf"));
                    }
                }

                using (c.PushTransform(Matrix.CreateTranslation(0, 780)))
                {
                    Decors.Bricks(c, Largeur, 120);
                }

                for (var i = 0; i < 8; i++)
                {
                    DessinerBoite(
                        350 + i * 98,
                        i == 0 ? 708 : 724,
                        78,
                        78,
                        B(i == 0 ? "#d3261f" : "#ffc22e"),
                        6,
                        new Pen(B("#5a2a06"), 7)
                    );
                }

                break;
            case TypeNavigation.Slant:
                DessinerBoite(0, 0, Largeur, 96, B("#061f5c", .9));
                DessinerBoite(0, 96, Largeur, 10, B("#e5322d"));

                using (c.PushTransform(new Matrix(1, 0, -.24, 1, 90, 0)))
                {
                    for (var i = 0; i < 6; i++)
                    {
                        DessinerBoite(200 + i * 150, 24, 136, 50, B(i == 0 ? "#ffd21f" : "#1f56c8"));
                    }

                    double x = 120;

                    for (var i = 0; i < 6; i++)
                    {
                        var largeur = i == 1 ? 480.0 : 140;

                        DessinerBoite(
                            x,
                            150,
                            largeur,
                            480,
                            B(Jaquettes[i]),
                            0,
                            new Pen(B(i == 1 ? "#ffd21f" : "#ffffff"), 9)
                        );

                        x += largeur + 16;
                    }
                }

                DessinerBoite(0, 680, Largeur, 130, B("#061f5c", .94));
                DessinerBoite(0, 680, Largeur, 9, B("#ffd21f"));
                DessinerBoite(0, 804, Largeur, 9, B("#ffd21f"));
                Mots("ZONE 01", 90, 700, 84);
                break;
            case TypeNavigation.Pause:
                for (var i = 0; i < 6; i++)
                {
                    DessinerBoite(60 + i * 222, 96, 210, 54, B(i == 0 ? "#fff2fb" : "#100022", i == 0 ? 1 : .6));
                    DessinerBoite(60 + i * 222, 90, 210, 8, B("#ff5fae"));
                }

                Mots("Bonsoir", 1020, 200, 100, "#ffffff");
                DessinerBoite(60, 190, 900, 650, B("#0d0018"));
                DessinerBoite(1010, 660, 370, 180, B("#1b0733", .85));
                DessinerBoite(1040, 770, 170, 46, B(_theme.Acc));

                foreach (
                    var (i, x, y, largeur, hauteur) in new[]
                    {
                        (0, 74, 204, 284, 200),
                        (1, 370, 204, 284, 200),
                        (2, 666, 204, 280, 306),
                        (3, 74, 416, 210, 200),
                        (4, 74, 628, 210, 198),
                        (5, 296, 416, 358, 410),
                        (6, 666, 522, 280, 304),
                    }
                )
                {
                    DessinerBoite(x, y, largeur, hauteur, B(Jaquettes[i]));
                }

                break;
            case TypeNavigation.Book:
                for (var i = 0; i < 7; i++)
                {
                    DessinerBoite(
                        26,
                        160 + i * 86,
                        i == 0 ? 116 : 88,
                        70,
                        B(i == 0 ? "#2b5f35" : "#7c3527"),
                        30,
                        new Pen(B("#c79a4b"), 4)
                    );
                }

                Mots("Inventaire", 190, 70, 84);

                for (var i = 0; i < 16; i++)
                {
                    double x = 190 + i % 4 * 162;
                    double y = 210 + i / 4 * 152;

                    DessinerBoite(
                        x,
                        y,
                        142,
                        132,
                        B("#785020", .22),
                        8,
                        new Pen(B(i == 1 ? "#e8b84a" : "#8a6a3a"), i == 1 ? 10 : 5)
                    );

                    if (i < 10)
                    {
                        Cover(i, x + 36, y + 18, 70, 96);
                    }
                }

                DessinerBoite(880, 110, 480, 700, B("#fff9e6", .5), 8, new Pen(B("#b07a1e"), 5));
                Cover(1, 1010, 170, 220, 310);
                DessinerBarres(960, 540, 320, 4);
                break;
            case TypeNavigation.Side:
                DessinerBoite(0, 0, 290, Hauteur, B("#ffffff"));
                DessinerBoite(290, 0, 3, Hauteur, B("#dfe3e8"));

                for (var i = 0; i < 7; i++)
                {
                    if (i == 0)
                    {
                        DessinerBoite(24, 130, 242, 64, B("#e8effd"), 14);
                    }

                    DessinerBoite(50, 150 + i * 80, 150, 22, B(i == 0 ? _theme.Acc : _theme.Mut, i == 0 ? 1 : .55), 11);
                }

                Mots("Bonsoir", 350, 60, 80);

                for (var rangee = 0; rangee < 2; rangee++)
                {
                    DessinerBoite(350, 210 + rangee * 340, 220, 24, B(_theme.Ink), 12);

                    for (var i = 0; i < 6; i++)
                    {
                        Cover(i + rangee * 4, 350 + i * 180, 260 + rangee * 340, 150, 212, 6);
                    }
                }

                break;
            case TypeNavigation.Top:
                for (var i = 0; i < 6; i++)
                {
                    DessinerBoite(80 + i * 140, 60, 100, 14, B(_theme.Ink, i == 0 ? 1 : .4), 7);
                }

                DessinerBoite(
                    860,
                    0,
                    580,
                    Hauteur,
                    new LinearGradientBrush
                    {
                        StartPoint = new(0, 0, RelativeUnit.Relative),
                        EndPoint = new(1, 0, RelativeUnit.Relative),
                        GradientStops = { new(Colors.Black, 0), new(Color.Parse("#3a78d8"), 1) },
                    }
                );

                for (var i = 0; i < 7; i++)
                {
                    using (c.PushOpacity(i == 1 ? 1 : .4))
                    {
                        Mots(
                            new[] { "Mario Kart", "Animal Crossing", "Sonic", "Zelda", "Metroid", "Tetris", "Okami" }[
                                i
                            ],
                            80,
                            160 + i * 96,
                            72
                        );
                    }
                }

                break;
            default:
                Mots("> Bonsoir_", 50, 40, 62);
                DessinerBoite(0, 130, Largeur, 3, B(_theme.Ink, .6));

                for (var i = 0; i < 14; i++)
                {
                    if (i == 2)
                    {
                        DessinerBoite(50, 168 + i * 44, 900, 40, B(_theme.Acc));
                    }

                    var encre = i == 2 ? _theme.AccInk : _theme.Ink;
                    DessinerBoite(70, 180 + i * 44, 200 + i * 67 % 180, 14, B(encre, .8));
                    DessinerBoite(560, 180 + i * 44, 130, 14, B(encre, .5));
                    DessinerBoite(830, 180 + i * 44, 80, 14, B(encre, .5));
                }

                DessinerBoite(1010, 170, 380, 620, B("#000000", 0), 0, new Pen(B(_theme.Mut), 3));
                Cover(3, 1050, 210, 230, 320);
                DessinerBarres(1050, 580, 300, 4);

                for (var i = 0; i < 8; i++)
                {
                    DessinerBoite(30 + i * 174, 836, 160, 40, B(i == 0 ? _theme.Acc : _theme.Ink, i == 0 ? 1 : .16));
                }

                break;
        }
    }
}
