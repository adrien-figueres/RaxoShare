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
    readonly Lock _verrou = new();
    readonly Dictionary<string, ReglagesEmulateur> _reglages;

    public DepotReglagesEmulateurs(string donnees)
    {
        _fichier = Path.Combine(donnees, "reglages-emulateurs.json");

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
            return _reglages.GetValueOrDefault(id);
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

        lock (_verrou)
        {
            _reglages[id] = new(DateTimeOffset.UtcNow, fichiers);
            Enregistrer();
        }
    }

    public bool Remove(string id)
    {
        lock (_verrou)
        {
            if (!_reglages.Remove(id))
            {
                return false;
            }

            Enregistrer();
            return true;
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
