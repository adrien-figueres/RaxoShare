using System.Security.Cryptography;
using System.Text.Json;

namespace RaxoShare.Commun;

/// <summary>Clés du serveur (fournisseur DNS, compte Let's Encrypt, sauvegardes) dans « secrets.dat ».
/// Sous Windows, le fichier est chiffré pour ce PC : copié ailleurs, il est illisible. Il n'entre dans aucune sauvegarde.</summary>
public sealed class FichierSecrets(string dossierDonnees)
{
    public const string AcmeKey = "acme-key";
    public const string BackupKey = "backup-key";
    public const string BackupSalt = "backup-salt";

    static readonly byte[] Usage = "RaxoShare.Secrets.v1"u8.ToArray();
    static readonly Lock Acces = new();
    readonly string _fichier = Path.Combine(dossierDonnees, "secrets.dat");

    public Dictionary<string, string> Read()
    {
        lock (Acces)
        {
            if (!File.Exists(_fichier))
            {
                return [];
            }

            try
            {
                var donnees = File.ReadAllBytes(_fichier);

                if (OperatingSystem.IsWindows())
                {
                    donnees = ProtectedData.Unprotect(donnees, Usage, DataProtectionScope.LocalMachine);
                }

                return JsonSerializer.Deserialize<Dictionary<string, string>>(donnees) ?? [];
            }
            // Données reprises d'un autre PC : les clés sont à ressaisir.
            catch (Exception erreur) when (erreur is CryptographicException or JsonException)
            {
                return [];
            }
        }
    }

    /// <summary>Ajoute ou remplace des clés ; une valeur null retire la clé.</summary>
    public void Write(params (string Name, string? Value)[] changements)
    {
        lock (Acces)
        {
            var tous = Read();

            foreach (var (nom, valeur) in changements)
            {
                if (valeur is null)
                {
                    tous.Remove(nom);
                }
                else
                {
                    tous[nom] = valeur;
                }
            }

            var donnees = JsonSerializer.SerializeToUtf8Bytes(tous);

            if (OperatingSystem.IsWindows())
            {
                donnees = ProtectedData.Protect(donnees, Usage, DataProtectionScope.LocalMachine);
            }

            var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };

            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var flux = new FileStream(_fichier + ".tmp", options))
            {
                flux.Write(donnees);
            }

            File.Move(_fichier + ".tmp", _fichier, true);
        }
    }

    public void SetBackupPassword(string? motDePasse)
    {
        if (motDePasse is null)
        {
            Write((BackupKey, null), (BackupSalt, null));
            return;
        }

        var sel = RandomNumberGenerator.GetBytes(16);

        Write(
            (BackupKey, Convert.ToBase64String(FichierChiffre.Derive(motDePasse, sel))),
            (BackupSalt, Convert.ToBase64String(sel))
        );
    }
}
