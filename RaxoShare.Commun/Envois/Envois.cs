namespace RaxoShare.Commun;

/// <summary>Fichier d'un envoi. Path : relatif, séparateur « / ». Sha256 : en minuscules, contrôlé à l'arrivée.</summary>
public record FichierEnvoi(string Path, long Size, string Sha256);

/// <summary>
/// Réglages à appliquer ; null laisse celui de l'utilisateur. Emulators : émulateurs dont les réglages partagés
/// remplacent ceux du PC.
/// </summary>
public record ReglagesEnvoi(
    string? Theme = null,
    bool? Sound = null,
    bool? Fullscreen = null,
    bool? AutoUpdate = null,
    List<string>? Emulators = null
)
{
    public bool IsEmpty()
    {
        return Theme is null
            && Sound is null
            && Fullscreen is null
            && AutoUpdate is null
            && Emulators is not { Count: > 0 };
    }
}

/// <summary>
/// Envoi créé ou modifié dans le backoffice. Program : programme à proposer, pour un logiciel. Replace : remplacer aussi
/// les fichiers modifiés par l'utilisateur. Users : comptes visés ; null vise tout le monde, comptes futurs compris.
/// </summary>
public record ModificationEnvoi(
    string Title,
    string? Description,
    string Kind,
    string? Destination,
    string? Program,
    bool Replace,
    ReglagesEnvoi? Settings,
    List<string>? Users
);

/// <summary>Envoi destiné à ce PC. State : dernier état connu du serveur, pour cette version.</summary>
public record EnvoiRecu(
    string Id,
    int Version,
    string Title,
    string Description,
    string Kind,
    string Destination,
    string? Program,
    bool Replace,
    ReglagesEnvoi? Settings,
    List<FichierEnvoi> Files,
    string State
);

public record CompteRenduEnvoi(int Version, string State, string? Error = null);

/// <summary>Un PC visé par un envoi, et où il en est.</summary>
public record SuiviEnvoi(
    string DeviceId,
    string Device,
    string User,
    bool Online,
    DateTimeOffset? LastSeen,
    string State,
    string? Error,
    DateTimeOffset? Date
);

/// <summary>
/// Envoi vu du backoffice. Published : distribué ; sinon c'est un brouillon, que les PC ne voient pas. Version : nombre
/// de fois où il a été envoyé. Files n'est rempli que pour un envoi ouvert seul.
/// </summary>
public record EnvoiAdministre(
    string Id,
    string Title,
    string Description,
    string Kind,
    string Destination,
    string? Program,
    bool Replace,
    ReglagesEnvoi? Settings,
    List<string>? Users,
    bool Published,
    int Version,
    DateTimeOffset? Sent,
    int FileCount,
    long Size,
    List<string> Programs,
    List<FichierEnvoi> Files,
    List<SuiviEnvoi> Devices
);

public record DestinataireEnvoi(string Id, string Name, int Devices);

/// <summary>Emulators : émulateurs dont des réglages sont partagés, donc que l'on peut imposer.</summary>
public record AdministrationEnvois(
    List<EnvoiAdministre> Deployments,
    List<DestinataireEnvoi> Users,
    List<InfosEmulateur> Emulators,
    string[] Themes
);
