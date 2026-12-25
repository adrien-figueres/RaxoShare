namespace RaxoShare.Commun;

/// <summary>
/// Données d'un compte, pour le backoffice. GamesHidden : ce membre cache son activité, et seul un fondateur la voit.
/// </summary>
public record FicheCompte(
    string Id,
    string Login,
    string Name,
    string Bio,
    string Color,
    bool Visible,
    bool ShowActivity,
    bool Mine,
    List<AppareilConnu> Devices,
    List<JeuJoue> Games,
    bool GamesHidden
);

public record ModificationCompte(
    string Login,
    string Name,
    string Bio,
    string Color,
    bool Visible,
    bool ShowActivity
);

/// <summary>Owner est null pour la machine d'un invité.</summary>
public record AppareilConnu(
    string Id,
    string Name,
    string? OwnerId,
    string? Owner,
    bool Online,
    DateTimeOffset? LastSeen,
    bool CanRemove
);

/// <summary>0 seconde retire le jeu du compte, avec ses parties.</summary>
public record DemandeTempsDeJeu(long Seconds);

public record ContenuBase(
    int Accounts,
    int Roles,
    int Sessions,
    int Captures,
    int Plays,
    int Forums,
    int Topics,
    int Posts,
    int Messages,
    int Reports,
    int Log,
    List<AppareilConnu> Devices
);
