using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>Installe, lance et supprime les jeux sur cette machine, une tâche à la fois.</summary>
public sealed partial class GestionnaireJeux : IDisposable
{
    const string SuffixePartiel = ".raxopart";

    sealed class LocalState
    {
        public Dictionary<string, ManifesteJeu> Games { get; set; } = [];
        public HashSet<string> Emulators { get; set; } = [];
        public Dictionary<string, string> Queue { get; set; } = [];

        // Répertoire de chaque jeu, émulateur et copie décompressée. Absent : dossier principal. Changer de répertoire
        // ne perd donc rien de ce qui est déjà installé.
        public Dictionary<string, string> GamePlaces { get; set; } = [];
        public Dictionary<string, string> EmulatorPlaces { get; set; } = [];
        public Dictionary<string, string> CachePlaces { get; set; } = [];

        // Jeux lancés depuis le dossier des émulateurs de ce PC : leurs fichiers ne sont jamais effacés.
        public HashSet<string> InPlace { get; set; } = [];
    }

    sealed class Job(string idJeu, string titre, string genre)
    {
        public readonly string GameId = idJeu;
        public readonly string Kind = genre;

        public string Title = titre;
        public string State = EtatsTache.Queued;
        public string Step = "En attente";

        public string? Error;

        public long Done;
        public long Total;

        public readonly CancellationTokenSource Cancel = new();
        public bool Active => State is EtatsTache.Queued or EtatsTache.Running;
        public InfosTache Info => new(GameId, Title, Kind, State, Step, Interlocked.Read(ref Done), Total, Error);
    }

    readonly ConnexionServeur _serveur;

    readonly string _racine;
    readonly string _fichierEtat;

    readonly LocalState _etat;
    readonly List<Job> _taches = [];
    readonly Lock _verrou = new();
    readonly SemaphoreSlim _signal = new(0);
    readonly CancellationTokenSource _arret = new();
    readonly Task _ouvrier;

    /// <summary>Pris pendant le passage d'un émulateur en mode portable : aucun jeu ne doit démarrer.</summary>
    readonly SemaphoreSlim _conversion = new(1);

    /// <summary>Déclenché (depuis un autre thread) quand une tâche change d'état.</summary>
    public event Action? Changed;

    volatile RepertoiresLocaux _repertoires;

    /// <summary>Répertoires des prochaines installations ; ce qui est déjà installé reste à sa place.</summary>
    public RepertoiresLocaux Folders
    {
        get => _repertoires;
        set => _repertoires = value;
    }

    public string Root => _racine;
    public SuiviParties Tracker { get; }

    /// <summary>Réglages des émulateurs sur ce PC.</summary>
    public ReglagesEmulateurs EmulatorSettings { get; init; } = new();

    public GestionnaireJeux(ConnexionServeur serveur, string racine)
        : this(serveur, new RepertoiresLocaux(racine)) { }

    public GestionnaireJeux(ConnexionServeur serveur, RepertoiresLocaux repertoires)
    {
        _serveur = serveur;
        _repertoires = repertoires;
        _racine = repertoires.Root;
        Directory.CreateDirectory(_racine);
        _fichierEtat = Path.Combine(_racine, "raxoshare.json");

        if (File.Exists(_fichierEtat))
        {
            _etat = JsonSerializer.Deserialize<LocalState>(File.ReadAllText(_fichierEtat)) ?? new();
        }
        else
        {
            _etat = new();
        }

        // Installations interrompues par un arrêt du PC : elles reprennent.
        foreach (var (id, titre) in _etat.Queue)
        {
            _taches.Add(new(id, titre, TypesCommande.Install));
            _signal.Release();
        }

        Tracker = new(_racine, () => _repertoires.For(RepertoiresLocaux.Captures));
        Tracker.Changed += () => Changed?.Invoke();
        _ouvrier = Task.Run(TravaillerAsync);
    }

    void Enregistrer()
    {
        File.WriteAllText(_fichierEtat + ".tmp", JsonSerializer.Serialize(_etat));
        File.Move(_fichierEtat + ".tmp", _fichierEtat, true);
    }

