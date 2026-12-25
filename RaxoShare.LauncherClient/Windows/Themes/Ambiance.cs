using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace RaxoShare.LauncherClient;

/// <summary>Couleur d'ambiance : toute l'interface se teinte selon le jeu mis en avant, ou selon le profil.
/// Les pinceaux de Ui sont partagés : changer leur couleur suffit à repeindre l'écran.</summary>
static class Ambiance
{
    static double _teinte = 340;
    static double _vif = 1;
    static double _teinteDepart;
    static double _vifDepart;
    static double _teinteArrivee = 340;
    static double _vifArrivee = 1;

    static int _demandes;
    static readonly Stopwatch Horloge = new();
    static readonly DispatcherTimer Minuterie = new() { Interval = TimeSpan.FromMilliseconds(33) };
    static readonly Dictionary<string, (double, double)?> Connus = [];
    static string _profil = "#a3216b";

    /// <summary>Signale au fond d'écran qu'il doit se redessiner.</summary>
    public static event Action? Changed;

    static Ambiance()
    {
        Minuterie.Tick += (_, _) =>
        {
            var avancee = Math.Min(1, Horloge.Elapsed.TotalSeconds / 1.3);
            var avanceeCourante = 1 - Math.Pow(1 - avancee, 3);
            _teinte = _teinteDepart + (_teinteArrivee - _teinteDepart) * avanceeCourante;
            _vif = _vifDepart + (_vifArrivee - _vifDepart) * avanceeCourante;

            if (avancee >= 1)
            {
                Minuterie.Stop();
            }

            Peindre();
        };

        Peindre();
    }

    public static Color At(double clarte, double chroma, double decalage = 0, double alpha = 1) =>
        Oklch(clarte, chroma * _vif, _teinte + decalage, alpha);

    static void Peindre()
    {
        var theme = ThemeLauncher.Current;

        if (!theme.FollowsGame)
        {
            Ui.Bg.Color = Color.Parse(theme.Bg);
            Ui.Deep.Color = Color.Parse(theme.Deep);
            Ui.Solid.Color = Color.Parse(theme.Solid);
            Ui.Mut.Color = Color.Parse(theme.Mut);
            Changed?.Invoke();
            return;
        }

        Ui.Bg.Color = At(.35, .078);
        Ui.Deep.Color = At(.255, .062);
        Ui.Solid.Color = At(.4, .08);
        Ui.Mut.Color = At(.86, .035);
        Changed?.Invoke();
    }

    /// <summary>Repeint aux couleurs du thème qui vient d'être appliqué.</summary>
    public static void Reset()
    {
        Minuterie.Stop();
        Peindre();
    }

    /// <summary>Couleur du profil, utilisée quand aucun jeu n'est mis en avant.</summary>
    public static void Profile(string hexa)
    {
        _profil = hexa;
    }

    public static void Rest()
    {
        _demandes++;
        var couleur = Color.Parse(_profil);
        Aller(ToOklch(couleur.R, couleur.G, couleur.B).Hue, 1);
    }

    public static async void Follow(SessionLauncher session, RaxoShare.Commun.InfosJeu jeu)
    {
        var demande = ++_demandes;

        if (!Connus.TryGetValue(jeu.Id, out var trouve))
        {
            var image = await session.Cover(jeu);

            if (image is not null)
            {
                Connus[jeu.Id] = trouve = CouleurDominante(image);
            }
        }

        if (demande != _demandes)
        {
            return;
        }

        if (trouve is { } couleur)
        {
            Aller(couleur.Item1, couleur.Item2);
        }
        else
        {
            Rest();
        }
    }

    static void Aller(double teinte, double vif)
    {
        teinte = _teinte + ((teinte - _teinte) % 360 + 540) % 360 - 180; // par le plus court chemin

        if (!ThemeLauncher.Current.FollowsGame)
        {
            return;
        }

        if (Math.Abs(teinte - _teinteArrivee) < .5 && Math.Abs(vif - _vifArrivee) < .02)
        {
            return;
        }

        _teinteDepart = _teinte;
        _vifDepart = _vif;
        _teinteArrivee = teinte;
        _vifArrivee = vif;

        if (!FonctionsWindows.Animations)
        {
            _teinte = teinte;
            _vif = vif;
            Peindre();
            return;
        }

        Horloge.Restart();
        Minuterie.Start();
    }

