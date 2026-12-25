namespace RaxoShare.Commun;

/// <summary>Partie terminée, envoyée par le launcher. L'identifiant évite de la compter deux fois.</summary>
public record Partie(string Id, string GameId, DateTimeOffset Start, long Seconds);

public record JeuJoue(string GameId, string Title, string Platform, long Seconds, int Count, DateTimeOffset Last);

public record EntreeHistorique(string GameId, string Title, DateTimeOffset Start, long Seconds);
