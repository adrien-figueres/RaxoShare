namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Ce qu'un programme a écrit, et son code de fin (0 : réussi).</summary>
public sealed record ResultatProgramme(int Code, List<string> Lignes, string Erreurs);
