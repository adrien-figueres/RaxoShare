namespace RaxoShare.Commun;

public record InfosServeur(
    string Name,
    string Version,
    bool NeedsSetup,
    bool HasInstaller,
    bool AllowGuests = false,
    bool HasAndroid = false,
    string Welcome = ""
);

public record DemandeInstallation(string Code, string User, string Password);

public record ReponseErreur(string Error);