    public EtatAppareil State()
    {
        lock (_verrou)
        {
            return new(
                RepertoiresLocaux.Space(_repertoires.For(RepertoiresLocaux.Games)).Free,
                [.. _etat.Games.Keys.Order()],
                [.. _taches.Select(tache => tache.Info)],
                Tracker.PlayingId
            );
        }
    }

    /// <summary>Jeux installés ici, disponibles même quand le serveur est éteint.</summary>
    public List<InfosJeu> InstalledGames()
    {
        lock (_verrou)
        {
            return [.. _etat.Games.Values.Select(jeu => jeu.Game)];
        }
    }

    public bool IsInstalled(string id)
    {
        lock (_verrou)
        {
            return _etat.Games.ContainsKey(id);
        }
    }

    /// <summary>Nom du fichier principal d'un jeu installé, sans extension : LEDBlinky l'attend.</summary>
    public string? RomName(string id)
    {
        lock (_verrou)
        {
            return _etat.Games.GetValueOrDefault(id) is { } jeu ? Path.GetFileNameWithoutExtension(jeu.MainFile) : null;
        }
    }

    public InfosTache? ActiveJob(string id)
    {
        lock (_verrou)
        {
            return _taches.FirstOrDefault(tache => tache.GameId == id && tache.Active)?.Info;
        }
    }

    /// <summary>
    /// Convertit un chemin reçu du serveur en chemin local, en refusant toute sortie du dossier des jeux.
    /// </summary>
    public static string SafePath(string racine, string relatif)
    {
        var parties = relatif.Split('/');

        if (
            parties.Any(partie =>
                partie is "" or "." or ".."
                || partie.IndexOfAny(['\\', ':']) >= 0
                || partie.EndsWith('.')
                || partie.EndsWith(' ')
            )
        )
        {
            throw new InvalidDataException($"Chemin refusé : {relatif}");
        }

        return Path.Combine([racine, .. parties]);
    }

    /// <summary>
    /// Dans un répertoire choisi par l'utilisateur, le premier dossier du chemin (Emulateurs, Jeux) est inutile.
    /// </summary>
    string CheminLocal(string? place, string relatif)
    {
        var chemin = SafePath(_racine, relatif);
        return place is null ? chemin : SafePath(place, relatif[(relatif.IndexOf('/') + 1)..]);
    }

    string? PlaceDuJeu(string id)
    {
        lock (_verrou)
        {
            return _etat.GamePlaces.GetValueOrDefault(id);
        }
    }

    string? PlaceEmulateur(string id)
    {
        lock (_verrou)
        {
            return _etat.EmulatorPlaces.GetValueOrDefault(id);
        }
    }

    static void DefinirPlace(Dictionary<string, string> places, string id, string? place)
    {
        if (place is null)
        {
            places.Remove(id);
        }
        else
        {
            places[id] = place;
        }
    }

    /// <summary>
    /// Disque débranché ou partage réseau coupé : le dire, plutôt que croire les fichiers effacés.
    /// </summary>
    static void VerifierPlace(string? place)
    {
        if (place is not null && !Directory.Exists(Path.GetPathRoot(place)))
        {
            throw new IOException($"« {place} » est inaccessible. Vérifiez que le disque est branché.");
        }
    }

    public void Install(string id, string titre) => MettreEnFile(id, titre, TypesCommande.Install);

    public void Uninstall(string id)
    {
        string? titre;

        lock (_verrou)
        {
            titre = _etat.Games.GetValueOrDefault(id)?.Game.Title;
        }

        if (titre is not null)
        {
            MettreEnFile(id, titre, TypesCommande.Uninstall);
        }
    }

    void MettreEnFile(string id, string titre, string genre)
    {
        lock (_verrou)
        {
            if (_taches.Any(tache => tache.GameId == id && tache.Active))
            {
                return;
            }

            _taches.RemoveAll(tache => tache.GameId == id);

            while (_taches.Count >= 20 && _taches.FirstOrDefault(tache => !tache.Active) is { } ancien)
            {
                _taches.Remove(ancien);
            }

            _taches.Add(new(id, titre, genre));

            if (genre == TypesCommande.Install)
            {
                _etat.Queue[id] = titre;

                // Un jeu déjà installé est réparé là où il se trouve.
                if (!_etat.Games.ContainsKey(id))
                {
                    DefinirPlace(_etat.GamePlaces, id, _repertoires.Custom(RepertoiresLocaux.Games));
                }

                Enregistrer();
            }
        }

        _signal.Release();
        Changed?.Invoke();
    }

