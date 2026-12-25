namespace RaxoShare.Commun;

/// <summary>Émulateurs que le serveur installe lui-même, depuis leur dépôt officiel.</summary>
public static class IdentifiantsEmulateurs
{
    public const string DosBox = "dosbox";
    public const string Mame = "mame";

    public static readonly string[] All = [DosBox, Mame];
}

/// <summary>
/// Version installée sur le serveur. Sha256 : empreinte publiée par le dépôt officiel. Exe : chemin du programme une
/// fois le paquet ouvert.
/// </summary>
public record EmulateurInstalle(string Id, string Name, string Version, long Size, string Sha256, string Exe);

/// <summary>
/// Installed est null si l'émulateur n'est pas installé ; Latest est null si la dernière version n'a pas encore été
/// cherchée.
/// </summary>
public record AdministrationEmulateur(
    string Id,
    string Name,
    string Description,
    string Website,
    string Source,
    EmulateurInstalle? Installed,
    string? Latest,
    bool Running,
    string Step,
    int Percent,
    string? Error
);

/// <summary>
/// Ce qu'il faut copier pour jouer à un élément d'un répertoire. Rom : nom de l'ensemble MAME, ou chemin du jeu DOS.
/// </summary>
public record FichierPartie(string Path, long Size, long Mtime);

public record PlanPartie(
    EmulateurInstalle Tool,
    string Title,
    string Rom,
    List<FichierPartie> Files,
    List<string> Missing
);
