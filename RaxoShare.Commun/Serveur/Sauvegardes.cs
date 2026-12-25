namespace RaxoShare.Commun;

/// <summary>EveryDays : 1, 7 ou 30. Content : emplacements à recopier en plus des données du serveur.</summary>
public record PlanSauvegarde(bool Enabled, int Hour, int EveryDays, int Keep, List<string> Content);

/// <summary>NeedsPassword : chiffrée avec un autre mot de passe que l'actuel.</summary>
public record FichierSauvegarde(
    string Name,
    string Kind,
    DateTimeOffset Date,
    long Size,
    bool Encrypted = false,
    bool NeedsPassword = false
);

public record EtatSauvegarde(bool Running, string Step, DateTimeOffset? Last, string? Error, DateTimeOffset? Next);

public record InfosSauvegardes(
    PlanSauvegarde Plan,
    EtatSauvegarde Status,
    string Folder,
    List<FichierSauvegarde> Files
);

public record DemandeRestauration(string? Password);

public record DemandeMotDePasseSauvegarde(string? Password);
