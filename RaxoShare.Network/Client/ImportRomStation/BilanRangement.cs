namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Résultat d'un rangement : nombre de jeux rangés, et raison pour chacun des autres.</summary>
public sealed record BilanRangement(int Ranges, List<string> Problemes);
