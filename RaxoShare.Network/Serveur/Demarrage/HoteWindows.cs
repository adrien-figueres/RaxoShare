using System.Runtime.Versioning;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Win32;

namespace RaxoShare.Network.Serveur;

/// <summary>Réglages choisis dans l'installateur Windows (.msi), lus quand le serveur tourne comme service.</summary>
[SupportedOSPlatform("windows")]
public static class HoteWindows
{
    public const string Key = @"SOFTWARE\RaxoShare\Serveur";

    public static IEnumerable<string> InstalledSettings()
    {
        if (!WindowsServiceHelpers.IsWindowsService())
        {
            return [];
        }

        using var cle = Registry.LocalMachine.OpenSubKey(Key);

        string? Lire(string nom) => cle?.GetValue(nom)?.ToString() is { Length: > 0 } valeur ? valeur : null;

        var accueil = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "RaxoShare"
        );

        return Settings(accueil, Lire("Library"), Lire("Port"), Lire("Tls12") == "1", Lire("Hosts"));
    }

    public static IEnumerable<string> Settings(
        string accueil,
        string? bibliotheque,
        string? port,
        bool tls12,
        string? hotes
    ) =>
        [
            "--RAXO_DATA=" + Path.Combine(accueil, "data"),
            "--RAXO_PAGE=" + Path.Combine(accueil, "Connexion.html"),
            "--RAXO_RELEASES=" + Path.Combine(AppContext.BaseDirectory, "releases"),
            "--RAXO_LIBRARY=" + LibraryRoot(bibliotheque ?? accueil),
            "--RAXO_PORT="
                + (int.TryParse(port, out var numeroPort) && numeroPort is > 0 and < 65536 ? numeroPort : 8443),
            "--RAXO_TLS12=" + tls12,
            "--RAXO_HOSTS=" + (hotes ?? string.Join(',', PageConnexion.Names())),
        ];

    /// <summary>Accepte aussi le dossier LaunchBox lui-même : la bibliothèque est alors son dossier parent.</summary>
    public static string LibraryRoot(string dossier)
    {
        var dossierCourant = new DirectoryInfo(dossier);

        if (
            dossierCourant.Name.Equals("Launchbox", StringComparison.OrdinalIgnoreCase)
            && dossierCourant.Parent is { } parent
            && Directory.Exists(Path.Combine(dossier, "Data"))
        )
        {
            return parent.FullName;
        }

        return dossier;
    }
}
