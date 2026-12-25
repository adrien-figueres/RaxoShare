using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>
/// Reçoit les logiciels, fichiers et réglages envoyés depuis le backoffice. Rien n'est jamais exécuté : un logiciel
/// reçu attend que l'utilisateur le lance.
/// </summary>
public sealed partial class GestionnaireEnvoisRecus : IDisposable
{
    /// <summary>Après un échec, l'envoi n'est pas retenté à chaque passage.</summary>
    static readonly TimeSpan DelaiApresEchec = TimeSpan.FromMinutes(10);

    readonly ConnexionServeur _serveur;
    readonly GestionnaireJeux _jeux;
    readonly string _fichierEtat;
    readonly Lock _verrou = new();
    readonly SemaphoreSlim _un = new(1);
    readonly CancellationTokenSource _arret = new();
    readonly List<EnvoiLocal> _envois;
    readonly ConcurrentDictionary<string, DateTime> _echecs = new();
    readonly HashSet<string> _echecsAnnonces = [];

    long _recus;
    long _total;

    public GestionnaireEnvoisRecus(ConnexionServeur serveur, GestionnaireJeux jeux, string fichierEtat)
    {
        _serveur = serveur;
        _jeux = jeux;
        _fichierEtat = fichierEtat;
        _envois = Lire(fichierEtat);
    }

    /// <summary>Faux : l'utilisateur accepte chaque envoi lui-même.</summary>
    public Func<bool> AcceptAll { get; init; } = () => true;

    /// <summary>Applique les réglages du launcher. Ceux des émulateurs sont traités ici.</summary>
    public Func<ReglagesEnvoi, Task> ApplySettings { get; init; } = _ => Task.CompletedTask;

    /// <summary>Déclenché, depuis un autre thread, à chaque changement d'état.</summary>
    public event Action? Changed;

    /// <summary>Envoi reçu, en échec ou à accepter : à annoncer une seule fois.</summary>
    public event Action<EnvoiLocal>? Arrived;

    static List<EnvoiLocal> Lire(string fichier)
    {
        try
        {
            if (File.Exists(fichier))
            {
                return JsonSerializer.Deserialize<List<EnvoiLocal>>(File.ReadAllText(fichier)) ?? [];
            }
        }
        catch (Exception erreur) when (erreur is JsonException or IOException)
        {
            // Fichier abîmé : les envois seront comparés de nouveau aux fichiers présents.
        }

        return [];
    }

