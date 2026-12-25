namespace RaxoShare.Commun;

/// <summary>Dossiers utilisés par le serveur, réglables dans le backoffice.</summary>
public static class Emplacements
{
    public const string LaunchBox = "launchbox";
    public const string Emulators = "emulators";
    public const string Games = "games";
    public const string Images = "images";
    public const string Videos = "videos";
    public const string Manuals = "manuals";
    public const string Captures = "captures";
    public const string Photos = "photos";
    public const string Backups = "backups";
    public const string Storage = "storage";

    public static readonly string[] All =
    [
        LaunchBox,
        Emulators,
        Games,
        Images,
        Videos,
        Manuals,
        Captures,
        Photos,
        Backups,
        Storage,
    ];

    /// <summary>Le serveur écrit dans ces dossiers ; il ne fait que lire les autres.</summary>
    public static readonly string[] Written = [Captures, Photos, Backups, Storage];

    /// <summary>Contenus que la sauvegarde automatique peut recopier.</summary>
    public static readonly string[] Content = [LaunchBox, Images, Videos, Manuals, Emulators, Games, Storage];
}

/// <summary>
/// Problem est null quand le dossier est utilisable. Default est vide pour un emplacement facultatif.
/// </summary>
public record InfosEmplacement(string Id, string Path, string Default, bool Custom, bool Written, string? Problem);

public record DemandeEmplacement(string? Path);

public record InfosDossier(string Name, string Path);

/// <summary>Contenu d'un dossier du PC serveur. Parent est null à la racine.</summary>
public record ListeDossiers(string Path, string? Parent, List<InfosDossier> Folders);
