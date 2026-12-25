using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace RaxoShare.LauncherClient;

/// <summary>Décors des thèmes, entièrement dessinés ici : aucune image de jeu n'est reprise.</summary>
static class Decors
{
    static Color C(string hexa, double alpha = 1) => ThemeLauncher.Alpha(hexa, alpha);

    static IBrush B(string hexa, double alpha = 1) => new SolidColorBrush(C(hexa, alpha)).ToImmutable();

    /// <summary>Dégradé vertical.</summary>
    static IBrush DegradeVertical(params (Color Color, double At)[] etapesDegrade)
    {
        var degrade = new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative),
            EndPoint = new(0, 1, RelativeUnit.Relative),
        };

        foreach (var (couleur, position) in etapesDegrade)
        {
            degrade.GradientStops.Add(new(couleur, position));
        }

        return degrade.ToImmutable();
    }

    static IBrush Halo(Color couleur)
    {
        var clair = Color.FromArgb(0, couleur.R, couleur.G, couleur.B);

        return new RadialGradientBrush
        {
            GradientStops =
            {
                new(couleur, 0),
                new(Color.FromArgb((byte)(couleur.A * .55), couleur.R, couleur.G, couleur.B), .42),
                new(clair, 1),
            },
        }.ToImmutable();
    }

    static StreamGeometry Forme(IEnumerable<Point> points)
    {
        var geometrie = new StreamGeometry();
        using var trace = geometrie.Open();
        var premier = true;

        foreach (var point in points)
        {
            if (premier)
            {
                trace.BeginFigure(point, true);
            }
            else
            {
                trace.LineTo(point);
            }

            premier = false;
        }

        trace.EndFigure(true);
        return geometrie;
    }

    /// <summary>Surface sous une courbe, jusqu'en bas de l'écran.</summary>
    static StreamGeometry FormeSous(double largeur, double hauteur, Func<double, double> hauteurEn, double etape = 14)
    {
        var points = new List<Point> { new(0, hauteur) };

        for (double x = 0; x < largeur + etape; x += etape)
        {
            points.Add(new(x, hauteurEn(x)));
        }

        points.Add(new(largeur + etape, hauteur));
        return Forme(points);
    }

    // ---------- RaxoShare ----------
    public static void Raxo(DrawingContext dessin, double largeur, double hauteur, double temps)
    {
        var rayon = Math.Max(largeur, hauteur);

        dessin.FillRectangle(
            new LinearGradientBrush
            {
                StartPoint = new(0, 0, RelativeUnit.Relative),
                EndPoint = new(.2, 1, RelativeUnit.Relative),
                GradientStops = { new(Ambiance.At(.35, .078), 0), new(Ambiance.At(.255, .062), 1) },
            },
            new Rect(0, 0, largeur, hauteur)
        );

        void DessinerLueur(double x, double y, double vitesse, double phase, Color couleur)
        {
            var angle = (temps - 12) * vitesse + phase;

            dessin.DrawEllipse(
                Halo(couleur),
                null,
                new Point(
                    largeur * x + rayon * .09 * Math.Sin(angle),
                    hauteur * y + rayon * .07 * Math.Cos(angle * .8)
                ),
                rayon * .5,
                rayon * .5
            );
        }

        DessinerLueur(.08, .02, .08, 0, Ambiance.At(.56, .14, 0, .8));
        DessinerLueur(1.05, .42, .066, 2, Ambiance.At(.52, .13, 45, .65));
        DessinerLueur(.45, 1.2, .057, 4, Ambiance.At(.54, .13, -40, .6));
    }

    // ---------- Aurora : rideaux de lumière au-dessus d'un horizon ----------
    static readonly IBrush[] Rideaux =
    [
        .. new[] { ("#3bd66b", .34), ("#8cf04a", .26), ("#19b7a0", .30) }.Select(couple =>
            DegradeVertical(
                (C(couple.Item1, 0), 0),
                (C(couple.Item1, couple.Item2), .62),
                (C(couple.Item1, couple.Item2 * 1.5), .86),
                (C(couple.Item1, 0), 1)
            )
        ),
    ];

    static readonly IBrush Polaire = DegradeVertical(
        (C("#02060a"), 0),
        (C("#04151a"), .55),
        (C("#082a22"), .78),
        (C("#020706"), 1)
    );

    static readonly IBrush Horizon = Halo(C("#2fae5a", .5));

    public static void Aurora(DrawingContext dessin, double largeur, double hauteur, double temps)
    {
        dessin.FillRectangle(Polaire, new Rect(0, 0, largeur, hauteur));

        for (var i = 0; i < 70; i++)
        {
            dessin.FillRectangle(
                B("#dffff0", .16 + .34 * (i * 37 % 10) / 10.0),
                new Rect(
                    i * 733 % 1009 / 1009.0 * largeur,
                    i * 397 % 613 / 613.0 * hauteur * .5,
                    i % 9 == 0 ? 2.4 : 1.4,
                    i % 9 == 0 ? 2.4 : 1.4
                )
            );
        }

        for (var rang = 0; rang < 3; rang++)
        {
            double Low(double x) =>
                hauteur * (.44 + .07 * rang)
                + hauteur * .07 * Math.Sin(x / largeur * (3.6 + rang) + temps * (.16 + .05 * rang) + rang * 2)
                + hauteur * .025 * Math.Sin(x / largeur * 13 - temps * .3 + rang);

            // Un rideau est fait de bandes étroites, plus ou moins hautes : c'est ce qui donne les plis.
            for (double x = 0, etape = largeur / 72; x < largeur; x += etape)
            {
                var hauteurCourante =
                    hauteur
                    * (
                        .30
                        + .10 * Math.Sin(x / largeur * 21 + rang * 3 + temps * .4)
                        + .06 * Math.Sin(x / largeur * 47 - temps * .55)
                    );

                using (dessin.PushOpacity(.55 + .45 * Math.Sin(x / largeur * 9 + temps * .35 + rang * 1.7)))
                {
                    dessin.FillRectangle(
                        Rideaux[rang],
                        new Rect(x, Low(x) - hauteurCourante, etape + .6, hauteurCourante * 1.1)
                    );
                }
            }
        }

        dessin.DrawEllipse(Horizon, null, new Point(largeur * .5, hauteur * .8), largeur * .7, hauteur * .17);
    }

    // ---------- Lames : métal clair et grandes courbes ----------
    static readonly IBrush Metal = DegradeVertical((C("#f4f7f7"), 0), (C("#d5dcdd"), .55), (C("#b9c3c5"), 1));

    public static void Blades(DrawingContext dessin, double largeur, double hauteur, double temps)
    {
        dessin.FillRectangle(Metal, new Rect(0, 0, largeur, hauteur));

        for (var i = 0; i < 4; i++)
        {
            double rayon = Math.Max(largeur, hauteur) * (.38 + .17 * i);
            double angle = temps * .05 + i;

            dessin.DrawEllipse(
                null,
                new Pen(B("#ffffff", .5 - .08 * i), 26 + 20 * i),
                new Point(largeur * .72 + 22 * Math.Sin(angle), hauteur * .62 + 18 * Math.Cos(angle)),
                rayon,
                rayon
            );
        }

        dessin.DrawEllipse(
            Halo(C("#8fce3c", .5)),
            null,
            new Point(largeur * .72, hauteur * .62),
            hauteur * .5,
            hauteur * .5
        );
    }

    // ---------- XMB : l'onde ----------
    // Chaque mois a sa couleur, comme sur la console.
    static readonly string[] Mois =
    [
        "#5f6f86",
        "#a3862a",
        "#3f8a3c",
        "#b0467c",
        "#1c7a4a",
        "#6a4fa8",
        "#167f96",
        "#1a4fa6",
        "#5b2f8c",
        "#a8641c",
        "#7a4a2a",
        "#9b2b32",
    ];

    static readonly Color MoisCourants = Color.Parse(Mois[DateTime.Today.Month - 1]);
    static readonly IBrush Mer = DegradeVertical((Assombrir(.42), 0), (Assombrir(.8), .5), (Assombrir(.30), 1));

    /// <summary>Couleur du mois, pour accorder les pages à l'onde.</summary>
    public static string Tide(double facteur) => Assombrir(facteur).ToString();

    static Color Assombrir(double facteur) =>
        Color.FromRgb(
            (byte)(MoisCourants.R * facteur),
            (byte)(MoisCourants.G * facteur),
            (byte)(MoisCourants.B * facteur)
        );

    public static void Wave(DrawingContext dessin, double largeur, double hauteur, double temps)
    {
        dessin.FillRectangle(Mer, new Rect(0, 0, largeur, hauteur));

        dessin.DrawEllipse(
            Halo(C("#ffffff", .16)),
            null,
            new Point(largeur * .72, hauteur * .4),
            largeur * .5,
            hauteur * .6
        );

        for (var rang = 0; rang < 3; rang++)
        {
            double HauteurDeLigne(double x, double retard) =>
                hauteur * (.55 + .02 * rang)
                + hauteur
                    * .10
                    * Math.Sin(x / largeur * (2.6 + .5 * rang) + temps * (.22 + .06 * rang) + rang * 1.3 + retard)
                + hauteur * .035 * Math.Sin(x / largeur * 6.1 - temps * .3 + rang + retard * 1.6);

            var ruban = new List<Point>();

            for (double x = -20; x <= largeur + 20; x += 18)
            {
                ruban.Add(new(x, HauteurDeLigne(x, 0)));
            }

            for (var x = largeur + 20; x >= -20; x -= 18)
            {
                ruban.Add(new(x, HauteurDeLigne(x, .55 + .12 * rang) + hauteur * .05));
            }

            dessin.DrawGeometry(
                DegradeVertical((C("#ffffff", .20 - .04 * rang), 0), (C("#ffffff", .02), 1)),
                null,
                Forme(ruban)
            );

            var bord = new StreamGeometry();

            using (var trace = bord.Open())
            {
                trace.BeginFigure(new(-20, HauteurDeLigne(-20, 0)), false);

                for (double x = 0; x <= largeur + 20; x += 18)
                {
                    trace.LineTo(new(x, HauteurDeLigne(x, 0)));
                }

                trace.EndFigure(false);
            }

            dessin.DrawGeometry(null, new Pen(B("#ffffff", .42 - .1 * rang), 1.6), bord);
        }

        for (var i = 0; i < 46; i++)
        {
            double x = (i * 211 % 997 / 997.0 + temps * .004 * (1 + i % 3)) % 1 * largeur;
            double y = hauteur * (.5 + .16 * Math.Sin(i * 1.9 + temps * .12));
            double taille = 1.2 + i % 4 * .7;

            dessin.DrawEllipse(
                B("#ffffff", .2 + .3 * Math.Abs(Math.Sin(temps * .6 + i))),
                null,
                new Point(x, y),
                taille,
                taille
            );
        }
    }

    // ---------- Chaînes : mur blanc finement rayé ----------
    static readonly IBrush Blanc = DegradeVertical((C("#fbfcfd"), 0), (C("#e4e9ec"), 1));

    public static void Channels(DrawingContext dessin, double largeur, double hauteur, double temps)
    {
        dessin.FillRectangle(Blanc, new Rect(0, 0, largeur, hauteur));

        for (double y = 0; y < hauteur; y += 6)
        {
            dessin.FillRectangle(B("#b7c3ca", .13), new Rect(0, y, largeur, 2));
        }
    }

    // ---------- Monde des blocs ----------
    static readonly IBrush Ciel = DegradeVertical((C("#4fb0ff"), 0), (C("#a9dfff"), .75), (C("#d8f3ff"), 1));

    public static void Blocks(DrawingContext dessin, double largeur, double hauteur, double temps)
    {
        dessin.FillRectangle(Ciel, new Rect(0, 0, largeur, hauteur));

        // Collines en marches d'escalier : tout est aligné sur une grille, comme sur une vieille console.
        void DessinerColline(double position, double largeurCourante, double hauteurCourante, string face, string clair)
        {
            const double unite = 12;

            for (double y = 0; y < hauteurCourante; y += unite)
            {
                var moitie = Math.Round(largeurCourante / 2 * Math.Sqrt(1 - y / hauteurCourante) / unite) * unite;
                dessin.FillRectangle(B(face), new Rect(position - moitie, hauteur - y - unite, moitie * 2, unite + .5));
                dessin.FillRectangle(B(clair), new Rect(position - moitie, hauteur - y - unite, unite, unite + .5));
            }

            foreach (var (dx, dy) in new[] { (-.14, .5), (.1, .62), (.02, .34) })
            {
                dessin.FillRectangle(
                    B("#1f6b2a"),
                    new Rect(
                        position + Math.Round(dx * largeurCourante / unite) * unite,
                        hauteur - Math.Round(dy * hauteurCourante / unite) * unite,
                        unite,
                        unite * 2
                    )
                );
            }
        }

        DessinerColline(largeur * .16, largeur * .34, hauteur * .44, "#57c05a", "#a6ea84");
        DessinerColline(largeur * .84, largeur * .42, hauteur * .52, "#4db257", "#9be47d");
        DessinerColline(largeur * .5, largeur * .26, hauteur * .33, "#6fd069", "#b9f295");

        for (var i = 0; i < 5; i++)
        {
            const double unite = 14;
            double etendue = largeur + 340;
            double x = Math.Round(((i * .23 * etendue + temps * (9 + 3 * i)) % etendue - 240) / 2) * 2;
            double y = hauteur * (.07 + .085 * (i * 2 % 5));

            foreach (var (dx, dy, nombre) in new[] { (3, 0, 5), (1, 1, 10), (0, 2, 13), (1, 3, 11) })
            {
                dessin.FillRectangle(
                    B("#ffffff", .94),
                    new Rect(x + dx * unite, y + dy * unite, nombre * unite, unite + .5)
                );
            }

            dessin.FillRectangle(B("#bfe4fb"), new Rect(x + 2 * unite, y + 3.5 * unite, 9 * unite, unite * .5));
        }
    }

    /// <summary>Sol de briques sous la navigation du monde des blocs.</summary>
    public static void Bricks(DrawingContext dessin, double largeur, double hauteur)
    {
        dessin.FillRectangle(B("#c8622a"), new Rect(0, 0, largeur, hauteur));
        dessin.FillRectangle(B("#5fc14f"), new Rect(0, 0, largeur, 14));
        dessin.FillRectangle(B("#b4ef8a"), new Rect(0, 0, largeur, 5));

        for (var i = 0; i * 24 < largeur; i++)
        {
            dessin.FillRectangle(B("#5fc14f"), new Rect(i * 24, 14, 12, 6));
        }

        for (var rangee = 0; 26 + rangee * 26 < hauteur; rangee++)
        {
            var y = 26 + rangee * 26;
            dessin.FillRectangle(B("#6d2c10"), new Rect(0, y, largeur, 4));

            for (double x = rangee % 2 * 32 - 32; x < largeur; x += 64)
            {
                dessin.FillRectangle(B("#6d2c10"), new Rect(x, y, 4, 26));
                dessin.FillRectangle(B("#f0a56c"), new Rect(x + 4, y + 4, 60, 3));
            }
        }
    }

    // ---------- Zone émeraude : le décor défile sur trois plans ----------
    static readonly IBrush Azur = DegradeVertical((C("#0d49cf"), 0), (C("#2f8bff"), .5), (C("#9fe3ff"), .8));

    public static void Speed(DrawingContext dessin, double largeur, double hauteur, double temps)
    {
        dessin.FillRectangle(Azur, new Rect(0, 0, largeur, hauteur));

        for (var i = 0; i < 16; i++) // traits de vitesse
        {
            double etendue = largeur + 500;
            double x = largeur - (i * 271 % 883 / 883.0 * etendue + temps * (150 + 40 * (i % 4))) % etendue;

            dessin.FillRectangle(
                B("#ffffff", .16 + .1 * (i % 3)),
                new Rect(x, hauteur * (.05 + .55 * (i * 149 % 401) / 401.0), 120 + 60 * (i % 4), 3)
            );
        }

        dessin.DrawGeometry(
            B("#2f9e6b"),
            null,
            FormeSous(largeur, hauteur, x =>
                hauteur * .70
                - hauteur * .08 * Math.Sin((x + temps * 22) / 210)
                - hauteur * .03 * Math.Sin((x + temps * 22) / 80)
            )
        );

        double CollineProche(double x) =>
            hauteur * .82
            - hauteur * .05 * Math.Sin((x + temps * 70) / 300)
            - hauteur * .02 * Math.Sin((x + temps * 70) / 120);

        dessin.DrawGeometry(B("#8a4a1d"), null, FormeSous(largeur, hauteur, CollineProche));
        // Damier qui suit le relief
        const double cellule = 46;
        var decalage = temps * 70 % (cellule * 2);

        for (var i = -2; i * cellule < largeur + cellule * 2; i++)
        {
            for (var rangee = 0; rangee < 6; rangee++)
            {
                if ((i + rangee) % 2 != 0)
                {
                    continue;
                }

                double x = i * cellule - decalage;
                double y0 = CollineProche(x) + rangee * cellule;
                double y1 = CollineProche(x + cellule) + rangee * cellule;

                if (Math.Min(y0, y1) < hauteur)
                {
                    dessin.DrawGeometry(
                        B("#d98a3d"),
                        null,
                        Forme([
                            new(x, y0),
                            new(x + cellule + .5, y1),
                            new(x + cellule + .5, y1 + cellule),
                            new(x, y0 + cellule),
                        ])
                    );
                }
            }
        }

        var herbe = new List<Point>();

        for (double x = 0; x <= largeur + 14; x += 14)
        {
            herbe.Add(new(x, CollineProche(x) - 8));
        }

        for (var x = largeur + 14; x >= 0; x -= 14)
        {
            herbe.Add(new(x, CollineProche(x) + ((int)((x + temps * 70) / 14) % 2 == 0 ? 12 : 26)));
        }

        dessin.DrawGeometry(B("#35c94a"), null, Forme(herbe));
    }

    // ---------- Vice : soleil couchant, palmiers et mer ----------
    static readonly IBrush Crepuscule = DegradeVertical(
        (C("#1a0b45"), 0),
        (C("#5b1a7a"), .30),
        (C("#d13a8c"), .55),
        (C("#ff9a5a"), .69)
    );

    static readonly IBrush Soleil = DegradeVertical((C("#fff08a"), 0), (C("#ff9a4d"), .45), (C("#ff3d8f"), 1));
    static readonly IBrush Eau = DegradeVertical((C("#7a1f7c"), 0), (C("#1a0838"), 1));

    public static void Vice(DrawingContext dessin, double largeur, double hauteur, double temps)
    {
        dessin.FillRectangle(Crepuscule, new Rect(0, 0, largeur, hauteur));
        double mer = hauteur * .69;
        double rayon = hauteur * .24;
        double soleilX = largeur * .83;
        dessin.DrawEllipse(Halo(C("#ff5fae", .55)), null, new Point(soleilX, mer - rayon * .5), rayon * 2.4, rayon * 2);

        using (dessin.PushClip(new Rect(0, 0, largeur, mer)))
        {
            var bandes = new List<Rect>(); // le soleil est coupé par des bandes qui descendent
            dessin.DrawEllipse(Soleil, null, new Point(soleilX, mer - rayon * .35), rayon, rayon);

            for (var i = 0; i < 6; i++)
            {
                var facteur = (i + temps * .12 % 1) / 6;
                bandes.Add(new Rect(soleilX - rayon, mer - rayon * .95 * (1 - facteur), rayon * 2, 2 + 11 * facteur));
            }

            foreach (var zone in bandes)
            {
                dessin.FillRectangle(B("#c93b8d"), zone);
            }
        }

        // Immeubles au loin
        for (var i = 0; i < 26; i++)
        {
            double x = i / 26.0 * largeur;
            double hauteurCourante = hauteur * (.03 + .10 * (i * 7 % 11) / 11.0);
            double largeurCourante = largeur / 30;
            dessin.FillRectangle(B("#2a0d4f"), new Rect(x, mer - hauteurCourante, largeurCourante, hauteurCourante));

            for (var rang = 0; rang < 6; rang++)
            {
                if ((i * 5 + rang * 3) % 4 == 0)
                {
                    dessin.FillRectangle(
                        B("#ffd27a", .8),
                        new Rect(x + 6 + rang % 3 * largeurCourante / 4, mer - hauteurCourante + 8 + rang * 9, 3, 4)
                    );
                }
            }
        }

        dessin.FillRectangle(Eau, new Rect(0, mer, largeur, hauteur - mer));

        for (var i = 0; i < 22; i++)
        {
            double y = mer + (hauteur - mer) * Math.Pow(i / 22.0, 1.5);
            double moitie = rayon * (.3 + .75 * i / 22) * (.7 + .3 * Math.Sin(temps * 1.3 + i * 1.7));

            dessin.FillRectangle(
                B(i % 2 == 0 ? "#ff8fc0" : "#ffc07a", .5 - .018 * i),
                new Rect(soleilX - moitie, y, moitie * 2, 1.5 + i * .16)
            );
        }

        DessinerPalmier(dessin, largeur * .06, hauteur * 1.02, hauteur * .74, 1, temps);
        DessinerPalmier(dessin, largeur * .15, hauteur * 1.03, hauteur * .5, -1, temps + 2);
        DessinerPalmier(dessin, largeur * .955, hauteur * 1.02, hauteur * .64, -1, temps + 1);
    }

    static void DessinerPalmier(
        DrawingContext dessin,
        double x,
        double y,
        double hauteur,
        double inclinaison,
        double temps
    )
    {
        var sombre = B("#12042b");
        var haut = new Point(x + inclinaison * hauteur * .13 + 5 * Math.Sin(temps * .6), y - hauteur);
        var tronc = new StreamGeometry();

        using (var trace = tronc.Open())
        {
            trace.BeginFigure(new(x - hauteur * .022, y), true);
            trace.QuadraticBezierTo(new(x - inclinaison * hauteur * .03, y - hauteur * .55), haut);

            trace.QuadraticBezierTo(
                new(x - inclinaison * hauteur * .03 + hauteur * .035, y - hauteur * .5),
                new(x + hauteur * .026, y)
            );

            trace.EndFigure(true);
        }

        dessin.DrawGeometry(sombre, null, tronc);

        for (var i = 0; i < 9; i++)
        {
            double angle = Math.PI * (-.08 + i * .145) + .04 * Math.Sin(temps * .8 + i);
            double longueur = hauteur * (.30 + .05 * (i % 3));

            Point pointe = new(
                haut.X - Math.Cos(angle) * longueur,
                haut.Y - Math.Sin(angle) * longueur * .55 + longueur * .28
            );

            Point milieu = new(
                haut.X - Math.Cos(angle) * longueur * .55,
                haut.Y - Math.Sin(angle) * longueur * .85 - longueur * .08
            );

            var feuille = new StreamGeometry();

            using (var trace = feuille.Open())
            {
                trace.BeginFigure(haut, true);
                trace.QuadraticBezierTo(milieu, pointe);
                trace.QuadraticBezierTo(new(milieu.X, milieu.Y + longueur * .24), haut);
                trace.EndFigure(true);
            }

            dessin.DrawGeometry(sombre, null, feuille);
        }
    }

    // ---------- Parchemin ----------
    static readonly IBrush Papier = new RadialGradientBrush
    {
        Center = new(.5, .45, RelativeUnit.Relative),
        RadiusX = new(.85, RelativeUnit.Relative),
        RadiusY = new(.95, RelativeUnit.Relative),
        GradientStops = { new(C("#f4e7c3"), 0), new(C("#e8d6a8"), .6), new(C("#b8955a"), 1) },
    }.ToImmutable();

    public static void Parchment(DrawingContext dessin, double largeur, double hauteur, double temps)
    {
        dessin.FillRectangle(Papier, new Rect(0, 0, largeur, hauteur));

        IPen Crayon(double angle, double taille, bool pointille = false) =>
            new Pen(B("#7a5628", angle), taille, pointille ? new DashStyle([5, 5], 0) : null);

        // Relief d'une carte : courbes de niveau, chemin et rose des vents
        for (var rang = 0; rang < 2; rang++)
        {
            for (var i = 1; i < 7; i++)
            {
                double cx = largeur * (rang == 0 ? .2 : .86);
                double cy = hauteur * (rang == 0 ? .78 : .22);
                double rayon = i * hauteur * .055;

                dessin.DrawGeometry(
                    null,
                    Crayon(.20, 1.3),
                    Forme(
                        Enumerable
                            .Range(0, 60)
                            .Select(rangCourant =>
                            {
                                var angle = rangCourant * Math.PI / 30;
                                var distance =
                                    rayon * (1 + .16 * Math.Sin(angle * 3 + rang) + .08 * Math.Sin(angle * 5 + i * .4));

                                return new Point(
                                    cx + distance * 1.35 * Math.Cos(angle),
                                    cy + distance * Math.Sin(angle)
                                );
                            })
                    )
                );
            }
        }

        for (var i = 0; i < 9; i++)
        {
            double x = largeur * (.40 + .045 * i);
            double y = hauteur * (.86 + .03 * Math.Sin(i * 2.1));
            double taille = 15 + i * 5 % 11;

            dessin.DrawGeometry(
                null,
                Crayon(.28, 1.6),
                Geometry.Parse(
                    FormattableString.Invariant(
                        $"M{x - taille} {y}L{x} {y - taille * 1.3}L{x + taille} {y}M{x} {y - taille * 1.3}L{x + taille * .3} {y - taille * .3}"
                    )
                )
            );
        }

        double roueX = largeur * .93;
        double roueY = hauteur * .84;
        double rayonSoleil = hauteur * .085;

        for (var i = 0; i < 8; i++)
        {
            double angle = i * Math.PI / 4;
            double grand = i % 2 == 0 ? rayonSoleil : rayonSoleil * .55;

            Point P(double distance, double angleCourant) =>
                new(roueX + distance * Math.Cos(angleCourant), roueY + distance * Math.Sin(angleCourant));

            dessin.DrawGeometry(
                B("#7a5628", i % 2 == 0 ? .34 : .2),
                null,
                Forme([P(grand, angle), P(rayonSoleil * .18, angle + .39), new(roueX, roueY)])
            );

            dessin.DrawGeometry(
                null,
                Crayon(.34, 1.1),
                Forme([P(grand, angle), P(rayonSoleil * .18, angle + .39), P(rayonSoleil * .18, angle - .39)])
            );
        }

        dessin.DrawEllipse(null, Crayon(.34, 1.5), new Point(roueX, roueY), rayonSoleil * .72, rayonSoleil * .72);
        dessin.DrawRectangle(null, Crayon(.36, 2.5), new Rect(14, 14, largeur - 28, hauteur - 28));
        dessin.DrawRectangle(null, Crayon(.26, 1), new Rect(21, 21, largeur - 42, hauteur - 42));
    }

    // ---------- Simples ----------
    public static void Plain(DrawingContext dessin, double largeur, double hauteur, double temps) { }

    public static void Terminal(DrawingContext dessin, double largeur, double hauteur, double temps)
    {
        dessin.FillRectangle(B("#020a04"), new Rect(0, 0, largeur, hauteur));

        dessin.DrawEllipse(
            Halo(C("#0f5a2a", .42)),
            null,
            new Point(largeur / 2, hauteur / 2),
            largeur * .65,
            hauteur * .8
        );

        for (double y = 0; y < hauteur; y += 4)
        {
            dessin.FillRectangle(B("#000000", .30), new Rect(0, y, largeur, 1.6));
        }
    }
}
