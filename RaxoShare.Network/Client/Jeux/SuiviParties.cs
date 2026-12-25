using System.Diagnostics;
using System.Text.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>
/// Mesure les parties et range les captures. Tout est gardé sur le disque jusqu'à l'envoi au serveur.
/// </summary>
public sealed class SuiviParties : IDisposable
{
    sealed class Data
    {
        public List<Partie> Unsent { get; set; } = [];
        public List<CaptureLocale> Captures { get; set; } = [];
    }

    readonly string _fichier;
    readonly Func<string> _captures;

    readonly Data _donnees;
    readonly Lock _verrou = new();
    Process? _processus;

    string? _idJeu;
    string? _titre;

    DateTimeOffset _debut;
    readonly Stopwatch _horloge = new();

    public event Action? Changed;

    /// <param name="captures">Dossier des captures, relu à chaque fois car il peut changer.</param>
    public SuiviParties(string dossier, Func<string>? captures = null)
    {
        _captures = captures ?? (() => Path.Combine(dossier, "Captures"));
        _fichier = Path.Combine(dossier, "activite.json");
        Directory.CreateDirectory(dossier);

        if (File.Exists(_fichier))
        {
            _donnees = JsonSerializer.Deserialize<Data>(File.ReadAllText(_fichier)) ?? new();
        }
        else
        {
            _donnees = new();
        }
    }

    void Enregistrer()
    {
        File.WriteAllText(_fichier + ".tmp", JsonSerializer.Serialize(_donnees));
        File.Move(_fichier + ".tmp", _fichier, true);
    }

    public string? PlayingId
    {
        get
        {
            lock (_verrou)
            {
                return _idJeu;
            }
        }
    }

    public string? PlayingTitle
    {
        get
        {
            lock (_verrou)
            {
                return _titre;
            }
        }
    }

    public int? ProcessId
    {
        get
        {
            lock (_verrou)
            {
                return _processus?.Id;
            }
        }
    }

    public void Start(ProcessStartInfo infos, string idJeu, string titre)
    {
        lock (_verrou)
        {
            if (_idJeu is not null)
            {
                throw new InvalidOperationException($"{_titre} est déjà en cours. Quittez-le d'abord.");
            }

            _processus = Process.Start(infos) ?? throw new InvalidOperationException("L'émulateur n'a pas démarré.");
            _idJeu = idJeu;
            _titre = titre;
            _debut = DateTimeOffset.UtcNow;
            _horloge.Restart();
            _ = SurveillerAsync(_processus);
        }

        Changed?.Invoke();
    }

    async Task SurveillerAsync(Process processus)
    {
        await processus.WaitForExitAsync().ConfigureAwait(false);
        Arreter(processus);
    }

    void Arreter(Process processus)
    {
        lock (_verrou)
        {
            if (_processus != processus)
            {
                return;
            }

            var secondes = (long)_horloge.Elapsed.TotalSeconds;

            // Un lancement raté ou refermé aussitôt ne compte pas comme une partie.
            if (secondes >= 15)
            {
                _donnees.Unsent.Add(new(Guid.NewGuid().ToString("n"), _idJeu!, _debut, secondes));
                Enregistrer();
            }

            _processus = null;
            _idJeu = null;
            _titre = null;
            processus.Dispose();
        }

        Changed?.Invoke();
    }

    public List<Partie> Unsent()
    {
        lock (_verrou)
        {
            return [.. _donnees.Unsent];
        }
    }

    public void Sent(List<Partie> envoyes)
    {
        lock (_verrou)
        {
            _donnees.Unsent.RemoveAll(partie => envoyes.Any(partieCourante => partieCourante.Id == partie.Id));
            Enregistrer();
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Changement d'utilisateur : ses parties non envoyées ne doivent pas être attribuées au suivant.
    /// </summary>
    public void Forget()
    {
        lock (_verrou)
        {
            _donnees.Unsent.Clear();
            Enregistrer();
        }
    }

    public string NewCapturePath()
    {
        var dossier = Directory.CreateDirectory(_captures()).FullName;
        return Path.Combine(dossier, $"{DateTime.Now:yyyy-MM-dd HH-mm-ss-fff}.jpg");
    }

    public void AddCapture(string fichier)
    {
        lock (_verrou)
        {
            if (_idJeu is null)
            {
                return;
            }

            _donnees.Captures.Insert(0, new(fichier, _idJeu, _titre!, DateTimeOffset.Now, null));
            Enregistrer();
        }

        Changed?.Invoke();
    }

    public List<CaptureLocale> Captures()
    {
        lock (_verrou)
        {
            return [.. _donnees.Captures.Where(capture => File.Exists(capture.File))];
        }
    }

    public void SetPublished(string fichier, string? media)
    {
        lock (_verrou)
        {
            var i = _donnees.Captures.FindIndex(capture => capture.File == fichier);

            if (i >= 0)
            {
                _donnees.Captures[i] = _donnees.Captures[i] with { Media = media };
                Enregistrer();
            }
        }

        Changed?.Invoke();
    }

    public void DeleteCapture(string fichier)
    {
        lock (_verrou)
        {
            if (_donnees.Captures.RemoveAll(capture => capture.File == fichier) == 0)
            {
                return;
            }

            File.Delete(fichier);
            Enregistrer();
        }

        Changed?.Invoke();
    }

    public void Dispose()
    {
        Process? processus;

        lock (_verrou)
        {
            processus = _processus;
        }

        if (processus is not null)
        {
            Arreter(processus); // le jeu continue, mais le temps déjà joué est enregistré
        }
    }
}
