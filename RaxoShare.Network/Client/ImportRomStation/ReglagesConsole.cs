namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Réglages conseillés d'un émulateur pour une console.</summary>
public sealed record ReglagesConsole(string Nom, string Options, List<string> Extensions);
