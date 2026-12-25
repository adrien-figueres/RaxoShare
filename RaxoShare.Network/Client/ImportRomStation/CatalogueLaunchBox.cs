namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Émulateurs et consoles connus de LaunchBox.</summary>
public sealed record CatalogueLaunchBox(List<ConsoleConnue> Consoles, List<EmulateurConnu> Emulateurs)
{
    public static readonly CatalogueLaunchBox Vide = new([], []);
}
