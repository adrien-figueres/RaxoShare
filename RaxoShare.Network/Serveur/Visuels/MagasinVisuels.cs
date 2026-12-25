using System.Text.Json;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Visuels et textes trouvés pour un jeu ou un film. Les champs d'images sont des noms de fichiers de « visuels ».
/// </summary>
public sealed record FicheVisuels(
    string Title,
    string? Year,
    string? Notes,
    string Source,
    string? Cover,
    string? Background,
    string? Logo,
    List<string> Shots
);

/// <summary>
/// Visuels téléchargés chez les services externes, gardés dans les données du serveur : la bibliothèque LaunchBox n'est
/// jamais modifiée.
/// </summary>
public sealed class MagasinVisuels
{
    readonly Lock _verrou = new();

    readonly string _dossier;
    readonly string _index;

    readonly Dictionary<string, FicheVisuels> _entrees;

    /// <summary>Change à chaque modification : le catalogue sait alors qu'il doit se reconstruire.</summary>
    public int Version { get; private set; }

    public MagasinVisuels(string donnees)
    {
        _dossier = Path.Combine(Path.GetFullPath(donnees), "visuels");
        Directory.CreateDirectory(_dossier);
        _index = Path.Combine(_dossier, "index.json");

        try
        {
            if (File.Exists(_index))
            {
                _entrees = JsonSerializer.Deserialize<Dictionary<string, FicheVisuels>>(File.ReadAllText(_index)) ?? [];
            }
            else
            {
                _entrees = [];
            }
        }
        catch (JsonException)
        {
            _entrees = [];
        }
    }

    public static string GameKey(string id) => "game:" + id;

    public int Count
    {
        get
        {
            lock (_verrou)
            {
                return _entrees.Count;
            }
        }
    }

    public FicheVisuels? Get(string cle)
    {
        lock (_verrou)
        {
            return _entrees.GetValueOrDefault(cle);
        }
    }

    public string? Cover(string cle) => Get(cle)?.Cover is { } fichier ? PathOf(fichier) : null;

    public string? PathOf(string? fichier)
    {
        if (
            fichier is not null
            && Path.Combine(_dossier, Path.GetFileName(fichier)) is var chemin
            && File.Exists(chemin)
        )
        {
            return chemin;
        }

        return null;
    }

    void Enregistrer()
    {
        Version++;
        File.WriteAllText(_index + ".tmp", JsonSerializer.Serialize(_entrees));
        File.Move(_index + ".tmp", _index, true);
    }

    static IEnumerable<string> Fichiers(FicheVisuels fiche) =>
        new[] { fiche.Cover, fiche.Background, fiche.Logo }.Concat(fiche.Shots).OfType<string>();

    void Nettoyer(FicheVisuels? ancien, FicheVisuels? maintenant)
    {
        if (ancien is null)
        {
            return;
        }

        foreach (var fichier in Fichiers(ancien).Except(maintenant is null ? [] : Fichiers(maintenant)))
        {
            try
            {
                File.Delete(Path.Combine(_dossier, Path.GetFileName(fichier)));
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Enregistre une image déjà redessinée et renvoie son nom.</summary>
    public string Add(byte[] image, bool png)
    {
        var nom = Guid.NewGuid().ToString("n") + (png ? ".png" : ".jpg");
        File.WriteAllBytes(Path.Combine(_dossier, nom), image);
        return nom;
    }

    public void Set(string cle, FicheVisuels fiche)
    {
        lock (_verrou)
        {
            var ancien = _entrees.GetValueOrDefault(cle);
            _entrees[cle] = fiche;
            Enregistrer();
            Nettoyer(ancien, fiche);
        }
    }

    public bool Remove(string cle)
    {
        lock (_verrou)
        {
            if (!_entrees.Remove(cle, out var ancien))
            {
                return false;
            }

            Enregistrer();
            Nettoyer(ancien, null);
            return true;
        }
    }

    /// <summary>Suit un fichier ou un dossier renommé, avec tout ce qu'il contient.</summary>
    public void Move(string depart, string destination)
    {
        lock (_verrou)
        {
            var deplaces = _entrees
                .Keys.Where(cle => cle == depart || cle.StartsWith(depart + "/", StringComparison.Ordinal))
                .ToList();

            foreach (var cleCourante in deplaces)
            {
                _entrees.Remove(cleCourante, out var fiche);
                _entrees[destination + cleCourante[depart.Length..]] = fiche!;
            }

            if (deplaces.Count > 0)
            {
                Enregistrer();
            }
        }
    }
}
