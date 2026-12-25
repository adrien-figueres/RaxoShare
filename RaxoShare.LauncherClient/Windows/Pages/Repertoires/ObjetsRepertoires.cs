using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Objets en 3D des répertoires : boîtiers, cassettes, classeurs et documents. Mêmes dimensions que
/// commun/repertoires.css.
/// </summary>
static class ObjetsRepertoires
{
    static Boitier Of(
        double largeur,
        double hauteur,
        double profondeur,
        string plastique,
        string encre,
        double teinte
    ) => new(largeur, hauteur, profondeur, Color.Parse(plastique), Color.Parse(encre), teinte);

    const string Clair = "#f6f1ea";
    const string Sombre = "#2b2a30";
    const string Document = "doc";
    const string Photo = "photo";

    static Boitier BoitierDe(string apparence) =>
        apparence switch
        {
            ApparencesRepertoire.Vhs => Of(104, 188, 25, "#17161b", Clair, 262),
            ApparencesRepertoire.Cd => Of(142, 125, 10, "#c9d2d8", "#22242a", 350),
            ApparencesRepertoire.Tape => Of(142, 92, 17, "#2b2a31", Clair, 350),
            ApparencesRepertoire.Binder => Of(150, 114, 20, "#e79a3c", "#3b2106", 70),
            Document => Of(112, 150, 5, "#f3eee6", Sombre, 70),
            Photo => Of(150, 114, 3, Clair, Sombre, 28),
            ApparencesRepertoire.Box => Of(135, 190, 15, "#24222b", Clair, 150),
            _ => Of(135, 190, 14, "#1c1b22", Clair, 262),
        };

    public static double Hue(string genre) =>
        genre switch
        {
            TypesRepertoire.Images => 28,
            TypesRepertoire.Videos => 262,
            TypesRepertoire.Music => 350,
            TypesRepertoire.Games => 150,
            _ => 70,
        };

    public static string Title(ElementRepertoire element) =>
        element.Title
        ?? (element.Type == TypesElement.Folder ? element.Name : Path.GetFileNameWithoutExtension(element.Name));

    static string Look(InfosRepertoire repertoire, ElementRepertoire element) =>
        element.Type switch
        {
            TypesElement.Image => Photo,
            // Un dossier de jeux peut aussi contenir des vidéos, de la musique et des documents.
            not (TypesElement.Video or TypesElement.Audio or TypesElement.Document)
                when repertoire.Kind == TypesRepertoire.Games => ApparencesRepertoire.Box,
            TypesElement.Folder when element.HasThumb && repertoire.Kind == TypesRepertoire.Videos => repertoire.Look,
            TypesElement.Folder => ApparencesRepertoire.Binder,
            TypesElement.Video when repertoire.Kind == TypesRepertoire.Videos => repertoire.Look,
            TypesElement.Video => ApparencesRepertoire.Dvd,
            TypesElement.Audio when repertoire.Kind == TypesRepertoire.Music => repertoire.Look,
            TypesElement.Audio => ApparencesRepertoire.Cd,
            _ => Document,
        };

    public static Boite3D For(SessionLauncher session, InfosRepertoire partage, ElementRepertoire element, double unite)
    {
        Task<Bitmap?>? vignette;

        if (element.HasThumb)
        {
            vignette = session.ShareThumb(partage.Id, element.Path, element.Stamp, unite > 1.5 ? 640 : 320);
        }
        else
        {
            vignette = null;
        }

        return Make(
            Look(partage, element),
            Title(element),
            unite,
            vignette,
            Path.GetExtension(element.Name).TrimStart('.').ToLowerInvariant()
        );
    }

    public static Boite3D Make(
        string apparence,
        string titre,
        double unite,
        Task<Bitmap?>? devant = null,
        string extension = ""
    )
    {
        var boitier = BoitierDe(apparence);

        Action<DrawingContext, Rect>? face = apparence switch
        {
            ApparencesRepertoire.Vhs => (dessin, zone) => DessinerPochette(dessin, zone, titre, unite),
            ApparencesRepertoire.Tape => (dessin, zone) => DessinerCassetteVideo(dessin, zone, titre, unite),
            ApparencesRepertoire.Binder => (dessin, zone) => DessinerClasseur(dessin, zone, titre, unite),
            Document => (dessin, zone) => DessinerPapier(dessin, zone, extension, unite),
            _ => null,
        };

        return new Boite3D(
            boitier,
            unite,
            titre,
            apparence == ApparencesRepertoire.Tape ? null : devant,
            face,
            apparence switch
            {
                ApparencesRepertoire.Dvd or ApparencesRepertoire.Cd => DessinerDisque,
                ApparencesRepertoire.Vhs => Cassette,
                _ => null,
            }
        );
    }

    // ---------- dessins ----------
    static readonly Typeface Face = new(Ui.Display, FontStyle.Normal, FontWeight.SemiBold);
    static readonly Typeface Gras = new(Ui.Body, FontStyle.Normal, FontWeight.ExtraBold);

