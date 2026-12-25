using System.Text.Json;
using Microsoft.Win32;
using RaxoShare.Commun;

namespace RaxoShare.Setup;

/// <summary>Réponses de l'utilisateur, remplies d'avance avec ce qui est trouvé sur ce PC.</summary>
public sealed class ChoixInstallation
{
    public string LaunchBox = "";
    public string Emulators = "";
    public string Backups = "";
    public string User = "";
    public string Password = "";
    public string Confirm = "";

    public int Port = 8443;

    public bool Tls12;
    public bool AutoBackup = true;

    // Nom de domaine et sécurité
    public string Domain = "";
    public string Provider = "";
    public string BackupPassword = "";
    public string BackupConfirm = "";

    public bool UseDomain;
    public bool Certificate = true;
    public bool Terms;
    public bool Hsts;
    public bool AdminLocal = true;
    public bool GuestsLocal = true;
    public bool EncryptBackups;

    public readonly Dictionary<string, string> Keys = [];

    /// <summary>Clés déjà enregistrées par une installation précédente ou le backoffice.</summary>
    public readonly HashSet<string> SavedKeys = [];
    public readonly bool BackupKeySaved;
    public string? CleanDomain => ReglagesDomaine.Clean(Domain);

    public bool HasKey(string id) => Keys.GetValueOrDefault(id) is { Length: > 0 } || SavedKeys.Contains(id);

    public Dictionary<string, string> AllKeys()
    {
        var tous = Installateur.ReadSecrets();

        foreach (var (cle, valeur) in Keys)
        {
            if (valeur != "")
            {
                tous[cle] = valeur;
            }
        }

        return tous;
    }

    /// <summary>Un serveur est déjà installé : on le met à jour.</summary>
    public readonly bool Installed;

    /// <summary>Des comptes existent déjà : l'administrateur aussi.</summary>
    public readonly bool HasAdmin;

    public ChoixInstallation()
    {
        using var cle = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\RaxoShare\Serveur");
        Installed = cle is not null;
        HasAdmin = Installateur.AccountsExist();

        if (int.TryParse(cle?.GetValue("Port")?.ToString(), out var port))
        {
            Port = port;
        }

        Tls12 = cle?.GetValue("Tls12")?.ToString() == "1";
        SavedKeys.UnionWith(Installateur.ReadSecrets().Keys);
        BackupKeySaved = EncryptBackups = SavedKeys.Contains(FichierSecrets.BackupKey);

        if (Installateur.ReadSettings()["Domain"]?.Deserialize<ReglagesDomaine>() is { Name.Length: > 0 } domaine)
        {
            UseDomain = true;
            Domain = domaine.Name;
            Provider = domaine.Provider;
            Certificate = domaine.Certificate;
            Terms = domaine.TermsAccepted;
            Hsts = domaine.Hsts;

            if (Installateur.ReadSettings()["Access"]?.Deserialize<ReglagesAcces>() is { } acces)
            {
                AdminLocal = acces.AdminLocal;
                GuestsLocal = acces.GuestsLocal;
            }
        }

        var racines = DriveInfo
            .GetDrives()
            .Where(disque => disque is { DriveType: DriveType.Fixed, IsReady: true })
            .Select(disque => disque.RootDirectory.FullName)
            .ToList();

        if (cle?.GetValue("Library")?.ToString() is { Length: > 0 } ancien)
        {
            racines.Insert(0, ancien);
        }

        LaunchBox = racines
            .Select(racine => Path.Combine(racine, "LaunchBox"))
            .FirstOrDefault(dossier => Directory.Exists(Path.Combine(dossier, "Data", "Platforms")))
            ?? "";

        if (LaunchBox != "")
        {
            LaunchBox = new DirectoryInfo(Path.GetDirectoryName(LaunchBox)!)
                .GetDirectories("LaunchBox")
                .FirstOrDefault()
                ?.FullName
                ?? LaunchBox;
        }

        Emulators = racines
            .SelectMany(racine => new[] { Path.Combine(racine, "Emulateurs"), Path.Combine(racine, "Emulators") })
            .FirstOrDefault(Directory.Exists)
            ?? "";

        // De préférence un autre disque que celui de Windows et de la bibliothèque.
        var utilises = new[]
        {
            Path.GetPathRoot(Environment.SystemDirectory),
            Path.GetPathRoot(LaunchBox),
            Path.GetPathRoot(Emulators),
        };

        var disqueCourant = DriveInfo
            .GetDrives()
            .Where(disque =>
                disque is { DriveType: DriveType.Fixed, IsReady: true }
                && !utilises.Contains(disque.Name, StringComparer.OrdinalIgnoreCase)
            )
            .MaxBy(disque => disque.AvailableFreeSpace);

        if (disqueCourant is null)
        {
            Backups = Installateur.DefaultBackups;
        }
        else
        {
            Backups = Path.Combine(disqueCourant.Name, "Sauvegardes RaxoShare");
        }
    }
}
