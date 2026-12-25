namespace RaxoShare.Network.Client;

/// <summary>
/// Événement à annoncer. Target : membre, jeu, sujet ou annonce à ouvrir selon Kind ; null ouvre la rubrique.
/// </summary>
public sealed record Nouveaute(string Kind, string Title, string Text, string? Target = null, bool Failed = false);
