namespace RaxoShare.Commun;

public record DemandeNouveauCompte(string User, string Name, string Password, string Role);

public record DemandeNouveauMotDePasse(string Password);

/// <summary>Hours est null pour une suspension sans date de fin.</summary>
public record DemandeSuspension(int? Hours);

/// <summary>Role : rôle d'origine, ou identifiant d'un rôle créé dans le backoffice.</summary>
public record DemandeRole(string Role);

/// <summary>CanManage : la personne connectée peut agir sur ce compte.</summary>
public record CompteAdministre(
    string Id,
    string Login,
    string Name,
    string Color,
    string? Avatar,
    string Role,
    DateTimeOffset Created,
    bool Online,
    int Devices,
    int Captures,
    DateTimeOffset? SuspendedUntil,
    bool CanManage,
    InsigneRole? Badge = null,
    string? RoleId = null
);

/// <summary>
/// Assignable : rôles d'origine que la personne connectée peut donner. CanEditSettings : réservé aux fondateurs.
/// </summary>
public record InfosAdministration(
    string Invite,
    bool AllowGuests,
    bool GuestsCanInstall,
    bool CanEditSettings,
    List<string> Assignable,
    List<CompteAdministre> Users,
    List<InfosRole>? Roles = null
);

public record ReglagesAdministration(bool AllowGuests, bool GuestsCanInstall);

public record EntreeJournal(DateTimeOffset Date, string Actor, string Text);
