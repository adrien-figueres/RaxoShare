namespace RaxoShare.Commun;

/// <summary>
/// Ce qu'une personne peut faire dans un dossier partagé. Create : ajouter. Edit : renommer, et remplacer un fichier.
/// Ces droits sont ceux de RaxoShare : ils ne changent jamais ceux du système du serveur.
/// </summary>
public sealed record DroitsDossier(
    bool ReadFiles,
    bool CreateFiles,
    bool EditFiles,
    bool DeleteFiles,
    bool ReadFolders,
    bool CreateFolders,
    bool EditFolders,
    bool DeleteFolders
)
{
    public static readonly DroitsDossier Aucun = new(false, false, false, false, false, false, false, false);
    public static readonly DroitsDossier Lecture = new(true, false, false, false, true, false, false, false);
    public static readonly DroitsDossier Ecriture = new(true, true, false, false, true, true, false, false);
    public static readonly DroitsDossier Modification = new(true, true, true, false, true, true, true, false);
    public static readonly DroitsDossier Complets = new(true, true, true, true, true, true, true, true);

    /// <summary>Vrai si un de ces droits change le contenu du disque.</summary>
    public bool PeutChanger()
    {
        return CreateFiles
            || EditFiles
            || DeleteFiles
            || CreateFolders
            || EditFolders
            || DeleteFolders;
    }

    public DroitsDossier SansChangement()
    {
        return new DroitsDossier(ReadFiles, false, false, false, ReadFolders, false, false, false);
    }
}

/// <summary>À qui s'applique une règle : un rôle, d'origine ou créé dans le backoffice, ou un compte.</summary>
public static class TypesBeneficiaire
{
    public const string Role = "role";
    public const string Account = "account";
}

/// <summary>La règle d'un compte passe avant celle de son rôle.</summary>
public record RegleDroits(string Kind, string Id, DroitsDossier Rights);

/// <summary>Limites d'envoi, en octets. Zéro : aucune limite. Daily : par personne et par jour. Speed : par seconde.
/// Blocked : extensions refusées, avec leur point.</summary>
public record LimitesDossier(long MaxFile, long Quota, long Daily, long Speed, List<string> Blocked);

/// <summary>Droits d'un dossier. Own : il a ses propres règles ; sinon From est le dossier dont il les tient.
/// Detailed : faux si le partage suit seulement ses réglages « Qui peut ouvrir » et « Qui peut ajouter ».
/// Folders : sous-dossiers du partage qui ont leurs propres règles. Problem : ce que le système du serveur empêche.</summary>
public record DroitsRepertoire(
    string Path,
    bool Own,
    bool Detailed,
    string From,
    List<RegleDroits> Rules,
    List<string> Folders,
    string? Problem
);

/// <summary>Rules est null pour rendre à un dossier les droits de celui qui le contient.</summary>
public record ModificationDroits(List<RegleDroits>? Rules);
