namespace RaxoShare.Commun;

public record Presence(
    string? UserId,
    string Name,
    bool Guest,
    string Color,
    string? Avatar,
    string? Playing,
    bool Launcher
);

/// <summary>Badge est null pour un simple membre.</summary>
public record InfosMembre(
    string Id,
    string Name,
    string Color,
    string? Avatar,
    bool Online,
    long Seconds,
    string Role,
    InsigneRole? Badge = null
);

public record StatistiquesJeu(string GameId, int Players, long Seconds);

public record Communaute(List<Presence> Online, List<InfosMembre> Members, List<StatistiquesJeu> Games);
