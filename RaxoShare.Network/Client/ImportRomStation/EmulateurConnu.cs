namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Un émulateur connu de LaunchBox. Programme peut contenir « * », comme « flycast*.exe ».</summary>
public sealed record EmulateurConnu(
    string Nom,
    string Programme,
    bool NomSeul,
    bool SansGuillemets,
    bool SansEspace,
    List<ReglagesConsole> Consoles
);