    void Enregistrer()
    {
        lock (_verrou)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_fichierEtat)!);
            File.WriteAllText(_fichierEtat + ".tmp", JsonSerializer.Serialize(_envois));
            File.Move(_fichierEtat + ".tmp", _fichierEtat, true);
        }
    }

    // ---------- consultation ----------
    /// <summary>Envois connus de ce PC, le plus récent en premier.</summary>
    public List<EnvoiLocal> List()
    {
        lock (_verrou)
        {
            return _envois.OrderByDescending(envoi => envoi.Date).Select(envoi => envoi.Copy()).ToList();
        }
    }

    /// <summary>Avancement de l'envoi en cours, de 0 à 100.</summary>
    public int Percent
    {
        get
        {
            var total = Interlocked.Read(ref _total);

            if (total == 0)
            {
                return 0;
            }

            return (int)Math.Min(100, Interlocked.Read(ref _recus) * 100 / total);
        }
    }

    EnvoiLocal? Trouver(string id)
    {
        lock (_verrou)
        {
            return _envois.FirstOrDefault(envoi => envoi.Id == id);
        }
    }

    EnvoiLocal Exiger(string id)
    {
        return Trouver(id) ?? throw new InvalidOperationException("Cet envoi n'existe plus.");
    }

    // ---------- réception ----------
    /// <summary>
    /// Compare ce PC à ce que le serveur lui destine, et reçoit ce qui manque. Sans effet si une réception est en cours.
    /// </summary>
    public async Task SynchronizeAsync(CancellationToken annulation = default)
    {
        using var liee = CancellationTokenSource.CreateLinkedTokenSource(annulation, _arret.Token);

        if (!await _un.WaitAsync(0, liee.Token))
        {
            return;
        }

        try
        {
            var recus = await _serveur.DeploymentsAsync(liee.Token);
            OublierRetires(recus);

            foreach (var recu in recus)
            {
                await TraiterAsync(recu, liee.Token);
            }
        }
        finally
        {
            _un.Release();
        }
    }

    /// <summary>Une proposition retirée par le serveur n'est plus à accepter.</summary>
    void OublierRetires(List<EnvoiRecu> recus)
    {
        var destines = recus.Select(recu => recu.Id).ToHashSet();
        var change = false;

        lock (_verrou)
        {
            foreach (var envoi in _envois.ToList())
            {
                if (destines.Contains(envoi.Id) || EtatsEnvoi.IsFinal(envoi.State))
                {
                    continue;
                }

                if (envoi.Files.Count > 0)
                {
                    // Nouvelle version annulée : l'ancienne est toujours là.
                    envoi.State = EtatsEnvoi.Done;
                    envoi.Error = null;
                    change = true;
                }
                else if (envoi.Partial.Count == 0)
                {
                    _envois.Remove(envoi);
                    change = true;
                }
                else if (envoi.State != EtatsEnvoi.Failed)
                {
                    envoi.State = EtatsEnvoi.Failed;
                    envoi.Error = "Le serveur a arrêté cet envoi avant la fin.";
                    change = true;
                }
            }
        }

        if (change)
        {
            Enregistrer();
            Changed?.Invoke();
        }
    }

    async Task TraiterAsync(EnvoiRecu recu, CancellationToken annulation)
    {
        var envoi = Trouver(recu.Id);

        if (envoi is not null && envoi.Version == recu.Version && EtatsEnvoi.IsFinal(envoi.State))
        {
            // Réponse perdue, ou PC reconnecté sous une nouvelle identité.
            if (recu.State != envoi.State)
            {
                await SignalerAsync(envoi, annulation);
            }

            return;
        }

        if (envoi is null)
        {
            envoi = new EnvoiLocal { Id = recu.Id, Kind = recu.Kind };

            lock (_verrou)
            {
                _envois.Add(envoi);
            }
        }

        if (envoi.Version != recu.Version)
        {
            envoi.Version = recu.Version;
            envoi.State = EtatsEnvoi.Pending;
            envoi.Date = DateTimeOffset.UtcNow;
            _echecs.TryRemove(envoi.Id, out _);
        }

        envoi.Title = recu.Title;
        envoi.Description = recu.Description;

        if (!AcceptAll() && envoi.Accepted != recu.Version)
        {
            await ProposerAsync(envoi, recu, annulation);
            return;
        }

        if (EstReporte(envoi, recu))
        {
            return;
        }

        await RecevoirAsync(envoi, recu, annulation);
    }

    async Task ProposerAsync(EnvoiLocal envoi, EnvoiRecu recu, CancellationToken annulation)
    {
        var nouveau = envoi.State != EtatsEnvoi.Waiting;

        if (nouveau)
        {
            Definir(envoi, EtatsEnvoi.Waiting, null);
            Arrived?.Invoke(envoi.Copy());
        }

        if (recu.State != EtatsEnvoi.Waiting)
        {
            await SignalerAsync(envoi, annulation);
        }
    }

    /// <summary>Échec récent, ou émulateur peut-être ouvert par une partie : ce sera pour un prochain passage.</summary>
    bool EstReporte(EnvoiLocal envoi, EnvoiRecu recu)
    {
        if (recu.Settings?.Emulators is { Count: > 0 } && _jeux.Tracker.PlayingId is not null)
        {
            return true;
        }

        return _echecs.TryGetValue(envoi.Id, out var date) && DateTime.UtcNow - date < DelaiApresEchec;
    }

    async Task RecevoirAsync(EnvoiLocal envoi, EnvoiRecu recu, CancellationToken annulation)
    {
        Interlocked.Exchange(ref _recus, 0);
        Interlocked.Exchange(ref _total, 0);
        Definir(envoi, EtatsEnvoi.Running, null);
        await SignalerAsync(envoi, annulation);

        try
        {
            if (recu.Kind == TypesEnvoi.Settings)
            {
                await AppliquerReglagesAsync(recu.Settings ?? new(), annulation);
            }
            else
            {
                await Task.Run(() => PoserFichiersAsync(envoi, recu, annulation), annulation);
            }

            _echecs.TryRemove(envoi.Id, out _);
            Definir(envoi, EtatsEnvoi.Done, null);
            Arrived?.Invoke(envoi.Copy());
        }
        catch (Exception erreur) when (EstUneCoupure(erreur, annulation))
        {
            // Serveur éteint ou launcher fermé : la réception reprendra où elle s'est arrêtée.
            throw;
        }
        catch (Exception erreur)
        {
            _echecs[envoi.Id] = DateTime.UtcNow;
            Definir(envoi, EtatsEnvoi.Failed, erreur.Message);

            if (_echecsAnnonces.Add($"{envoi.Id}/{envoi.Version}"))
            {
                Arrived?.Invoke(envoi.Copy());
            }
        }

        await SignalerAsync(envoi, annulation);
    }

    static bool EstUneCoupure(Exception erreur, CancellationToken annulation)
    {
        if (erreur is OperationCanceledException && annulation.IsCancellationRequested)
        {
            return true;
        }

        return erreur is HttpRequestException or HttpIOException;
    }

    async Task AppliquerReglagesAsync(ReglagesEnvoi reglages, CancellationToken annulation)
    {
        await ApplySettings(reglages);

        if (reglages.Emulators is not { Count: > 0 } choisis)
        {
            return;
        }

        var catalogue = await _serveur.CatalogAsync(annulation);

        foreach (var emulateur in catalogue.Emulators)
        {
            // Absent de ce PC : il recevra ces réglages à son installation.
            if (choisis.Contains(emulateur.Id) && _jeux.IsEmulatorInstalled(emulateur))
            {
                await _jeux.TakeSettingsAsync(emulateur, annulation);
            }
        }
    }

    void Definir(EnvoiLocal envoi, string etat, string? erreur)
    {
        lock (_verrou)
        {
            envoi.State = etat;
            envoi.Error = erreur;
            envoi.Date = DateTimeOffset.UtcNow;
        }

        Enregistrer();
        Changed?.Invoke();
    }

    Task SignalerAsync(EnvoiLocal envoi, CancellationToken annulation)
    {
        return _serveur.ReportDeploymentAsync(envoi.Id, new(envoi.Version, envoi.State, envoi.Error), annulation);
    }

    // ---------- choix de l'utilisateur ----------
    /// <summary>Accepte un envoi proposé, refusé ou retiré, ou retente un échec.</summary>
    public async Task AcceptAsync(string id)
    {
        var envoi = Exiger(id);

        if (envoi.State == EtatsEnvoi.Running)
        {
            return;
        }

        envoi.Accepted = envoi.Version;
        _echecs.TryRemove(id, out _);
        Definir(envoi, EtatsEnvoi.Pending, null);
        await SynchronizeAsync();
    }

    public async Task RefuseAsync(string id)
    {
        var envoi = Exiger(id);

        if (envoi.State != EtatsEnvoi.Waiting)
        {
            throw new InvalidOperationException("Cet envoi n'est plus à accepter.");
        }

        Definir(envoi, EtatsEnvoi.Refused, null);
        await SignalerAsync(envoi, _arret.Token);
    }

    /// <summary>
    /// Retire de ce PC ce que l'envoi y a posé. Renvoie le nombre de fichiers gardés, parce que l'utilisateur les a
    /// modifiés ou ajoutés.
    /// </summary>
    public async Task<int> RemoveAsync(string id)
    {
        var envoi = Exiger(id);
        var gardes = 0;

        await _un.WaitAsync(_arret.Token);

        try
        {
            if (envoi.Folder is not null)
            {
                gardes = await Task.Run(() => RetirerFichiers(envoi));
            }

            envoi.Files = [];
            envoi.Partial = [];
            envoi.Program = null;

            if (gardes == 0)
            {
                envoi.Folder = null;
            }

            Definir(envoi, EtatsEnvoi.Removed, null);
        }
        finally
        {
            _un.Release();
        }

        try
        {
            await SignalerAsync(envoi, _arret.Token);
        }
        catch (HttpRequestException)
        {
            // Hors ligne : le serveur l'apprendra à la prochaine comparaison.
        }

        return gardes;
    }

    /// <summary>Lance le logiciel reçu, à la demande de l'utilisateur seulement.</summary>
    public void Launch(string id)
    {
        var envoi = Exiger(id);
        string programme;

        if (envoi.Folder is null || envoi.Program is null)
        {
            throw new InvalidOperationException("Cet envoi n'a pas de programme à lancer.");
        }

        programme = GestionnaireJeux.SafePath(envoi.Folder, envoi.Program);

        if (!programme.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Programme refusé.");
        }

        if (!File.Exists(programme))
        {
            throw new FileNotFoundException("Le programme est introuvable. Retirez cet envoi, puis recevez-le de nouveau.");
        }

        var infos = new ProcessStartInfo(programme)
        {
            WorkingDirectory = Path.GetDirectoryName(programme),
            UseShellExecute = true,
        };

        Process.Start(infos)?.Dispose();
    }

    public void OpenFolder(string id)
    {
        var envoi = Exiger(id);

        if (envoi.Folder is null || !Directory.Exists(envoi.Folder))
        {
            throw new DirectoryNotFoundException("Le dossier de cet envoi est introuvable.");
        }

        Process.Start(new ProcessStartInfo(envoi.Folder) { UseShellExecute = true })?.Dispose();
    }

    public void Dispose()
    {
        _arret.Cancel();
    }
}