    static IBrush B(string hexa) => Ui.Hex(hexa);

    static readonly IBrush Crepuscule = Pente("#26222e", "#15131a");
    static readonly IBrush BureauCourant = Pente("#2b2a32", "#121116");
    static readonly IBrush PresentoirCourant = Pente("#3b3944", "#26242c");
    static readonly IBrush Kraft = Pente("#ffc25c", "#cf7826");
    static readonly IBrush Blanc = Pente("#fbf8f3", "#ece5da");

    static readonly IBrush ArcEnCiel = new ConicGradientBrush
    {
        Angle = 20,
        GradientStops =
        {
            new(Color.Parse("#dfe6f0"), 0),
            new(Color.Parse("#f6c9dc"), .12),
            new(Color.Parse("#fff3c4"), .2),
            new(Color.Parse("#c7f3dc"), .3),
            new(Color.Parse("#c4dcff"), .4),
            new(Color.Parse("#e6e9f2"), .5),
            new(Color.Parse("#f6c9dc"), .62),
            new(Color.Parse("#fff3c4"), .7),
            new(Color.Parse("#c7f3dc"), .8),
            new(Color.Parse("#c4dcff"), .9),
            new(Color.Parse("#dfe6f0"), 1),
        },
    }.ToImmutable();

    static readonly IBrush Noir = B("#15131a");
    static readonly IBrush Creme = B("#f5efe6");
    static readonly IBrush Orange = B("#ff7d55");
    static readonly IBrush Rose = B("#e2476a");
    static readonly IBrush Soleil = B("#ffc861");
    static readonly IBrush Violet = B("#6c4bb8");
    static readonly IBrush Encre = B("#3b2106");
    static readonly IBrush Lignes = B("#28402832");
    static readonly IBrush Miroir = B("#f4f5fa");
    static readonly IBrush Anneau = B("#cfd3dc");
    static readonly IBrush Fenetre = B("#312e38");
    static readonly IBrush Cassettes = B("#08070a");

