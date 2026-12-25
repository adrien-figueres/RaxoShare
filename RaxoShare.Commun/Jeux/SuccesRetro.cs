namespace RaxoShare.Commun;

// ---------- RetroAchievements ----------
public record SuccesRetro(
    int Id,
    string Title,
    string Description,
    int Points,
    string Badge,
    DateTimeOffset? Earned,
    bool Hardcore
);

/// <summary>
/// User est null si le membre n'a pas indiqué son pseudo : la liste s'affiche alors sans sa progression.
/// </summary>
public record JeuRetro(int Id, string Title, string? User, List<SuccesRetro> Achievements);

public record ProgressionRetro(bool Available, string? User, int Points, int HardcorePoints);

public record LienRetro(string User);

public record AdministrationRetro(bool Ready, string? User, int Members);

public record ClesRetro(string User, string? Key);
