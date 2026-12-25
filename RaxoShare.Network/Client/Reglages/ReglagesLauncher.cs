using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RaxoShare.Network.Client;

/// <summary>
/// Réglages du launcher, chiffrés avec le compte Windows de l'utilisateur (DPAPI) car ils contiennent le jeton d'accès.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed record ReglagesLauncher(
    string Server,
    string? Fingerprint,
    string Token,
    string Folder,
    bool Sound = true,
    bool Fullscreen = false,
    string? Theme = null
)
{
    /// <summary>Répertoires choisis par type de contenu ; null : tous gardent celui d'origine.</summary>
    public Dictionary<string, string>? Folders { get; init; }

    /// <summary>Notifications refusées (voir TypesNouveaute) ; null : toutes sont affichées.</summary>
    public List<string>? Muted { get; init; }

    /// <summary>Sons de navigation du thème : survol, clics, changements de page.</summary>
    public bool InterfaceSounds { get; init; } = true;

    /// <summary>Envoyer les réglages des émulateurs de ce PC dès qu'ils changent (administrateurs).</summary>
    public bool ShareEmulators { get; init; }

    /// <summary>Installer les nouvelles versions quand la fenêtre est fermée et qu'aucun jeu ne tourne.</summary>
    public bool AutoUpdate { get; init; } = true;

    /// <summary>
    /// Recevoir sans question les logiciels, fichiers et réglages envoyés par les fondateurs du serveur.
    /// </summary>
    public bool AcceptDeployments { get; init; } = true;

    /// <summary>Dernière version installée d'office : en cas d'échec, elle n'est pas retentée en boucle.</summary>
    public string? AutoUpdateTried { get; init; }

    [JsonIgnore]
    public RepertoiresLocaux Paths => new(Folder, Folders);

    static readonly byte[] Usage = "RaxoShare.Settings.v1"u8.ToArray();

    public static ReglagesLauncher? Load(string fichier)
    {
        if (!File.Exists(fichier))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ReglagesLauncher>(
                ProtectedData.Unprotect(File.ReadAllBytes(fichier), Usage, DataProtectionScope.CurrentUser)
            );
        }
        // Fichier abîmé ou venant d'un autre compte Windows : il faut se reconnecter.
        catch (Exception erreur) when (erreur is CryptographicException or JsonException)
        {
            return null;
        }
    }

    public void Save(string fichier)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(fichier)!);

        File.WriteAllBytes(
            fichier + ".tmp",
            ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(this), Usage, DataProtectionScope.CurrentUser)
        );

        File.Move(fichier + ".tmp", fichier, true);
    }
}
