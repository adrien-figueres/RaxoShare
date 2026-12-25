namespace RaxoShare.Commun;

/// <summary>
/// Tendances : classement du temps de jeu sur Days jours (0 : depuis toujours), avec des jeux imposés en tête et
/// d'autres écartés.
/// </summary>
public record ReglagesTendances(int Days, List<string> Pinned, List<string> Excluded);

/// <summary>Players et Seconds : membres et temps de jeu sur la période.</summary>
public record InfosTendance(string GameId, int Players, long Seconds);