    /// <summary>Famille de teintes la plus présente dans une jaquette ; les gris sont ignorés.</summary>
    static (double, double)? CouleurDominante(Bitmap source)
    {
        const int nombre = 28;

        try
        {
            using var petit = source.CreateScaledBitmap(new(nombre, nombre), BitmapInterpolationMode.MediumQuality);
            var donnees = new byte[nombre * nombre * 4];
            var empreinteAttendue = GCHandle.Alloc(donnees, GCHandleType.Pinned);

            try
            {
                petit.CopyPixels(
                    new PixelRect(0, 0, nombre, nombre),
                    empreinteAttendue.AddrOfPinnedObject(),
                    donnees.Length,
                    nombre * 4
                );
            }
            finally
            {
                empreinteAttendue.Free();
            }

            var rgba = petit.Format == Avalonia.Platform.PixelFormats.Rgba8888;
            var bins = new double[18];

            for (var i = 0; i < donnees.Length; i += 4)
            {
                var (teinte, chroma) = ToOklch(
                    donnees[i + (rgba ? 0 : 2)],
                    donnees[i + 1],
                    donnees[i + (rgba ? 2 : 0)]
                );

                if (chroma > .04)
                {
                    bins[(int)(teinte / 20) % 18] += chroma;
                }
            }

            var score = Enumerable
                .Range(0, 18)
                .Select(i => bins[i] + .6 * (bins[(i + 1) % 18] + bins[(i + 17) % 18]))
                .ToArray();

            var haut = Array.IndexOf(score, score.Max());
            return (haut * 20 + 10, Math.Min(1.15, .35 + score[haut] / 28));
        }
        catch (Exception)
        {
            return null;
        }
    }

    static (double Hue, double Chroma) ToOklch(double rouge, double vert, double composanteB)
    {
        static double Lineariser(double valeur) =>
            (valeur /= 255) <= .04045 ? valeur / 12.92 : Math.Pow((valeur + .055) / 1.055, 2.4);

        rouge = Lineariser(rouge);
        vert = Lineariser(vert);
        composanteB = Lineariser(composanteB);
        double clarte = Math.Cbrt(.4122 * rouge + .5363 * vert + .0515 * composanteB);
        double cubique = Math.Cbrt(.2119 * rouge + .6807 * vert + .1074 * composanteB);
        double cubiqueS = Math.Cbrt(.0883 * rouge + .2817 * vert + .63 * composanteB);
        double x = 1.978 * clarte - 2.4286 * cubique + .4506 * cubiqueS;
        double y = .0259 * clarte + .7828 * cubique - .8087 * cubiqueS;
        return ((Math.Atan2(y, x) * 180 / Math.PI + 360) % 360, Math.Sqrt(x * x + y * y));
    }

    public static Color Oklch(double clair, double chroma, double teinte, double alpha = 1)
    {
        double composanteA = chroma * Math.Cos(teinte * Math.PI / 180);
        double composanteB = chroma * Math.Sin(teinte * Math.PI / 180);
        double clarte = Math.Pow(clair + .3963 * composanteA + .2158 * composanteB, 3);
        double cubique = Math.Pow(clair - .1056 * composanteA - .0639 * composanteB, 3);
        double cubiqueS = Math.Pow(clair - .0895 * composanteA - 1.2915 * composanteB, 3);

        static byte Borner(double valeur) =>
            (byte)
                Math.Round(
                    255
                        * Math.Clamp(
                            valeur <= .0031308 ? 12.92 * valeur : 1.055 * Math.Pow(valeur, 1 / 2.4) - .055,
                            0,
                            1
                        )
                );

        return Color.FromArgb(
            (byte)(alpha * 255),
            Borner(4.0767 * clarte - 3.3077 * cubique + .2310 * cubiqueS),
            Borner(-1.2685 * clarte + 2.6098 * cubique - .3413 * cubiqueS),
            Borner(-.0042 * clarte - .7034 * cubique + 1.7076 * cubiqueS)
        );
    }
}
