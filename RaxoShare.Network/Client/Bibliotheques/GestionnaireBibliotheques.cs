using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace RaxoShare.Network.Client;

/// <summary>
/// Comptes de boutiques liés sur ce PC et leurs jeux. Tout reste ici : le serveur RaxoShare n'en reçoit rien. Le fichier
/// est chiffré avec le compte Windows de l'utilisateur (DPAPI), car il contient les accès aux boutiques.
/// À utiliser depuis un seul thread, celui de l'interface.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class GestionnaireBibliotheques
{
    static readonly byte[] Usage = "RaxoShare.Libraries.v1"u8.ToArray();
    static readonly TimeSpan DureeValidite = TimeSpan.FromHours(12);
    static readonly TimeSpan DelaiEntreLectures = TimeSpan.FromMinutes(10);
    static readonly TimeSpan DelaiEntreRecherches = TimeSpan.FromSeconds(10);

    readonly string _fichier;
    readonly string _dossierImages;
    readonly ClientBoutiques _client;
    readonly List<CompteExterne> _comptes;
    readonly Dictionary<string, string> _erreurs = [];

    HashSet<string> _installes = [];
    DateTime _prochaineLecture = DateTime.MinValue;
    DateTime _prochaineRecherche = DateTime.MinValue;
    bool _recherche;

    /// <param name="transport">Remplaçable pour les essais.</param>
    public GestionnaireBibliotheques(string fichier, string dossierImages, HttpMessageHandler? transport = null)
    {
        _fichier = fichier;
        _dossierImages = dossierImages;
        _client = new ClientBoutiques(transport);
        Stores = [new BoutiqueSteam(_client), new BoutiqueGog(_client), new BoutiqueEpic(_client)];
        _comptes = Charger();
    }

    public IReadOnlyList<BoutiqueExterne> Stores { get; }
    public IReadOnlyList<CompteExterne> Accounts => _comptes;

    /// <summary>Augmente à chaque changement à afficher.</summary>
    public int Version { get; private set; }

    /// <summary>Une lecture des bibliothèques est en cours.</summary>
    public bool Refreshing { get; private set; }

    public BoutiqueExterne Store(string identifiant) => Stores.First(boutique => boutique.Id == identifiant);

    public CompteExterne? Account(string boutique) => _comptes.FirstOrDefault(compte => compte.Store == boutique);

    /// <summary>Dernier échec de lecture de cette boutique, ou null.</summary>
    public string? Error(string boutique) => _erreurs.GetValueOrDefault(boutique);

    public bool IsInstalled(JeuExterne jeu) => _installes.Contains(jeu.Key);

    // ---------- comptes ----------
    /// <summary>Lie un compte et lit ses jeux. En cas d'échec, rien n'est changé.</summary>
    public async Task LinkAsync(string identifiant, string compte, string code)
    {
        var boutique = Store(identifiant);
        SessionBoutique session;
        List<JeuExterne> jeux;

        try
        {
            session = await boutique.LinkAsync(compte, code);
            jeux = await boutique.GamesAsync(session);
        }
        catch (RefusBoutiqueException)
        {
            throw new InvalidOperationException(boutique.RefusedText);
        }

        Unlink(identifiant);
        _comptes.Add(session.Account with { Games = jeux, Updated = DateTimeOffset.UtcNow });
        Enregistrer();
        _prochaineRecherche = DateTime.MinValue;
    }

    public void Unlink(string boutique)
    {
        _comptes.RemoveAll(compte => compte.Store == boutique);
        _erreurs.Remove(boutique);
        Enregistrer();

        if (!Directory.Exists(_dossierImages))
        {
            return;
        }

        foreach (var image in Directory.EnumerateFiles(_dossierImages, boutique + "-*"))
        {
            try
            {
                File.Delete(image);
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
            {
                // Image encore ouverte : elle ne sert plus et ne gêne pas.
            }
        }
    }

    /// <summary>Relit les bibliothèques trop anciennes, ou toutes si on le demande.</summary>
    public async Task RefreshAsync(bool toutes)
    {
        var aLire = new List<CompteExterne>();

        if (Refreshing)
        {
            return;
        }

        if (!toutes && DateTime.UtcNow < _prochaineLecture)
        {
            return;
        }

        foreach (var compte in _comptes)
        {
            if (toutes || DateTimeOffset.UtcNow - compte.Updated > DureeValidite)
            {
                aLire.Add(compte);
            }
        }

        if (aLire.Count == 0)
        {
            return;
        }

        Refreshing = true;
        Version++;

        try
        {
            foreach (var compte in aLire)
            {
                await LireAsync(compte);
            }
        }
        finally
        {
            _prochaineLecture = DateTime.UtcNow + DelaiEntreLectures;
            Refreshing = false;
            Version++;
        }
    }

    async Task LireAsync(CompteExterne compte)
    {
        var boutique = Store(compte.Store);
        var actuel = compte;
        SessionBoutique session;
        List<JeuExterne> jeux;

        try
        {
            session = await boutique.RenewAsync(compte);

            // Le jeton précédent ne vaut plus rien : le nouveau est gardé avant toute autre demande.
            if (!Remplacer(actuel, session.Account))
            {
                return;
            }

            actuel = session.Account;
            jeux = await boutique.GamesAsync(session);

            var complet = actuel with
            {
                Games = jeux,
                Updated = DateTimeOffset.UtcNow,
                Expired = false,
            };

            if (Remplacer(actuel, complet))
            {
                _erreurs.Remove(compte.Store);
            }
        }
        catch (RefusBoutiqueException)
        {
            Remplacer(actuel, actuel with { Expired = true });
        }
        catch (Exception erreur) when (erreur is InvalidOperationException or IOException)
        {
            _erreurs[compte.Store] = erreur.Message;
        }
    }

    /// <summary>Faux si le compte a été délié ou lié de nouveau pendant la lecture : son résultat est alors ignoré.</summary>
    bool Remplacer(CompteExterne ancien, CompteExterne nouveau)
    {
        var position = _comptes.FindIndex(compte => ReferenceEquals(compte, ancien));

        if (position < 0)
        {
            return false;
        }

        _comptes[position] = nouveau;
        Enregistrer();
        return true;
    }

    // ---------- ce PC ----------
    /// <summary>Cherche les jeux installés, au plus toutes les dix secondes.</summary>
    public async Task ScanAsync()
    {
        var identifiants = new List<string>();
        HashSet<string> trouves;

        if (_recherche || _comptes.Count == 0 || DateTime.UtcNow < _prochaineRecherche)
        {
            return;
        }

        foreach (var compte in _comptes)
        {
            identifiants.Add(compte.Store);
        }

        _recherche = true;
        _prochaineRecherche = DateTime.UtcNow + DelaiEntreRecherches;

        try
        {
            trouves = await Task.Run(() => ChercherInstalles(identifiants));

            if (!trouves.SetEquals(_installes))
            {
                _installes = trouves;
                Version++;
            }
        }
        finally
        {
            _recherche = false;
        }
    }

    HashSet<string> ChercherInstalles(List<string> identifiants)
    {
        var trouves = new HashSet<string>();

        foreach (var identifiant in identifiants)
        {
            try
            {
                foreach (var jeu in Store(identifiant).InstalledIds())
                {
                    trouves.Add(identifiant + ":" + jeu);
                }
            }
            catch (Exception erreur)
                when (erreur is IOException or UnauthorizedAccessException or ArgumentException or SecurityException)
            {
                // Boutique illisible pour l'instant : ses jeux restent affichés, sans la mention « Installé ».
            }
        }

        return trouves;
    }

    /// <summary>Lance le jeu, ou ouvre le logiciel de la boutique pour l'installer.</summary>
    public void Open(JeuExterne jeu)
    {
        var boutique = Store(jeu.Store);
        var installe = IsInstalled(jeu);
        ProgrammeJeu? programme = null;

        if (installe)
        {
            programme = boutique.DirectProgram(jeu);
        }

        if (programme is not null)
        {
            Demarrer(
                new ProcessStartInfo(programme.FileName, programme.Arguments)
                {
                    WorkingDirectory = programme.Folder,
                    UseShellExecute = true,
                }
            );

            return;
        }

        if (!ProtocoleConnu(boutique.Protocol))
        {
            throw new InvalidOperationException(
                $"{boutique.ClientName} n'est pas installé sur ce PC. Il est nécessaire pour ouvrir ce jeu."
            );
        }

        Demarrer(new ProcessStartInfo(boutique.OpenAddress(jeu, installe)) { UseShellExecute = true });
    }

    static bool ProtocoleConnu(string protocole)
    {
        using var cle = Registry.ClassesRoot.OpenSubKey(protocole);
        return cle?.GetValue("URL Protocol") is not null;
    }

    static void Demarrer(ProcessStartInfo infos)
    {
        try
        {
            Process.Start(infos)?.Dispose();
        }
        catch (Win32Exception erreur)
        {
            throw new InvalidOperationException("Le jeu n'a pas pu être lancé : " + erreur.Message);
        }
    }

    // ---------- jaquettes ----------
    /// <summary>Jaquette, gardée sur ce PC après le premier téléchargement.</summary>
    public async Task<byte[]> CoverAsync(JeuExterne jeu)
    {
        var boutique = Store(jeu.Store);
        var empreinte = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(jeu.Id)))[..32];
        var fichier = Path.Combine(_dossierImages, $"{jeu.Store}-{empreinte}");
        string? adresse;
        byte[] image;

        if (File.Exists(fichier))
        {
            return await File.ReadAllBytesAsync(fichier);
        }

        adresse = await boutique.CoverAddressAsync(jeu);

        if (string.IsNullOrEmpty(adresse))
        {
            throw new InvalidOperationException("Ce jeu n'a pas de jaquette.");
        }

        image = await _client.ImageAsync(boutique.Name, adresse);
        Directory.CreateDirectory(_dossierImages);
        await File.WriteAllBytesAsync(fichier + ".tmp", image);
        File.Move(fichier + ".tmp", fichier, true);
        return image;
    }

    // ---------- fichier ----------
    List<CompteExterne> Charger()
    {
        byte[] donnees;
        List<CompteExterne> comptes;

        if (!File.Exists(_fichier))
        {
            return [];
        }

        try
        {
            donnees = ProtectedData.Unprotect(File.ReadAllBytes(_fichier), Usage, DataProtectionScope.CurrentUser);
            comptes = JsonSerializer.Deserialize<List<CompteExterne>>(donnees) ?? [];
        }
        // Fichier abîmé ou venant d'un autre compte Windows : les comptes sont à lier de nouveau.
        catch (Exception erreur) when (erreur is CryptographicException or JsonException or IOException)
        {
            return [];
        }

        // Une boutique ajoutée par une version plus récente du launcher est ignorée.
        comptes.RemoveAll(compte => !Stores.Any(boutique => boutique.Id == compte.Store));
        return comptes;
    }

    void Enregistrer()
    {
        var donnees = JsonSerializer.SerializeToUtf8Bytes(_comptes);
        var chiffrees = ProtectedData.Protect(donnees, Usage, DataProtectionScope.CurrentUser);

        Directory.CreateDirectory(Path.GetDirectoryName(_fichier)!);
        File.WriteAllBytes(_fichier + ".tmp", chiffrees);
        File.Move(_fichier + ".tmp", _fichier, true);
        Version++;
    }
}
