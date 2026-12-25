namespace RaxoShare.Commun;

public record InfosTache(
    string GameId,
    string Title,
    string Kind,
    string State,
    string Step,
    long Done,
    long Total,
    string? Error
);

public record EtatAppareil(long FreeBytes, List<string> Installed, List<InfosTache> Jobs, string? Playing = null);

public record InfosAppareil(
    string Id,
    string Name,
    bool Online,
    DateTimeOffset? LastSeen,
    bool Current,
    int Pending,
    EtatAppareil? State
);
