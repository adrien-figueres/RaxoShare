using System.Security.Cryptography;
using System.Text.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Réglages d'émulateurs publiés par les administrateurs, posés par les launchers à l'installation d'un jeu.
/// </summary>
public sealed class DepotReglagesEmulateurs
{
    const int MaxFichiers = 1000;
    const int MaxCaracteres = 8 << 20;
    const int MaxChemin = 200;

    readonly string _fichier;
    readonly string _dossierBios;
    readonly Lock _verrou = new();
    readonly Dictionary<string, ReglagesEmulateur> _reglages;

    public DepotReglagesEmulateurs(string donnees)
    {
        _fichier = Path.Combine(donnees, "reglages-emulateurs.json");
        _dossierBios = Path.Combine(donnees, "bios-emulateurs");

        try
        {
            if (File.Exists(_fichier))
            {
                _reglages = JsonSerializer.Deserialize<Dictionary<string, ReglagesEmulateur>>(
                    File.ReadAllText(_fichier)
                ) ?? [];
            }
            else
            {
                _reglages = [];
            }
        }
        catch (JsonException)
        {
            _reglages = [];
        }
    }

    public List<InfosReglagesEmulateur> List()
    {
        lock (_verrou)
        {
            return [.. _reglages.Select(paire => new InfosReglagesEmulateur(paire.Key, paire.Value.Date))];
        }
    }

    public ReglagesEmulateur? Get(string id)
    {
        lock (_verrou)
        {
            var reglages = _reglages.GetValueOrDefault(id);

            if (reglages?.Bios is null)
            {
                return reglages;
            }

            // Un BIOS effacé du serveur n'est plus annoncé : le prochain partage le renverra.
            return reglages with
            {
                Bios = reglages.Bios.Where(bios => File.Exists(CheminBios(bios.Sha256))).ToList(),
            };
        }
    }

    public void Set(string id, DemandeReglagesEmulateur demande)
    {
        if (demande.Files is not { Count: > 0 and <= MaxFichiers } fichiers)
        {
            throw new RefusException("Aucun réglage à partager, ou trop de fichiers.");
        }

        if (fichiers.Any(fichier => fichier?.Content is null || !CheminAccepte(fichier.Path)))
        {
            throw new RefusException("Fichier de réglages refusé.");
        }

        if (fichiers.Sum(fichier => (long)fichier.Content.Length) > MaxCaracteres)
        {
            throw new RefusException("Ces réglages sont trop volumineux.", 413);
        }

        if (demande.Bios is not null)
        {
            VerifierBios(demande.Bios);
        }

        lock (_verrou)
        {
            var anciens = _reglages.GetValueOrDefault(id)?.Bios;

            // Un launcher trop ancien n'envoie pas de BIOS : ceux déjà partagés restent.
            _reglages[id] = new(DateTimeOffset.UtcNow, fichiers, demande.Bios ?? anciens);
            Enregistrer();
            EffacerBiosInutiles(anciens);
        }
    }

    public bool Remove(string id)
    {
        lock (_verrou)
        {
            var anciens = _reglages.GetValueOrDefault(id)?.Bios;

            if (!_reglages.Remove(id))
            {
                return false;
            }

            Enregistrer();
            EffacerBiosInutiles(anciens);
            return true;
        }
    }

    // ---------- BIOS ----------
    string CheminBios(string empreinte)
    {
        return Path.Combine(_dossierBios, empreinte);
    }

    void VerifierBios(List<BiosPartage> partages)
    {
        if (partages.Count > BiosPartage.MaxFichiers)
        {
            throw new RefusException("Trop de BIOS à partager.");
        }

        foreach (var bios in partages)
        {
            if (bios is null || !bios.IsValid())
            {
                throw new RefusException("BIOS refusé.");
            }

            if (!File.Exists(CheminBios(bios.Sha256)))
            {
                throw new RefusException($"Le BIOS {bios.Name} n'a pas été reçu.");
            }
        }
    }

    /// <summary>Reçoit un BIOS, rangé sous son empreinte. Il n'est distribué qu'une fois cité par des réglages.</summary>
    public async Task AddBiosAsync(string empreinte, Stream contenu, CancellationToken annulation)
    {
        if (!BiosPartage.IsHash(empreinte))
        {
            throw new RefusException("BIOS refusé.");
        }

        using var memoire = new MemoryStream();
        var tampon = new byte[81920];
        var lus = await contenu.ReadAsync(tampon, annulation);

        while (lus > 0)
        {
            memoire.Write(tampon, 0, lus);

            if (memoire.Length > BiosPartage.MaxTaille)
            {
                throw new RefusException("Ce BIOS est trop volumineux.", 413);
            }

            lus = await contenu.ReadAsync(tampon, annulation);
        }

        var octets = memoire.ToArray();

        if (Convert.ToHexStringLower(SHA256.HashData(octets)) != empreinte)
        {
            throw new RefusException("Ce BIOS a été abîmé pendant l'envoi.");
        }

        lock (_verrou)
        {
            Directory.CreateDirectory(_dossierBios);
            File.WriteAllBytes(CheminBios(empreinte) + ".tmp", octets);
            File.Move(CheminBios(empreinte) + ".tmp", CheminBios(empreinte), true);
        }
    }

    /// <summary>Fichier d'un BIOS partagé avec cet émulateur, ou null.</summary>
    public string? FindBios(string id, string empreinte)
    {
        var partages = Get(id)?.Bios;

        if (partages is null || !partages.Any(bios => bios.Sha256 == empreinte))
        {
            return null;
        }

        return CheminBios(empreinte);
    }

    /// <summary>Efface les BIOS qui viennent d'être retirés, et ceux dont le partage n'a jamais abouti.</summary>
    void EffacerBiosInutiles(List<BiosPartage>? retires)
    {
        if (!Directory.Exists(_dossierBios))
        {
            return;
        }

        var cites = _reglages
            .Values.SelectMany(reglages => reglages.Bios ?? [])
            .Select(bios => bios.Sha256)
            .ToHashSet();

        var empreintesRetirees = (retires ?? []).Select(bios => bios.Sha256).ToHashSet();
        var limite = DateTime.UtcNow.AddDays(-1);

        foreach (var fichier in new DirectoryInfo(_dossierBios).GetFiles())
        {
            var inutile = empreintesRetirees.Contains(fichier.Name) || fichier.LastWriteTimeUtc < limite;

            if (inutile && !cites.Contains(fichier.Name))
            {
                try
                {
                    fichier.Delete();
                }
                catch (IOException)
                {
                    // En cours de téléchargement : effacé au prochain partage.
                }
            }
        }
    }

    /// <summary>Un fichier .ini, dont le chemin ne peut pas sortir du dossier de réglages.</summary>
    static bool CheminAccepte(string? chemin) =>
        chemin is { Length: <= MaxChemin }
        && chemin.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)
        && chemin
            .Split('/')
            .All(partie =>
                partie.Trim() != ""
                && !partie.EndsWith('.')
                && !partie.EndsWith(' ')
                && !partie.Any(caractere => char.IsControl(caractere) || "\\:*?\"<>|".Contains(caractere))
            );

    void Enregistrer()
    {
        File.WriteAllText(_fichier + ".tmp", JsonSerializer.Serialize(_reglages));
        File.Move(_fichier + ".tmp", _fichier, true);
    }
}
