using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>BIOS partagé, et son emplacement sur ce PC.</summary>
public sealed record BiosLocal(BiosPartage Bios, string LocalPath);
