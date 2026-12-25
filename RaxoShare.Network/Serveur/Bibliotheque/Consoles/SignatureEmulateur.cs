namespace RaxoShare.Network.Serveur;

/// <summary>Ce qui permet de reconnaître un émulateur : le nom de son programme, qui peut contenir « * ».</summary>
public sealed record SignatureEmulateur(string Nom, string Programme, List<string> Consoles, string? Arguments);
