using Avalonia;
using Avalonia.Media;

namespace RaxoShare.LauncherClient;

/// <summary>Le « R » du logo, qui remplace la première lettre de RaxoShare.</summary>
static class SymboleRaxo
{
    public static readonly StreamGeometry Forme = StreamGeometry.Parse(
        "M18 50V14h16a12 12 0 0 1 4 23l9 13H36l-8-12v12zM36 26a4 4 0 1 0-8 0 4 4 0 1 0 8 0z"
    );

    /// <summary>Contour de la même couleur, qui arrondit les angles.</summary>
    public const double Contour = 1.6;

    // Place occupée dans le tracé, contour compris.
    public const double Gauche = 18 - Contour / 2;
    public const double Haut = 14 - Contour / 2;
    public const double Largeur = 29 + Contour;
    public const double Hauteur = 36 + Contour;

    // Un peu plus haut que les capitales, pour rester reconnaissable à côté du texte.
    const double HauteurSurCapitale = 1.16;

    /// <summary>Suite du nom, après le symbole.</summary>
    public static string SuiteDuNom
    {
        get
        {
            if (ThemeLauncher.Current.Caps)
            {
                return "AXOSHARE";
            }

            return "axoShare";
        }
    }

    /// <summary>Hauteur du symbole placé devant un texte de cette taille, dans la police des titres du thème.</summary>
    public static double HauteurPour(double tailleTexte)
    {
        FormattedText lettre = Ecrire("R", tailleTexte);
        Geometry? contour = lettre.BuildGeometry(new Point(0, 0));

        if (contour is null || contour.Bounds.Height <= 0)
        {
            return tailleTexte * .8;
        }

        return contour.Bounds.Height * HauteurSurCapitale;
    }

    /// <summary>Texte dans la police des titres du thème.</summary>
    public static FormattedText Ecrire(string texte, double taille)
    {
        var police = new Typeface(Ui.Display, FontStyle.Normal, ThemeLauncher.Current.TitleWeight);

        return new FormattedText(
            texte,
            System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            police,
            taille,
            Ui.Ink
        );
    }

    /// <summary>Place le tracé à cet endroit, à cette hauteur.</summary>
    public static Matrix Placer(double x, double y, double hauteur)
    {
        double echelle = hauteur / Hauteur;

        return Matrix.CreateTranslation(-Gauche, -Haut)
            * Matrix.CreateScale(echelle, echelle)
            * Matrix.CreateTranslation(x, y);
    }
}
