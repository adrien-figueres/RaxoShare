namespace RaxoShare.Network.Serveur;

/// <summary>Dernière réponse d'un PC à un envoi.</summary>
public sealed record ReponseAppareil(int Version, string State, string? Error, DateTimeOffset Date);
