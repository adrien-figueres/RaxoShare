namespace RaxoShare.Commun;

/// <summary>Contenu d'un répertoire : il décide de son apparence.</summary>
public static class TypesRepertoire
{
    public const string Images = "images";
    public const string Videos = "videos";
    public const string Music = "music";
    public const string Games = "games";
    public const string Files = "files";

    public static readonly string[] All = [Images, Videos, Music, Games, Files];
}

/// <summary>Objets en 3D qui représentent les fichiers. Le premier de chaque liste est proposé par défaut.</summary>
public static class ApparencesRepertoire
{
    public const string Film = "film";
    public const string Vhs = "vhs";
    public const string Dvd = "dvd";
    public const string Cd = "cd";
    public const string Tape = "tape";
    public const string Box = "box";
    public const string Binder = "binder";

    public static string[] For(string genre) =>
        genre switch
        {
            TypesRepertoire.Images => [Film],
            TypesRepertoire.Videos => [Dvd, Vhs],
            TypesRepertoire.Music => [Cd, Tape],
            TypesRepertoire.Games => [Box],
            _ => [Binder],
        };
}

public static class TypesElement
{
    public const string Folder = "folder";
    public const string Image = "image";
    public const string Video = "video";
    public const string Audio = "audio";
    public const string Document = "document";
    public const string Archive = "archive";
    public const string Other = "other";

    public static string Of(string nom) =>
        System.IO.Path.GetExtension(nom).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif" or ".bmp" => Image,
            ".mp4" or ".m4v" or ".webm" or ".mkv" or ".avi" or ".mov" or ".wmv" or ".mpg" or ".mpeg" or ".ts" => Video,
            ".mp3" or ".flac" or ".wav" or ".ogg" or ".opus" or ".m4a" or ".aac" or ".wma" => Audio,
            ".pdf"
            or ".txt"
            or ".md"
            or ".doc"
            or ".docx"
            or ".odt"
            or ".xls"
            or ".xlsx"
            or ".ods"
            or ".csv"
            or ".ppt"
            or ".pptx"
            or ".odp"
            or ".epub" => Document,
            ".zip" or ".7z" or ".rar" or ".tar" or ".gz" or ".iso" => Archive,
            _ => Other,
        };
}

/// <summary>Player : émulateur qui fait tourner les jeux du répertoire (voir IdentifiantsEmulateurs), ou vide.
/// Files et Size valent -1 tant que le serveur compte encore. Preview : chemins de quelques images du répertoire.
/// Library : dossier fixe de RaxoShare. Rights : droits dans le dossier ouvert, ou null avec un serveur plus ancien.</summary>
public record InfosRepertoire(
    string Id,
    string Name,
    string Description,
    string Kind,
    string Look,
    bool CanWrite,
    int Files,
    long Size,
    List<string> Preview,
    string Player = "",
    bool Library = false,
    DroitsDossier? Rights = null
);

/// <summary>Path est relatif au répertoire, avec des « / ». Stamp change quand l'image de l'élément change.</summary>
public record ElementRepertoire(
    string Name,
    string Path,
    string Type,
    long Size,
    DateTimeOffset Date,
    bool HasThumb,
    string Stamp,
    string? Title = null,
    string? Year = null,
    string? Notes = null
);

public record ContenuRepertoire(InfosRepertoire Share, string Path, List<ElementRepertoire> Items, bool Truncated);

/// <summary>
/// Path est null pour un dossier neuf, créé par le serveur. Write est vide si personne ne peut y écrire.
/// </summary>
public record ModificationRepertoire(
    string Name,
    string? Description,
    string Kind,
    string Look,
    string Read,
    string Write,
    string? Path = null,
    string Player = ""
);

/// <summary>Library : dossier fixe de RaxoShare. Detailed : ses droits viennent de règles, et non de Read et Write.
/// Folders : nombre de sous-dossiers qui ont leurs propres règles. DiskProblem : ce que le système du serveur empêche.</summary>
public record AdministrationRepertoire(
    string Id,
    string Name,
    string Description,
    string Kind,
    string Look,
    string Read,
    string Write,
    string Path,
    bool Linked,
    string? Problem,
    int Files,
    long Size,
    string Player = "",
    bool Library = false,
    bool Detailed = false,
    int Folders = 0,
    LimitesDossier? Limits = null,
    string? DiskProblem = null
);

public record DemandeNom(string Name);

public record ReponseElement(string Path);
