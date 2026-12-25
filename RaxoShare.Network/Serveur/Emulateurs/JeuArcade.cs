namespace RaxoShare.Network.Serveur;

/// <summary>Jeu d'arcade connu de MAME. Needs : autres ensembles nécessaires (parent, BIOS, puces).</summary>
public sealed record JeuArcade(string Title, string? Year, string? Maker, List<string> Needs, bool Playable);
