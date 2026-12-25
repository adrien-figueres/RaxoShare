namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Résultat du dernier import, automatique ou non.</summary>
public sealed record DernierImport(DateTimeOffset Date, int Ajoutes, int Retires);
