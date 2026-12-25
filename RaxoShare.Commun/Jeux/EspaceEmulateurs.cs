namespace RaxoShare.Commun;

/// <summary>Où un émulateur se télécharge.</summary>
public static class TypesSource
{
    public const string GitHub = "github";
    public const string GitLab = "gitlab";

    /// <summary>Codeberg, et tout site qui utilise Forgejo ou Gitea.</summary>
    public const string Forgejo = "forgejo";

    /// <summary>Site officiel de Dolphin, qui a son propre format.</summary>
    public const string Dolphin = "dolphin";

    /// <summary>Lien vers un paquet .zip ou .7z.</summary>
    public const string Direct = "direct";

    /// <summary>Types qu'un fondateur peut ajouter.</summary>
    public static readonly string[] Ajoutables = [GitHub, GitLab, Forgejo, Direct];
}

/// <summary>
/// Émulateur proposé au téléchargement. Address : page du projet, ou lien du paquet. Filter et Program : nom du paquet
/// et du programme, où « * » remplace une partie ; vides, le serveur choisit. Arguments est null si l'émulateur ne sait
/// pas ouvrir un jeu donné par son fichier : il n'est alors associé à aucune console. Template : adresse du paquet
/// quand la page du projet ne donne que le numéro de version. Custom : source ajoutée par un fondateur.
/// </summary>
public record SourceEmulateur(
    string Id,
    string Name,
    string Description,
    List<string> Platforms,
    string Kind,
    string Address,
    string Filter = "",
    string Program = "",
    string? Arguments = null,
    string Template = "",
    bool Custom = false
);

public record DemandeSourceEmulateur(
    string? Name,
    string? Kind,
    string? Address,
    List<string>? Platforms,
    string? Filter,
    string? Program,
    string? Arguments
);

/// <summary>
/// Émulateur téléchargé dans le dossier des émulateurs. Folder : son sous-dossier. Program : son programme, dans ce
/// sous-dossier. Verified : le paquet correspond à l'empreinte publiée par la source.
/// </summary>
public record EmulateurTelecharge(
    string Id,
    string Name,
    string Version,
    long Size,
    string Sha256,
    bool Verified,
    string Folder,
    string Program,
    DateTimeOffset Date
);

/// <summary>
/// Latest est null si la dernière version n'a pas été cherchée. Existing : programme du même émulateur, ajouté à la
/// bibliothèque sans passer par cette page, ou null.
/// </summary>
public record EtatEmulateur(
    SourceEmulateur Source,
    EmulateurTelecharge? Installed,
    string? Latest,
    bool Running,
    string Step,
    int Percent,
    string? Error,
    string? Existing = null
);

/// <summary>Problem dit pourquoi rien ne peut être téléchargé dans Folder, ou null.</summary>
public record EspaceEmulateurs(string Folder, string? Problem, List<EtatEmulateur> Emulators);
