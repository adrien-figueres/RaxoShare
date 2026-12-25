namespace RaxoShare.Commun;

public record InfosDisque(string Name, long Free, long Total);

public record EtatServeur(
    string Version,
    DateTimeOffset Started,
    string Host,
    int Port,
    bool Tls12,
    bool CanEditPort,
    bool RestartNeeded,
    string Fingerprint,
    List<string> Addresses,
    int Games,
    int Emulators,
    long LibrarySize,
    string? LibraryProblem,
    int Users,
    int Online,
    List<InfosDisque> Disks,
    EtatSauvegarde Backup,
    int Reports,
    bool CanEditSettings,
    string? DomainError = null,
    string Login = "",
    string? UpdateAvailable = null,
    string? UpdateError = null,
    bool UpdateCanInstall = false,
    bool UpdateRunning = false
);

public record ReglagesIdentite(string Name, string Welcome);

public record ReglagesReseau(int Port, bool Tls12);
