namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Une console d'un émulateur, où ranger un jeu.</summary>
public sealed record Destination(string Emulateur, string Console)
{
    public override string ToString()
    {
        return $"{Console}  ({Emulateur})";
    }
}
