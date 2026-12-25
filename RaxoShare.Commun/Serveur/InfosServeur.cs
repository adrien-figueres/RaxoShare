namespace RaxoShare.Commun;

/// <summary>
/// Version : celle du serveur et de son backoffice. LauncherVersion et AndroidVersion : celles des installateurs qu'il
/// propose ; vides si le serveur est trop ancien pour les donner.
/// </summary>
public record InfosServeur(
    string Name,
    string Version,
    bool NeedsSetup,
    bool HasInstaller,
    bool AllowGuests = false,
    bool HasAndroid = false,
    string Welcome = "",
    string LauncherVersion = "",
    string AndroidVersion = ""
);

public record DemandeInstallation(string Code, string User, string Password);

public record ReponseErreur(string Error);
