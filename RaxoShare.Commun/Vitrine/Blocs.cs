namespace RaxoShare.Commun;

/// <summary>Blocs dont se composent l'accueil et le Store du launcher.</summary>
public static class TypesBloc
{
    public const string Hero = "hero";
    public const string Games = "games";
    public const string Consoles = "consoles";
    public const string Platforms = "platforms";
    public const string Emulators = "emulators";
    public const string Shares = "shares";
    public const string Files = "files";
    public const string Photos = "photos";
    public const string Videos = "videos";
    public const string News = "news";
    public const string Events = "events";
    public const string Banner = "banner";
    public const string Text = "text";
    public const string Online = "online";
    public const string Resume = "resume";
    public const string Installed = "installed";

    public static readonly string[] All =
    [
        Hero,
        Games,
        Consoles,
        Platforms,
        Emulators,
        Shares,
        Files,
        Photos,
        Videos,
        News,
        Events,
        Banner,
        Text,
        Online,
        Resume,
        Installed,
    ];
}

/// <summary>
/// D'où viennent les éléments d'un bloc. Auto : chaque launcher choisit selon la personne (partie en cours, jeux
/// installés).
/// </summary>
public static class SourcesBloc
{
    public const string Auto = "auto";
    public const string Manual = "manual";
    public const string New = "new";
    public const string Trends = "trends";
    public const string Platform = "platform";
    public const string Genre = "genre";
    public const string Emulator = "emulator";
    public const string Random = "random";
    public const string All = "all";
    public const string Folder = "folder";
    public const string Latest = "latest";

    /// <summary>Sources possibles d'un bloc ; la première est celle par défaut.</summary>
    public static string[] For(string genre) =>
        genre switch
        {
            TypesBloc.Hero => [Auto, Manual, New, Trends],
            TypesBloc.Games => [New, Trends, Manual, Platform, Genre, Emulator, Random],
            TypesBloc.Emulators or TypesBloc.Shares => [All, Manual],
            TypesBloc.Files or TypesBloc.Photos => [Folder, Manual],
            TypesBloc.Videos => [Manual, Folder],
            TypesBloc.News => [Latest, Manual],
            _ => [""],
        };
}

public static class StylesBloc
{
    public const string Boxes = "boxes";
    public const string Wide = "wide";
    public const string Deck = "deck";
    public const string Grid = "grid";
    public const string Cards = "cards";
    public const string List = "list";
    public const string Row = "row";
    public const string Mosaic = "mosaic";
    public const string Big = "big";
    public const string Left = "left";
    public const string Center = "center";

    public static string[] For(string genre) =>
        genre switch
        {
            TypesBloc.Games => [Boxes, Wide, Deck, Grid],
            TypesBloc.Files => [Cards, List],
            TypesBloc.Photos => [Row, Mosaic],
            TypesBloc.Videos => [Row, Big],
            TypesBloc.News => [Cards, List],
            TypesBloc.Banner or TypesBloc.Text => [Left, Center],
            _ => [""],
        };
}

public static class TypesElementBloc
{
    public const string Game = "game";
    public const string Emulator = "emulator";
    public const string Share = "share";
    public const string File = "file";
    public const string Image = "image";
    public const string News = "news";
    public const string Event = "event";

    public static readonly string[] All = [Game, Emulator, Share, File, Image, News, Event];
}

/// <summary>
/// Élément choisi à la main. Id : jeu, émulateur, répertoire, article ou image envoyée ; Path : chemin dans le
/// répertoire. Title et Text remplacent ceux d'origine.
/// </summary>
public record ElementBloc(string Kind, string Id, string? Path = null, string? Title = null, string? Text = null);

/// <summary>Bloc d'une page. Param précise la source : console, genre, émulateur, ou « répertoire/chemin ».
/// Image : « up:fichier », « game:id » ou « share:id/chemin ». Link : « game:id », « share:id », « platform:nom », « article:id » ou « page:store ».
/// Color : #rrggbb, ou « none » pour une bannière sans fond. TitleSize, TextSize et TextColor : vides ou nuls pour l'apparence d'origine.
/// Parts : éléments libres, null tant que la disposition d'origine n'a pas été modifiée. Height : hauteur du bloc, 0 par défaut.
/// Audience : rôle minimum pour voir le bloc. From et Until bornent son affichage.</summary>
public record Bloc(
    string Id,
    string Kind,
    string Title = "",
    string Text = "",
    string Source = "",
    string Param = "",
    string Style = "",
    int Limit = 0,
    bool Half = false,
    List<ElementBloc>? Items = null,
    string Image = "",
    string Color = "",
    string Button = "",
    string Link = "",
    DateTimeOffset? From = null,
    DateTimeOffset? Until = null,
    string Audience = Roles.Guest,
    bool Hidden = false,
    List<ElementLibre>? Parts = null,
    int Height = 0,
    int TitleSize = 0,
    int TextSize = 0,
    string TextColor = ""
);