    public void Cancel(string id)
    {
        lock (_verrou)
        {
            foreach (var tache in _taches.Where(tacheCourante => tacheCourante.GameId == id && tacheCourante.Active))
            {
                tache.Cancel.Cancel();
            }
        }

        Changed?.Invoke();
    }

    async Task TravaillerAsync()
    {
        while (true)
        {
            try
            {
                await _signal.WaitAsync(_arret.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            Job? tache;

            lock (_verrou)
            {
                tache = _taches.FirstOrDefault(tacheCourante => tacheCourante.State == EtatsTache.Queued);

                if (tache is null)
                {
                    continue;
                }

                tache.State = EtatsTache.Running;
                tache.Step = "Préparation";
            }

            Changed?.Invoke();
            using var annulation = CancellationTokenSource.CreateLinkedTokenSource(tache.Cancel.Token, _arret.Token);

            try
            {
                annulation.Token.ThrowIfCancellationRequested();

                if (tache.Kind == TypesCommande.Install)
                {
                    await InstallerAsync(tache, annulation.Token);
                }
                else
                {
                    Retirer(tache);
                }

                Terminer(tache, EtatsTache.Done, "Terminé", null);
            }
            catch (OperationCanceledException) when (_arret.IsCancellationRequested)
            {
                return;
            }
            catch (OperationCanceledException)
            {
                Terminer(tache, EtatsTache.Cancelled, "Annulé", null);
            }
            catch (Exception erreur)
            {
                Terminer(tache, EtatsTache.Failed, "Échec", erreur.Message);
            }
        }
    }

    void Terminer(Job tache, string etat, string etape, string? erreur)
    {
        lock (_verrou)
        {
            tache.State = etat;
            tache.Step = etape;
            tache.Error = erreur;

            if (_etat.Queue.Remove(tache.GameId))
            {
                Enregistrer();
            }
        }

        Changed?.Invoke();
    }

    async Task InstallerAsync(Job tache, CancellationToken annulation)
    {
        var jeu = await _serveur.GameAsync(tache.GameId, annulation);
        tache.Title = jeu.Game.Title;

        if (IsInPlace(tache.GameId))
        {
            if (EstSurPlace(jeu, PlaceDuJeu(tache.GameId)!))
            {
                return;
            }

            // Fichiers effacés ou changés depuis : le jeu est copié à part, comme les autres.
            Oublier(tache.GameId);

            lock (_verrou)
            {
                DefinirPlace(_etat.GamePlaces, tache.GameId, _repertoires.Custom(RepertoiresLocaux.Games));
            }
        }

        if (jeu.Launch is { EmulatorId: not "" } lancement)
        {
            bool present;

            lock (_verrou)
            {
                present =
                    _etat.Emulators.Contains(lancement.EmulatorId)
                    && File.Exists(CheminLocal(PlaceEmulateur(lancement.EmulatorId), lancement.Exe));
            }

            if (!present)
            {
                var place = _repertoires.Custom(RepertoiresLocaux.Emulators);
                var emulateur = await _serveur.EmulatorAsync(lancement.EmulatorId, annulation);

                // On ne remplace jamais un fichier existant : réglages et sauvegardes locaux sont conservés.
                await CopierAsync(
                    tache,
                    $"Copie de {emulateur.Emulator.Title}",
                    place,
                    emulateur.Files,
                    garderExistants: true,
                    annulation
                );

                lock (_verrou)
                {
                    _etat.Emulators.Add(lancement.EmulatorId);
                    DefinirPlace(_etat.EmulatorPlaces, lancement.EmulatorId, place);
                    Enregistrer();
                }
            }

            await Task.Run(() => RendrePortable(lancement), annulation);
            await PoserReglagesAsync(tache, lancement, annulation);
        }

        await CopierAsync(
            tache,
            "Copie du jeu",
            PlaceDuJeu(tache.GameId),
            jeu.Files,
            garderExistants: false,
            annulation
        );

        lock (_verrou)
        {
            _etat.Games[tache.GameId] = jeu;
            Enregistrer();
        }
    }

    // ---------- réglages des émulateurs ----------
    /// <summary>Passe en mode portable les émulateurs déjà installés par le launcher. À appeler au démarrage.</summary>
    public Task MakeEmulatorsPortableAsync()
    {
        List<ParametresLancement> lancements;

        lock (_verrou)
        {
            lancements = _etat
                .Games.Values.Select(jeu => jeu.Launch)
                .OfType<ParametresLancement>()
                .Where(lancement => _etat.Emulators.Contains(lancement.EmulatorId))
                .DistinctBy(lancement => lancement.EmulatorId)
                .ToList();
        }

        return Task.Run(() =>
        {
            foreach (var lancement in lancements)
            {
                RendrePortable(lancement);
            }
        });
    }

    void RendrePortable(ParametresLancement lancement)
    {
        if (!ReglagesEmulateurs.IsKnown(lancement.Exe))
        {
            return;
        }

        _conversion.Wait();

        try
        {
            var executable = CheminLocal(PlaceEmulateur(lancement.EmulatorId), lancement.Exe);
            EmulatorSettings.MakePortable(lancement.Exe, executable);
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            // Émulateur ouvert, dossier protégé ou disque plein : il garde ses réglages dans le profil Windows. Nouvel
            // essai au prochain démarrage.
        }
        finally
        {
            _conversion.Release();
        }
    }

    /// <summary>
    /// Pose les réglages partagés, si l'émulateur n'a jamais été réglé sur ce PC, puis les BIOS qui manquent.
    /// </summary>
    async Task PoserReglagesAsync(Job tache, ParametresLancement lancement, CancellationToken annulation)
    {
        if (
            !ReglagesEmulateurs.IsKnown(lancement.Exe)
            || await _serveur.EmulatorSettingsAsync(lancement.EmulatorId, annulation) is not { } reglages
        )
        {
            return;
        }

        tache.Step = "Réglages de l'émulateur";
        var executable = CheminLocal(PlaceEmulateur(lancement.EmulatorId), lancement.Exe);

        try
        {
            EmulatorSettings.Write(lancement.Exe, executable, reglages.Files, remplacer: false);
            await PoserBiosAsync(lancement.EmulatorId, lancement.Exe, executable, reglages.Bios, annulation);
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            // Dossier protégé par Windows : le jeu s'installe quand même, avec les réglages d'origine de l'émulateur.
        }
    }

    /// <summary>Télécharge les BIOS partagés absents de ce PC, même si l'émulateur y est déjà réglé.</summary>
    async Task PoserBiosAsync(
        string idEmulateur,
        string programme,
        string executable,
        List<BiosPartage>? partages,
        CancellationToken annulation
    )
    {
        foreach (var bios in EmulatorSettings.MissingBios(programme, executable, partages))
        {
            var contenu = await _serveur.EmulatorBiosAsync(idEmulateur, bios.Bios.Sha256, annulation);
            ReglagesEmulateurs.WriteBios(bios, contenu);
        }
    }

    /// <summary>Programme de l'émulateur sur ce PC, ou null s'il n'a pas été installé par le launcher.</summary>
    string? ProgrammeInstalle(InfosEmulateur emulateur)
    {
        lock (_verrou)
        {
            if (emulateur.Program is null || !_etat.Emulators.Contains(emulateur.Id))
            {
                return null;
            }
        }

        var chemin = CheminLocal(PlaceEmulateur(emulateur.Id), emulateur.Program);
        return File.Exists(chemin) ? chemin : null;
    }

    public bool IsEmulatorInstalled(InfosEmulateur emulateur) => ProgrammeInstalle(emulateur) is not null;

    /// <summary>Réglages de cet émulateur sur ce PC, prêts à être envoyés.</summary>
    public List<FichierReglages> ReadSettings(InfosEmulateur emulateur) =>
        EmulatorSettings.Read(emulateur.Program ?? "", ProgrammeInstalle(emulateur));

    /// <summary>BIOS de cet émulateur sur ce PC, à envoyer avec ses réglages.</summary>
    public List<BiosLocal> ReadBios(InfosEmulateur emulateur) =>
        EmulatorSettings.ReadBios(emulateur.Program ?? "", ProgrammeInstalle(emulateur));

    /// <summary>Remplace les réglages de ce PC par ceux du serveur, à la demande de l'utilisateur.</summary>
    public async Task TakeSettingsAsync(InfosEmulateur emulateur, CancellationToken annulation = default)
    {
        if (ProgrammeInstalle(emulateur) is not { } executable)
        {
            throw new InvalidOperationException("Installez d'abord un jeu de cet émulateur.");
        }

        if (Tracker.PlayingId is not null)
        {
            throw new InvalidOperationException("Quittez d'abord le jeu en cours.");
        }

        var reglages =
            await _serveur.EmulatorSettingsAsync(emulateur.Id, annulation)
            ?? throw new InvalidOperationException("Ces réglages ne sont plus partagés.");

        await Task.Run(
            () => EmulatorSettings.Write(emulateur.Program!, executable, reglages.Files, remplacer: true),
            annulation
        );

        await PoserBiosAsync(emulateur.Id, emulateur.Program!, executable, reglages.Bios, annulation);
    }

    async Task CopierAsync(
        Job tache,
        string etape,
        string? place,
        List<FichierJeu> fichiers,
        bool garderExistants,
        CancellationToken annulation
    )
    {
        VerifierPlace(place);

        var aFaire = fichiers
            .Where(fichier =>
            {
                var local = new FileInfo(CheminLocal(place, fichier.Path));

                return !local.Exists
                    || !(
                        garderExistants
                        || (
                            local.Length == fichier.Size
                            && Math.Abs(
                                new DateTimeOffset(local.LastWriteTimeUtc).ToUnixTimeMilliseconds() - fichier.Mtime
                            ) < 2000
                        )
                    );
            })
            .ToList();

        tache.Step = etape;
        tache.Done = 0;
        tache.Total = aFaire.Sum(fichier => fichier.Size);
        Changed?.Invoke();
        var libre = RepertoiresLocaux.Space(place ?? _racine).Free;

        if (tache.Total > libre)
        {
            throw new IOException(
                $"Espace disque insuffisant : {tache.Total / 1e9:0.0} Go nécessaires, {libre / 1e9:0.0} Go libres."
            );
        }

        // Plusieurs fichiers à la fois : les émulateurs contiennent des milliers de petits fichiers.
        await Parallel.ForEachAsync(
            aFaire,
            new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = annulation },
            async (fichier, jeton) => await TelechargerAsync(tache, CheminLocal(place, fichier.Path), fichier, jeton)
        );
    }

    async Task TelechargerAsync(Job tache, string destination, FichierJeu fichier, CancellationToken annulation)
    {
        // La date du fichier source fait partie du nom : un fichier modifié entre-temps repart de zéro.
        var partie = $"{destination}.{fichier.Mtime:x}{SuffixePartiel}";
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        long compte = 0;

        for (var essai = 1; ; essai++)
        {
            Interlocked.Add(ref tache.Done, -compte);
            compte = 0;

            try
            {
                var decalage = File.Exists(partie) ? new FileInfo(partie).Length : 0;

                if (decalage > fichier.Size)
                {
                    File.Delete(partie);
                    decalage = 0;
                }

                if (decalage < fichier.Size || fichier.Size == 0)
                {
                    var (reponse, repris) = await _serveur.OpenFileAsync(fichier.Path, decalage, annulation);

                    using (reponse)
                    {
                        if (!repris)
                        {
                            decalage = 0;
                        }

                        await using var entree = await reponse.Content.ReadAsStreamAsync(annulation);

                        await using var sortie = new FileStream(
                            partie,
                            repris ? FileMode.Append : FileMode.Create,
                            FileAccess.Write,
                            FileShare.None,
                            1
                        );

                        Interlocked.Add(ref tache.Done, decalage);
                        compte = decalage;
                        var tampon = new byte[1 << 20];

                        while (true)
                        {
                            using var attente = CancellationTokenSource.CreateLinkedTokenSource(annulation);
                            attente.CancelAfter(TimeSpan.FromSeconds(30));
                            int lus;

                            try
                            {
                                lus = await entree.ReadAsync(tampon, attente.Token);
                            }
                            catch (OperationCanceledException) when (!annulation.IsCancellationRequested)
                            {
                                throw new HttpRequestException("Le transfert ne progresse plus.");
                            }

                            if (lus == 0)
                            {
                                break;
                            }

                            await sortie.WriteAsync(tampon.AsMemory(0, lus), annulation);
                            Interlocked.Add(ref tache.Done, lus);
                            compte += lus;
                        }
                    }
                }

                if (new FileInfo(partie).Length != fichier.Size)
                {
                    throw new HttpRequestException($"Transfert incomplet : {fichier.Path}");
                }

                File.Move(partie, destination, true);

                File.SetLastWriteTimeUtc(
                    destination,
                    DateTimeOffset.FromUnixTimeMilliseconds(fichier.Mtime).UtcDateTime
                );

                return;
            }
            // Coupure réseau : nouvel essai, en reprenant où le transfert s'est arrêté.
            catch (Exception erreur)
                when (essai < 6 && erreur is HttpRequestException or HttpIOException
                    || essai < 6 && erreur is IOException { InnerException: System.Net.Sockets.SocketException }
                )
            {
                await Task.Delay(TimeSpan.FromSeconds(2 * essai), annulation);
            }
        }
    }

    string DossierCache(string id)
    {
        lock (_verrou)
        {
            var place = _etat.CachePlaces.GetValueOrDefault(id)
                ?? new RepertoiresLocaux(_racine).For(RepertoiresLocaux.Cache);

            return Path.Combine(place, Path.GetFileName(id));
        }
    }

    void Retirer(Job tache)
    {
        ManifesteJeu jeu;
        HashSet<string> partages;
        var place = PlaceDuJeu(tache.GameId);

        if (IsInPlace(tache.GameId))
        {
            throw new IOException($"Ce jeu est l'original, rangé dans « {place} ». Supprimez son fichier pour le retirer.");
        }

        lock (_verrou)
        {
            if (!_etat.Games.TryGetValue(tache.GameId, out jeu!))
            {
                return;
            }

            partages =
            [
                .. _etat
                    .Games.Where(paire => paire.Key != tache.GameId)
                    .SelectMany(paire =>
                        paire.Value.Files.Select(fichier => CheminLocal(PlaceDuJeu(paire.Key), fichier.Path))
                    ),
            ];
        }

        if (Tracker.PlayingId == tache.GameId)
        {
            throw new IOException("Quittez le jeu avant de le désinstaller.");
        }

        tache.Step = "Suppression";

        var sommet = place ?? _racine;

        var chemins = jeu
            .Files.Select(fichier => CheminLocal(place, fichier.Path))
            .Where(cheminCourant => !partages.Contains(cheminCourant));

        foreach (var chemin in chemins)
        {
            if (File.Exists(chemin))
            {
                File.Delete(chemin);
            }

            // Supprime les dossiers devenus vides, sans remonter au-delà du dossier des jeux.
            for (
                var dossier = Path.GetDirectoryName(chemin)!;
                dossier.Length > sommet.Length
                    && Directory.Exists(dossier)
                    && !Directory.EnumerateFileSystemEntries(dossier).Any();
                dossier = Path.GetDirectoryName(dossier)!
            )
            {
                Directory.Delete(dossier);
            }
        }

        if (Directory.Exists(DossierCache(tache.GameId)))
        {
            Directory.Delete(DossierCache(tache.GameId), true);
        }

        lock (_verrou)
        {
            _etat.Games.Remove(tache.GameId);
            _etat.GamePlaces.Remove(tache.GameId);
            _etat.CachePlaces.Remove(tache.GameId);
            Enregistrer();
        }
    }

    /// <summary>
    /// Prépare le démarrage de l'émulateur avec le jeu (décompresse l'archive si l'émulateur le demande).
    /// </summary>
    public ProcessStartInfo Prepare(string id)
    {
        ManifesteJeu? jeu;

        lock (_verrou)
        {
            jeu = _etat.Games.GetValueOrDefault(id);
        }

        if (jeu is null)
        {
            throw new InvalidOperationException("Ce jeu n'est pas installé.");
        }

        if (jeu.Launch is not { } lancement)
        {
            throw new InvalidOperationException("Aucun émulateur n'est associé à ce jeu.");
        }

        VerifierPlace(PlaceDuJeu(id));
        var fichier = CheminLocal(PlaceDuJeu(id), jeu.MainFile);

        if (lancement.EmulatorId == "")
        {
            // Jeu Windows : son programme est lancé directement, depuis son propre dossier.
            if (!fichier.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Programme refusé.");
            }

            if (!File.Exists(fichier))
            {
                throw new FileNotFoundException("Le programme du jeu est introuvable. Réinstallez le jeu.");
            }

            return new(fichier) { WorkingDirectory = Path.GetDirectoryName(fichier), UseShellExecute = false };
        }

        var placeEmulateur = PlaceEmulateurDuJeu(id, lancement);
        VerifierPlace(placeEmulateur);

        if (lancement.AutoExtract && fichier.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            var cache = DossierCache(id);

            if (!Directory.Exists(cache))
            {
                lock (_verrou)
                {
                    DefinirPlace(_etat.CachePlaces, id, _repertoires.Custom(RepertoiresLocaux.Cache));
                    Enregistrer();
                }

                cache = DossierCache(id);
                var temporaire = cache + ".tmp";

                if (Directory.Exists(temporaire))
                {
                    Directory.Delete(temporaire, true);
                }

                ZipFile.ExtractToDirectory(fichier, temporaire);

                if (Directory.Exists(cache))
                {
                    Directory.Delete(cache, true);
                }

                Directory.Move(temporaire, cache);
            }

            fichier = new DirectoryInfo(cache)
                .EnumerateFiles("*", SearchOption.AllDirectories)
                .MaxBy(fichierCourant => fichierCourant.Length)
                ?.FullName
                ?? throw new InvalidDataException("L'archive du jeu est vide.");
        }

        var executable = CheminLocal(placeEmulateur, lancement.Exe);

        if (!File.Exists(executable))
        {
            throw new FileNotFoundException("L'émulateur est introuvable. Réinstallez le jeu.");
        }

        var arguments = $"\"{fichier}\"";

        if (Path.GetFileName(executable).Equals("mame.exe", StringComparison.OrdinalIgnoreCase))
        {
            // MAME attend le nom du jeu, et le dossier où chercher ses fichiers, son parent et son BIOS.
            var dossierRoms = Path.GetDirectoryName(fichier);
            var ensemble = Path.GetFileNameWithoutExtension(fichier);
            arguments = $"-rompath \"{dossierRoms}\" \"{ensemble}\"";
        }

        return new(executable, $"{lancement.Arguments} {arguments}".Trim())
        {
            WorkingDirectory = Path.GetDirectoryName(executable),
            UseShellExecute = false,
        };
    }

    public void Launch(string id)
    {
        if (!_conversion.Wait(TimeSpan.Zero))
        {
            throw new InvalidOperationException(
                "Les réglages d'un émulateur sont en cours de copie. Réessayez dans un instant."
            );
        }

        try
        {
            Demarrer(id);
        }
        finally
        {
            _conversion.Release();
        }
    }

    void Demarrer(string id)
    {
        var infos = Prepare(id);
        string titre;

        lock (_verrou)
        {
            titre = _etat.Games[id].Game.Title;
        }

        try
        {
            Tracker.Start(infos, id, titre);
        }
        catch (System.ComponentModel.Win32Exception erreur) when (erreur.NativeErrorCode == 740)
        {
            // Le jeu demande les droits d'administrateur : seul Windows peut poser la question.
            infos.UseShellExecute = true;
            Tracker.Start(infos, id, titre);
        }
    }

    public void Dispose()
    {
        _arret.Cancel();
        Tracker.Dispose();

        try
        {
            _ouvrier.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException) { }
    }
}
