namespace RaxoShare.Commun;

/// <summary>Hour : heure de la journée où le serveur installe une nouvelle version.</summary>
public record PlanMiseAJour(bool Enabled, int Hour);

/// <summary>
/// Available : version plus récente que celle du serveur, ou null. CanInstall : faux sous Docker, où l'image se
/// reconstruit à la main. Progress : pourcentage de l'étape en cours, ou null s'il est inconnu.
/// </summary>
public record EtatMiseAJour(
    PlanMiseAJour Plan,
    string Version,
    string? Available,
    string? Page,
    DateTimeOffset? Checked,
    DateTimeOffset? Next,
    bool CanInstall,
    bool Running,
    string Step,
    string? Error,
    int? Progress = null
);
