using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>
/// Jeux déjà présents dans le dossier des émulateurs de ce PC, par exemple après un import RomStation. Ils sont lancés
/// là où ils sont, sans copie. Ce sont les originaux : le launcher ne les modifie et ne les efface jamais.
/// </summary>
public sealed partial class GestionnaireJeux
{
    const string DossierPartage = "Emulateurs/";

    /// <summary>Fiches déjà comparées aux fichiers de ce PC depuis le démarrage.</summary>
    readonly Dictionary<string, InfosJeu> _examines = [];

    /// <summary>Vrai si le jeu est lancé depuis le dossier des émulateurs de ce PC, sans avoir été copié.</summary>
    public bool IsInPlace(string id)
    {
        lock (_verrou)
        {
            return _etat.InPlace.Contains(id);
        }
    }

    /// <summary>
    /// Considère comme installés les jeux du catalogue dont tous les fichiers sont déjà sur ce PC, et oublie ceux qui
    /// n'y sont plus.
    /// </summary>
    public async Task FindInPlaceAsync(
        IEnumerable<InfosJeu> catalogue,
        string dossierEmulateurs,
        CancellationToken annulation = default
    )
    {
        var change = await Task.Run(OublierDisparus, annulation);
        var jeux = catalogue.ToList();
        OublierExamens(jeux);

        foreach (var jeu in jeux.Where(AExaminer).ToList())
        {
            var manifeste = await _serveur.GameAsync(jeu.Id, annulation);
            var present = await Task.Run(() => EstSurPlace(manifeste, dossierEmulateurs), annulation);

            lock (_verrou)
            {
                _examines[jeu.Id] = jeu;
            }

            if (present)
            {
                change |= Adopter(manifeste, dossierEmulateurs);
            }
        }

        if (change)
        {
            Changed?.Invoke();
        }
    }

    /// <summary>Un jeu sorti du catalogue sera examiné de nouveau s'il y revient.</summary>
    void OublierExamens(List<InfosJeu> catalogue)
    {
        var presents = catalogue.Select(jeu => jeu.Id).ToHashSet();

        lock (_verrou)
        {
            foreach (var id in _examines.Keys.Where(id => !presents.Contains(id)).ToList())
            {
                _examines.Remove(id);
            }
        }
    }

    bool AExaminer(InfosJeu jeu)
    {
        // Un jeu Windows n'a pas d'émulateur : il n'est pas dans ce dossier.
        if (string.IsNullOrEmpty(jeu.EmulatorId))
        {
            return false;
        }

        lock (_verrou)
        {
            if (_examines.GetValueOrDefault(jeu.Id) == jeu)
            {
                return false;
            }

            return !_etat.Games.ContainsKey(jeu.Id) || _etat.InPlace.Contains(jeu.Id);
        }
    }

    /// <summary>Renvoie vrai si le jeu n'était pas encore installé.</summary>
    bool Adopter(ManifesteJeu jeu, string dossierEmulateurs)
    {
        var id = jeu.Game.Id;

        lock (_verrou)
        {
            var copie = _etat.Games.ContainsKey(id) && !_etat.InPlace.Contains(id);

            if (copie || _taches.Any(tache => tache.GameId == id && tache.Active))
            {
                return false;
            }

            _etat.Games[id] = jeu;
            _etat.GamePlaces[id] = dossierEmulateurs;
            var nouveau = _etat.InPlace.Add(id);
            Enregistrer();

            return nouveau;
        }
    }

    bool OublierDisparus()
    {
        List<(ManifesteJeu Jeu, string Place)> surPlace;

        lock (_verrou)
        {
            surPlace = [.. _etat.InPlace.Select(id => (_etat.Games[id], _etat.GamePlaces[id]))];
        }

        // Disque débranché : les jeux ne sont pas effacés pour autant.
        var disparus = surPlace
            .Where(paire => Directory.Exists(paire.Place) && !PeutEtreLance(paire.Jeu, paire.Place))
            .Select(paire => paire.Jeu.Game.Id)
            .ToList();

        foreach (var id in disparus)
        {
            Oublier(id);
        }

        return disparus.Count > 0;
    }

    /// <summary>Retire le jeu de la liste des jeux installés, sans toucher à ses fichiers.</summary>
    void Oublier(string id)
    {
        lock (_verrou)
        {
            _etat.InPlace.Remove(id);
            _etat.Games.Remove(id);
            _etat.GamePlaces.Remove(id);
            _examines.Remove(id);
            Enregistrer();
        }
    }

    bool EstSurPlace(ManifesteJeu jeu, string dossierEmulateurs)
    {
        try
        {
            return jeu.Files.All(fichier => DuDossierPartage(fichier.Path))
                && PeutEtreLance(jeu, dossierEmulateurs)
                && jeu.Files.All(fichier => MemeTaille(fichier, dossierEmulateurs));
        }
        catch (InvalidDataException)
        {
            return false; // nom de fichier refusé par SafePath
        }
    }

    bool PeutEtreLance(ManifesteJeu jeu, string place)
    {
        return jeu.Launch is { } lancement
            && DuDossierPartage(lancement.Exe)
            && File.Exists(CheminLocal(place, lancement.Exe))
            && File.Exists(CheminLocal(place, jeu.MainFile));
    }

    static bool DuDossierPartage(string relatif)
    {
        return relatif.StartsWith(DossierPartage, StringComparison.OrdinalIgnoreCase);
    }

    bool MemeTaille(FichierJeu fichier, string place)
    {
        var local = new FileInfo(CheminLocal(place, fichier.Path));

        return local.Exists && local.Length == fichier.Size;
    }

    /// <summary>Un jeu sur place utilise l'émulateur du même dossier, même si le launcher en a copié un autre.</summary>
    string? PlaceEmulateurDuJeu(string id, ParametresLancement lancement)
    {
        return IsInPlace(id) ? PlaceDuJeu(id) : PlaceEmulateur(lancement.EmulatorId);
    }
}
