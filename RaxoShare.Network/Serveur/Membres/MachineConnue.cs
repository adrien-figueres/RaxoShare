namespace RaxoShare.Network.Serveur;

/// <summary>PC où un membre est connecté avec le launcher.</summary>
public sealed record MachineConnue(
    string Id,
    string Name,
    string UserId,
    string UserName,
    bool Online,
    DateTimeOffset? LastSeen
);
