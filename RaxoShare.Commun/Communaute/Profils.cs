namespace RaxoShare.Commun;

/// <summary>Éléments d'un profil qu'un modérateur peut retirer.</summary>
public static class PartiesProfil
{
    public const string Name = "name";
    public const string Avatar = "avatar";
    public const string Banner = "banner";
    public const string Bio = "bio";
    public const string Showcases = "showcases";
}

/// <summary>
/// Utilisateur de la session en cours. Id est null pour un invité. Unread : messages privés non lus. Reports :
/// signalements à traiter, pour les modérateurs.
/// </summary>
public record ProfilConnecte(
    string? Id,
    string Name,
    bool Guest,
    string Role,
    bool CanInstall,
    string Color,
    string? Avatar,
    int Unread = 0,
    int Reports = 0,
    bool Forums = false,
    bool Messages = false,
    string? Theme = null,
    InsigneRole? Badge = null
);

public record InfosCapture(string Media, string? GameId, string? GameTitle, string Caption, DateTimeOffset Date);

public record InfosSucces(string Id, string Name, string Description, DateTimeOffset? Unlocked);

public static class TypesVitrineProfil
{
    public const string Games = "games";
    public const string Captures = "captures";
    public const string Achievements = "achievements";
    public const string Text = "text";

    public static readonly string[] All = [Games, Captures, Achievements, Text];
}

/// <summary>
/// Vitrine d'un profil : Items contient des identifiants selon Kind ; Text sert aux vitrines de texte.
/// </summary>
public record VitrineProfil(string Kind, string Title, List<string> Items, string? Text = null);

/// <summary>
/// CanModerate : la personne connectée peut modérer ce profil. SuspendedUntil n'est rempli que dans ce cas.
/// </summary>
public record Profil(
    string Id,
    string Name,
    string Bio,
    string Color,
    string? Avatar,
    string? Banner,
    string Role,
    DateTimeOffset Created,
    bool Online,
    string? Playing,
    bool Mine,
    bool Visible,
    bool ShowActivity,
    bool ActivityHidden,
    long Seconds,
    List<JeuJoue> Games,
    List<EntreeHistorique> History,
    List<InfosCapture> Captures,
    List<InfosSucces> Achievements,
    List<VitrineProfil> Showcases,
    bool CanModerate,
    DateTimeOffset? SuspendedUntil,
    InsigneRole? Badge = null
);

public record ModificationProfil(
    string Name,
    string Bio,
    string Color,
    bool Visible,
    bool ShowActivity,
    List<VitrineProfil> Showcases
);

public record ReponseMedia(string Media);

public static class Palette
{
    /// <summary>Couleurs proposées pour les profils, lisibles avec du texte blanc.</summary>
    public static readonly string[] Colors =
    [
        "#c9300f",
        "#a3216b",
        "#6b3fa0",
        "#2f55b5",
        "#0f6d7c",
        "#1d6b45",
        "#8a5a00",
        "#4a5560",
    ];
}