    static IBrush Pente(string premiere, string seconde) =>
        new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative),
            EndPoint = new(.3, 1, RelativeUnit.Relative),
            GradientStops = { new(Color.Parse(premiere), 0), new(Color.Parse(seconde), 1) },
        }.ToImmutable();

    static FormattedText Texte(
        string texte,
        Typeface face,
        double taille,
        IBrush couleur,
        double largeur,
        int lignes
    ) =>
        new(texte, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, Math.Max(1, taille), couleur)
        {
            MaxTextWidth = Math.Max(1, largeur),
            MaxLineCount = lignes,
            Trimming = TextTrimming.CharacterEllipsis,
        };

    /// <summary>Étui de cassette vierge : des bandes de couleur en travers.</summary>
    static void DessinerPochette(DrawingContext dessin, Rect zone, string titre, double unite)
    {
        dessin.FillRectangle(Crepuscule, zone);

        using (dessin.PushClip(zone))
        {
            using (
                dessin.PushTransform(
                    Matrix.CreateRotation(-Math.PI / 7) * Matrix.CreateTranslation(-zone.Width * .2, zone.Height * .62)
                )
            )
            {
                foreach (
                    var (couleur, i) in new[] { Soleil, Orange, Rose, Violet }.Select((pinceau, i) => (c: pinceau, i))
                )
                {
                    dessin.FillRectangle(couleur, new Rect(0, i * 13 * unite, zone.Width * 2, 13 * unite));
                }
            }
        }

        dessin.DrawText(
            Texte(titre, Face, 14 * unite, Brushes.White, zone.Width * .8, 5),
            new Point(zone.Width * .1, zone.Height * .08)
        );

        dessin.DrawText(
            Texte("VHS", Gras, 15 * unite, Brushes.White, zone.Width, 1),
            new Point(zone.Width * .1, zone.Height * .87)
        );
    }

    static void DessinerCassetteVideo(DrawingContext dessin, Rect zone, string titre, double unite)
    {
        dessin.FillRectangle(PresentoirCourant, zone);
        var libelle = new Rect(8 * unite, 6 * unite, zone.Width - 16 * unite, zone.Height - 28 * unite);
        dessin.DrawRectangle(Creme, null, libelle, 4 * unite, 4 * unite);
        dessin.FillRectangle(Rose, new Rect(libelle.X, libelle.Y + 25 * unite, libelle.Width, 6 * unite));

        dessin.FillRectangle(
            Orange,
            new Rect(libelle.X, libelle.Y + 31 * unite, libelle.Width, libelle.Height - 35 * unite)
        );

        dessin.DrawText(
            Texte(titre, Face, 10 * unite, Encre, libelle.Width - 14 * unite, 2),
            new Point(libelle.X + 7 * unite, libelle.Y + 2 * unite)
        );

        var moyeu = new Rect(zone.Width * .2, libelle.Y + 33 * unite, zone.Width * .6, 22 * unite);
        dessin.DrawRectangle(Noir, null, moyeu, 11 * unite, 11 * unite);

        foreach (var x in new[] { moyeu.X + 12 * unite, moyeu.Right - 12 * unite })
        {
            dessin.DrawEllipse(Creme, null, new Point(x, moyeu.Center.Y), 8 * unite, 8 * unite);
            dessin.DrawEllipse(Noir, null, new Point(x, moyeu.Center.Y), 4 * unite, 4 * unite);
        }
    }

    static void DessinerClasseur(DrawingContext dessin, Rect zone, string titre, double unite)
    {
        dessin.FillRectangle(Kraft, zone);

        dessin.DrawRectangle(
            Creme,
            null,
            new Rect(13 * unite, 11 * unite, zone.Width * .34, 13 * unite),
            3 * unite,
            3 * unite
        );

        var texte = Texte(titre, Face, 13 * unite, Encre, zone.Width - 26 * unite, 4);
        dessin.DrawText(texte, new Point(13 * unite, zone.Height - 10 * unite - texte.Height));
    }

    static readonly Dictionary<string, IBrush> Teintes = new()
    {
        ["pdf"] = B("#c8372d"),
        ["doc"] = B("#2b62b8"),
        ["docx"] = B("#2b62b8"),
        ["odt"] = B("#2b62b8"),
        ["xls"] = B("#23794a"),
        ["xlsx"] = B("#23794a"),
        ["csv"] = B("#23794a"),
        ["zip"] = B("#8a6414"),
        ["7z"] = B("#8a6414"),
        ["rar"] = B("#8a6414"),
    };

    static readonly IBrush Prune = B("#6b5a86");

    static void DessinerPapier(DrawingContext dessin, Rect zone, string extension, double unite)
    {
        dessin.FillRectangle(Blanc, zone);

        for (var y = 20 * unite; y < zone.Height * .62; y += 9 * unite)
        {
            dessin.FillRectangle(
                Lignes,
                new Rect(14 * unite, y, (zone.Width - 28 * unite) * (y > zone.Height * .55 ? .6 : 1), 1.6 * unite)
            );
        }

        var texte = Texte(
            extension == "" ? "?" : (extension.Length > 5 ? extension[..5] : extension).ToUpperInvariant(),
            Gras,
            17 * unite,
            Brushes.White,
            zone.Width,
            1
        );

        dessin.DrawRectangle(
            Teintes.GetValueOrDefault(extension, Prune),
            null,
            new Rect(-6 * unite, zone.Height - 48 * unite, texte.Width + 22 * unite, 28 * unite),
            5 * unite,
            5 * unite
        );

        dessin.DrawText(texte, new Point(8 * unite, zone.Height - 34 * unite - texte.Height / 2));
    }

    /// <summary>Le disque sort du boîtier par le côté quand on le survole.</summary>
    static void DessinerDisque(DrawingContext dessin, Rect boite, double levee, double unite)
    {
        var centre = new Point(boite.Width / 2 + boite.Width * .46 * levee, boite.Height / 2);
        var rayon = 58 * unite;
        dessin.DrawEllipse(ArcEnCiel, null, centre, rayon, rayon);
        dessin.DrawEllipse(Miroir, null, centre, rayon * .34, rayon * .34);
        dessin.DrawEllipse(Anneau, null, centre, rayon * .19, rayon * .19);
        dessin.DrawEllipse(Noir, null, centre, rayon * .12, rayon * .12);
    }

    /// <summary>La cassette monte hors de son étui.</summary>
    static void Cassette(DrawingContext dessin, Rect boite, double levee, double unite)
    {
        var zone = new Rect(
            4 * unite,
            3 * unite - boite.Height * .32 * levee,
            boite.Width - 8 * unite,
            boite.Height - 6 * unite
        );

        dessin.DrawRectangle(BureauCourant, null, zone, 3 * unite, 3 * unite);
        var zoneCourante = new Rect(zone.X + zone.Width * .14, zone.Y + 12 * unite, zone.Width * .72, 40 * unite);
        dessin.DrawRectangle(Fenetre, null, zoneCourante, 3 * unite, 3 * unite);
        using var decoupe = dessin.PushClip(zoneCourante);

        foreach (
            var (x, entier) in new[]
            {
                (zoneCourante.X + zoneCourante.Width * .24, 16.0),
                (zoneCourante.X + zoneCourante.Width * .76, 11.0),
            }
        )
        {
            dessin.DrawEllipse(Cassettes, null, new Point(x, zoneCourante.Center.Y), entier * unite, entier * unite);
            dessin.DrawEllipse(Creme, null, new Point(x, zoneCourante.Center.Y), 7 * unite, 7 * unite);
        }
    }
}
