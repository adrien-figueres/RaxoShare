using System.Text.Json;
using System.Text.Json.Serialization;

namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>
/// Un émulateur de Emulateurs.json. Les noms JSON sont ceux que lisent les scripts d'import et de rangement.
/// </summary>
public sealed class Emulateur
{
    [JsonPropertyName("Title")]
    public string Nom { get; set; } = "";

    /// <summary>Sous-dossier du dossier des émulateurs, ou chemin complet.</summary>
    [JsonPropertyName("Folder")]
    public string Dossier { get; set; } = "";

    [JsonPropertyName("Exe")]
    public string Programme { get; set; } = "";

    [JsonPropertyName("CommandLine")]
    public string Options { get; set; } = "";

    [JsonPropertyName("Platforms")]
    public List<string> Consoles { get; set; } = [];

    [JsonPropertyName("Extensions")]
    public List<string> Extensions { get; set; } = [];

    /// <summary>Méthode de détection des jeux par l'import : Simple, Disc, Mame...</summary>
    [JsonPropertyName("Scanner")]
    public string Detection { get; set; } = "";

    /// <summary>Native, Extract ou None : qui ouvre les jeux compressés.</summary>
    [JsonPropertyName("Archives")]
    public string Archives { get; set; } = "";

    [JsonPropertyName("Options")]
    public Dictionary<string, string>? ReglagesLaunchBox { get; set; }

    /// <summary>Dossier des jeux, s'il n'est pas « Roms » dans le dossier de l'émulateur.</summary>
    [JsonPropertyName("RomsDir")]
    public string? DossierJeux { get; set; }

    /// <summary>Réglages ajoutés à la main dans le fichier : ils sont gardés tels quels.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Autres { get; set; }
}
