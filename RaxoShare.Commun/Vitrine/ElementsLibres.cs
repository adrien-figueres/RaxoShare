namespace RaxoShare.Commun;

/// <summary>Éléments posés librement dans « À la une » et « Bannière ».
/// Logo, Box et Thumbs suivent le jeu affiché et n'existent que dans « À la une ».</summary>
public static class TypesElementLibre
{
    public const string Text = "text";
    public const string Button = "button";
    public const string Image = "image";
    public const string Logo = "logo";
    public const string Box = "box";
    public const string Thumbs = "thumbs";

    public static readonly string[] All = [Text, Button, Image, Logo, Box, Thumbs];
}

/// <summary>Ce que fait un clic. Le jeu visé est celui de la diapositive, ou celui du lien « game:id ».
/// Un bouton sans objet reste caché : Jouer si le jeu n'est pas installé, Vidéo s'il n'y en a pas…</summary>
public static class ActionsElementLibre
{
    /// <summary>
    /// Lance le jeu s'il est installé (« Voir la fiche » devient alors « Jouer »), sinon ouvre sa fiche.
    /// </summary>
    public const string Smart = "smart";
    public const string Open = "open";
    public const string Play = "play";
    public const string Install = "install";
    public const string Video = "video";
    public const string Manual = "manual";
    public const string Link = "link";

    public static readonly string[] All = ["", Smart, Open, Play, Install, Video, Manual, Link];
}

/// <summary>Élément libre. Y est compté depuis le haut du bloc ; X depuis le bord gauche, le centre ou le bord droit, selon Anchor :
/// l'élément garde ainsi sa place quand la fenêtre change de largeur.
/// Size : taille du texte, hauteur du logo, échelle de la boîte en %, ou largeur de l'image. W : largeur du texte (0 : automatique).
/// Text accepte des mots entre accolades, remplacés à l'affichage : voir MotsElementLibre.
/// Texts : texte propre à certaines diapositives, par clé « genre:id ». Only : « games », « others » ou la clé d'une seule diapositive.
/// Color : vide, « soft », « sun », « accent » ou #rrggbb.</summary>
public record ElementLibre(
    string Id,
    string Kind,
    string Text = "",
    string Anchor = "left",
    double X = 0,
    double Y = 0,
    double W = 0,
    double Size = 0,
    string Font = "text",
    bool Bold = false,
    bool Italic = false,
    string Align = "left",
    string Color = "",
    string Style = "main",
    int Lines = 0,
    string Action = "",
    string Link = "",
    string Image = "",
    string Only = "",
    bool Hidden = false,
    Dictionary<string, string>? Texts = null
);

/// <summary>Mots remplacés à l'affichage dans le texte d'un élément.</summary>
public static class MotsElementLibre
{
    public const string Hello = "{bonjour}";
    public const string Member = "{membre}";
    public const string Kick = "{accroche}";
    public const string Title = "{titre}";
    public const string Facts = "{infos}";
    public const string Notes = "{description}";
    public const string Platform = "{console}";
    public const string Year = "{annee}";
    public const string Genre = "{genre}";
    public const string Developer = "{developpeur}";
    public const string Size = "{taille}";
}

/// <summary>Disposition d'origine : celle d'un bloc dont aucun élément n'a encore été déplacé.</summary>
public static class DispositionsOrigine
{
    public const int HeroHeight = 700;
    public const int BannerHeight = 340;

    /// <summary>
    /// Place réservée à la boîte (taille 100) et aux vignettes : elles s'y posent en bas, quel que soit le format du
    /// jeu.
    /// </summary>
    public const double BoxWidth = 370;
    public const double BoxHeight = 410;
    public const double ThumbsHeight = 96;

    public static int HeightOf(string genreDeBloc, int hauteur)
    {
        if (hauteur > 0)
        {
            return hauteur;
        }

        return genreDeBloc == TypesBloc.Hero ? HeroHeight : BannerHeight;
    }

    public static List<ElementLibre> Hero(bool avecBonjour)
    {
        var elements = new List<ElementLibre>
        {
            new("boite", TypesElementLibre.Box, Anchor: "right", X: 30, Y: 210, Size: 100),
            new("accroche", TypesElementLibre.Text, MotsElementLibre.Kick, Y: 168, Size: 18, Bold: true, Color: "sun"),
            new("logo", TypesElementLibre.Logo, Y: 206, W: 432, Size: 160),
            new("infos", TypesElementLibre.Text, MotsElementLibre.Facts, Y: 384, W: 580, Size: 16, Bold: true),
            new(
                "description",
                TypesElementLibre.Text,
                MotsElementLibre.Notes,
                Y: 416,
                W: 580,
                Size: 16,
                Color: "soft",
                Lines: 2
            ),
            new(
                "fiche",
                TypesElementLibre.Button,
                "Voir la fiche",
                Y: 492,
                Size: 16,
                Action: ActionsElementLibre.Smart
            ),
            new("vignettes", TypesElementLibre.Thumbs, Y: 568),
        };

        if (avecBonjour)
        {
            elements.Insert(
                1,
                new("bonjour", TypesElementLibre.Text, MotsElementLibre.Hello, Y: 96, Size: 27, Font: "title")
            );
        }

        return elements;
    }

    /// <summary>
    /// Reprend le titre, le texte et le bouton d'une bannière écrite avant les éléments libres, empilés depuis le bas.
    /// </summary>
    public static List<ElementLibre> Banner(Bloc bloc)
    {
        const double ecart = 12;
        const double ecartDuBouton = 18;

        double margeLaterale = bloc.Half ? 34 : 48;
        double margeBasse = bloc.Half ? 34 : 44;
        double haut = HeightOf(bloc.Kind, bloc.Height) - margeBasse;
        var elements = new List<ElementLibre>();

        if (bloc.Button != "")
        {
            haut -= 48;

            elements.Add(
                new(
                    "bouton",
                    TypesElementLibre.Button,
                    bloc.Button,
                    Y: haut,
                    Size: 16,
                    Action: ActionsElementLibre.Link,
                    Link: bloc.Link
                )
            );

            haut -= ecartDuBouton;
        }

        if (bloc.Text != "")
        {
            haut -= NombreDeLignes(bloc.Text, largeurDeLettre: 9) * 27;
            elements.Add(new("texte", TypesElementLibre.Text, bloc.Text, Y: haut, W: 640, Size: 18));
            haut -= ecart;
        }

        if (bloc.Title != "")
        {
            haut -= NombreDeLignes(bloc.Title, largeurDeLettre: 23) * 51;
            elements.Add(new("titre", TypesElementLibre.Text, bloc.Title, Y: haut, W: 640, Size: 44, Font: "title"));
        }

        elements.Reverse();
        bool estCentree = bloc.Style == StylesBloc.Center;
        string cote = estCentree ? "center" : "left";

        return
        [
            .. elements.Select(element =>
                element with
                {
                    X = estCentree ? 0 : margeLaterale,
                    Y = Math.Max(0, element.Y),
                    Anchor = cote,
                    Align = cote,
                }
            ),
        ];
    }

    /// <summary>Estimation : le texte n'est mesuré qu'à l'affichage.</summary>
    static int NombreDeLignes(string texte, double largeurDeLettre)
    {
        const double largeurDisponible = 600;

        return texte
            .Split('\n')
            .Sum(ligne => Math.Max(1, (int)Math.Ceiling(ligne.Length * largeurDeLettre / largeurDisponible)));
    }
}
