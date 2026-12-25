namespace RaxoShare.Commun;

/// <summary>Ce qu'un fondateur peut envoyer sur les PC depuis le backoffice.</summary>
public static class TypesEnvoi
{
    /// <summary>Logiciel portable, déjà configuré : un dossier complet, que l'utilisateur lance lui-même.</summary>
    public const string Software = "software";

    /// <summary>Fichiers quelconques, rangés dans un des répertoires du launcher.</summary>
    public const string Files = "files";

    /// <summary>Réglages du launcher et des émulateurs.</summary>
    public const string Settings = "settings";

    public static readonly string[] All = [Software, Files, Settings];
}

/// <summary>État d'un envoi sur un PC.</summary>
public static class EtatsEnvoi
{
    /// <summary>Le PC n'a encore rien répondu : il est éteint, ou son launcher est trop ancien.</summary>
    public const string Pending = "pending";

    /// <summary>L'utilisateur a demandé à accepter chaque envoi lui-même.</summary>
    public const string Waiting = "waiting";
    public const string Running = "running";
    public const string Done = "done";
    public const string Failed = "failed";
    public const string Refused = "refused";

    /// <summary>Retiré ensuite par l'utilisateur.</summary>
    public const string Removed = "removed";

    /// <summary>États qu'un launcher peut annoncer.</summary>
    public static readonly string[] Reported = [Waiting, Running, Done, Failed, Refused, Removed];

    /// <summary>Plus rien à faire tant qu'une nouvelle version n'est pas envoyée.</summary>
    public static bool IsFinal(string? etat)
    {
        return etat is Done or Refused or Removed;
    }
}

/// <summary>Répertoires du launcher où des fichiers peuvent être rangés.</summary>
public static class DestinationsEnvoi
{
    public const string Documents = "documents";
    public const string Images = "images";
    public const string Videos = "videos";
    public const string Music = "music";

    public static readonly string[] All = [Documents, Images, Videos, Music];
}
