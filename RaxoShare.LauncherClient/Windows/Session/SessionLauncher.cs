using Avalonia.Media.Imaging;
using Avalonia.Threading;
using RaxoShare.Commun;
using RaxoShare.Network.Client;
using RaxoShare.Network.Client.ImportRomStation;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Session ouverte : connexion, jeux, données affichées. Les événements arrivent sur le thread de l'interface.
/// </summary>
public sealed class SessionLauncher : IDisposable
{
    readonly Dictionary<string, Task<Bitmap?>> _images = [];
    readonly Queue<string> _grandes = [];
    readonly SemaphoreSlim _accesImages = new(6);
    readonly DispatcherTimer _minuterie = new() { Interval = TimeSpan.FromSeconds(1) };
    FonctionsWindows.CaptureKey? _toucheCapture;
    int _tic;
    bool _chargement;
    bool _reperage;
    bool _premiereLectureFinie;
    bool _vitrineDemandee;

    public ReglagesLauncher Settings { get; private set; }
    public ConnexionServeur Server { get; }
    public GestionnaireJeux Games { get; }
    public AgentDistant Agent { get; }
    public LanceurEmulateurs Tools { get; }
    public PartageReglages Sharing { get; }
    public GestionnaireEnvoisRecus Deployments { get; }
    public LedBlinky Led { get; }

    /// <summary>
    /// Boutiques liées sur ce PC. Commun à toutes les sessions : ces comptes ne dépendent ni du serveur ni du compte RaxoShare.
    /// </summary>
    public static GestionnaireBibliotheques Libraries { get; } =
        new(Path.Combine(Program.DataDir, "bibliotheques.dat"), Path.Combine(Program.DataDir, "bibliotheques"));

    /// <summary>
    /// Import des jeux RomStation de ce PC, ou null s'il n'a pas les scripts d'import. Commun à toutes les sessions : un
    /// rangement continue après un changement d'utilisateur.
    /// </summary>
    public static AtelierImport? ImportRomStation { get; } = AtelierImport.Trouver();

    public InfosServeur? Info { get; private set; }
    public ProfilConnecte? Me { get; private set; }
    public Catalogue? Catalog { get; private set; }
    public Communaute? Community { get; private set; }

    /// <summary>Accueil et Store composés dans le backoffice ; null tant que le serveur ne les a pas envoyés.</summary>
    public VitrineAffichee? Vitrine { get; private set; }
    readonly CancellationTokenSource _arret = new();

    /// <summary>Augmente quand le profil doit être relu.</summary>
    public int ProfileVersion { get; private set; }

    public event Action? Changed;
    public event Action<string>? Notice;
    public event Action? Revoked;

    /// <summary>Le serveur a changé le plein écran : à appliquer à la fenêtre.</summary>
    public event Action<bool>? FullscreenChanged;

    /// <summary>Quelque chose de neuf à annoncer, et que l'utilisateur n'a pas refusé dans les réglages.</summary>
    public event Action<Nouveaute>? Arrived;

    VeilleNouveautes? _veille;
    Catalogue? _catalogueVu;
    VitrineAffichee? _vitrineVue;
    readonly Dictionary<string, string> _tachesVues = [];

    public SessionLauncher(ReglagesLauncher reglages)
    {
        Settings = reglages;
        Server = new(new Uri(reglages.Server), reglages.Fingerprint, reglages.Token);
        Games = new(Server, reglages.Paths);
        _ = Games.MakeEmulatorsPortableAsync();
        Agent = new(Server, Games);
        Tools = new(Server, reglages.Folder);
        Sharing = new(Server, Games, Path.Combine(Program.DataDir, "reglages-envoyes.json"));

        Led = new(Path.Combine(Program.DataDir, "ledblinky.json"), message =>
            SurFilPrincipal(() => Notice?.Invoke(message))
        );

        Deployments = new(Server, Games, Path.Combine(Program.DataDir, "envois.json"))
        {
            AcceptAll = () => Settings.AcceptDeployments,
            ApplySettings = reglagesRecus =>
                Dispatcher.UIThread.InvokeAsync(() => AppliquerReglagesAsync(reglagesRecus)),
        };

        Deployments.Changed += () => SurFilPrincipal(() => Changed?.Invoke());
        Deployments.Arrived += envoi => SurFilPrincipal(() => AnnoncerEnvoi(envoi));
        Agent.DeploymentAnnounced += () => SurFilPrincipal(RecevoirEnvois);

        Games.Changed += () =>
            SurFilPrincipal(() =>
            {
                ActualiserToucheCapture();
                ActualiserLed();
                AnnoncerInstallations();
                Changed?.Invoke();
            });

        Agent.OnlineChanged += () =>
            SurFilPrincipal(() =>
            {
                _tic = 0;
                Changed?.Invoke();
            });

        Agent.Failed += message => SurFilPrincipal(() => Notice?.Invoke(message));
        Agent.SessionsSent += () => SurFilPrincipal(ProfileChanged);
        Agent.Revoked += () => SurFilPrincipal(() => Revoked?.Invoke());

        _minuterie.Tick += async (_, _) =>
        {
            if (_tic++ % 10 == 0)
            {
                await RefreshAsync();
            }

            Changed?.Invoke();
        };

        Agent.Start();
        _minuterie.Start();
        SurveillerVitrine();
    }

    /// <summary>Garde une demande ouverte : ce qui est publié dans le backoffice s'affiche aussitôt.</summary>
    async void SurveillerVitrine()
    {
        while (!_arret.IsCancellationRequested)
        {
            try
            {
                if (!Online)
                {
                    await Task.Delay(500, _arret.Token);
                    continue;
                }

                var vitrine = await Server.VitrineAsync(Vitrine?.Version, _arret.Token);

                if (vitrine is null || _arret.IsCancellationRequested)
                {
                    _vitrineDemandee = true;
                    continue;
                }

                Vitrine = vitrine;
                _vitrineDemandee = true;
                Changed?.Invoke();
            }
            catch (OperationCanceledException) when (_arret.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                _vitrineDemandee = true;

                // Serveur trop ancien, ou coupure : les pages d'origine ou les dernières reçues restent affichées.
                try
                {
                    await Task.Delay(5000, _arret.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    static void SurFilPrincipal(Action action) => Dispatcher.UIThread.Post(action);

    public bool Online => Agent.Online;

    public string OfflineText =>
        Agent.Connecting ? "Connexion au serveur…" : "Serveur injoignable. Vos jeux installés restent disponibles.";

    // ---------- premier chargement ----------
    /// <summary>Le premier échange a échoué, ou la connexion est perdue.</summary>
    public bool Unreachable => !Agent.Connecting && !Online;

    /// <summary>Vrai tant que le serveur n'a pas répondu une première fois à toutes les demandes du bureau.</summary>
    public bool Loading => !Unreachable && !(_premiereLectureFinie && _vitrineDemandee);

    /// <summary>Part des premières données déjà reçues, de 0 à 1.</summary>
    public double LoadingProgress
    {
        get
        {
            bool[] etapes = [Online, Community is not null, Me is not null, Catalog is not null, _vitrineDemandee];

            if (!Loading)
            {
                return 1;
            }

            return (double)etapes.Count(etape => etape) / etapes.Length;
        }
    }

    /// <summary>Ce que le launcher attend pendant le premier chargement.</summary>
    public string LoadingStep
    {
        get
        {
            if (!Loading)
            {
                return "C'est prêt";
            }

            if (!Online)
            {
                return "Connexion au serveur…";
            }

            if (Me is null)
            {
                return "Votre profil…";
            }

            if (Catalog is null)
            {
                return "Le catalogue des jeux…";
            }

            return "La page d'accueil…";
        }
    }

    public bool CanInstall => Me?.CanInstall == true;

    public void ProfileChanged()
    {
        ProfileVersion++;
        _tic = 0;
    }

    public void Notify(string message) => Notice?.Invoke(message);

    public bool UpdateAvailable =>
        Info is { HasInstaller: true } infos
        && Version.TryParse(infos.LauncherVersion, out var numero)
        && numero > new Version(typeof(SessionLauncher).Assembly.GetName().Version!.ToString(3));

    string? _versionReportee;

    /// <summary>Bandeau en haut de l'écran : affiché jusqu'à « Plus tard », puis au prochain démarrage.</summary>
    public bool ShowUpdateBanner => Online && UpdateAvailable && _versionReportee != Info!.LauncherVersion;

    public void PostponeUpdate()
    {
        _versionReportee = Info?.LauncherVersion;
        Changed?.Invoke();
    }

    /// <summary>Rien ne serait interrompu : ni partie, ni installation.</summary>
    public bool Idle =>
        Games.Tracker.PlayingId is null
        && !Games.State().Jobs.Any(tache => tache.State is EtatsTache.Queued or EtatsTache.Running);

    /// <summary>Une nouvelle version peut être installée sans rien demander, si la fenêtre est fermée.</summary>
    public event Action? AutoUpdateReady;

    void ProposerMiseAJour()
    {
        if (UpdateAvailable && Settings.AutoUpdate && Settings.AutoUpdateTried != Info!.LauncherVersion && Idle)
        {
            AutoUpdateReady?.Invoke();
        }
    }

    /// <summary>
    /// Tous les jeux connus : ceux du serveur, plus ceux installés ici même s'ils en ont été retirés.
    /// </summary>
    public List<InfosJeu> AllGames
    {
        get
        {
            var identifiants = Catalog?.Games.Select(jeu => jeu.Id).ToHashSet() ?? [];
            return [.. Catalog?.Games ?? [], .. Games.InstalledGames().Where(jeu => !identifiants.Contains(jeu.Id))];
        }
    }

    public InfosJeu? Game(string? id) => AllGames.FirstOrDefault(jeu => jeu.Id == id);

    public async Task RefreshAsync()
    {
        if (_chargement || !Online)
        {
            return;
        }

        _chargement = true;
        var tic = _tic; // il avance pendant les échanges

        try
        {
            Community = await Server.CommunityAsync();
            var demandes = _changementsTheme;
            var moi = await Server.MeAsync();
            // Réponse partie avant un changement de thème : elle porte encore l'ancien.
            Me = demandes == _changementsTheme ? moi : moi with { Theme = Me?.Theme };

            // Le catalogue change rarement : une fois par minute suffit.
            if (Catalog is null || tic % 60 == 1)
            {
                Info = await Server.InfoAsync();
                var catalogue = await Server.CatalogAsync();

                if (Catalog is null || !Catalog.Games.SequenceEqual(catalogue.Games))
                {
                    Catalog = catalogue;
                }

                RepererJeuxSurPlace(Catalog.Games);
            }

            await ChercherNouveautesAsync(tic);

            if (tic % 60 == 1)
            {
                RecevoirEnvois();
                ProposerMiseAJour();
                await EnvoyerReglagesAsync();
            }
        }
        catch (Exception)
        {
            // l'état « hors ligne » est géré par l'agent ; nouvel essai au prochain passage
        }

        _chargement = false;
        _premiereLectureFinie = true;
        Changed?.Invoke();
    }

    /// <summary>
    /// Les jeux importés sont déjà dans le dossier des émulateurs de ce PC : ils comptent comme installés. Sans attendre
    /// la fin, pour ne pas retarder les pages.
    /// </summary>
    async void RepererJeuxSurPlace(IEnumerable<InfosJeu> jeux)
    {
        if (_reperage || ImportRomStation is not { } atelier)
        {
            return;
        }

        _reperage = true;

        try
        {
            await Games.FindInPlaceAsync(jeux, atelier.Dossiers.Emulateurs, _arret.Token);
        }
        catch (Exception)
        {
            // Coupure du serveur ou dossier inaccessible : nouvel essai à la prochaine lecture du catalogue.
        }

        _reperage = false;
    }

    /// <summary>Envoie les réglages d'émulateurs modifiés sur ce PC, si l'administrateur l'a demandé.</summary>
    async Task EnvoyerReglagesAsync()
    {
        if (!Settings.ShareEmulators || !Roles.AtLeast(Me?.Role, Roles.Admin) || Catalog is not { } catalogue)
        {
            return;
        }

        var envoyes = await Sharing.SynchronizeAsync(catalogue.Emulators, _arret.Token);

        if (envoyes.Count > 0)
        {
            Notify("Réglages envoyés au serveur : " + string.Join(", ", envoyes.Select(emulateur => emulateur.Title)));
        }
    }

    // ---------- envois du backoffice ----------
    /// <summary>Sans attendre la fin : un gros logiciel ne doit pas bloquer l'actualisation des pages.</summary>
    async void RecevoirEnvois()
    {
        try
        {
            await Deployments.SynchronizeAsync(_arret.Token);
        }
        catch (Exception)
        {
            // Hors ligne, serveur trop ancien ou disque plein : nouvel essai au prochain passage.
        }
    }

    async Task AppliquerReglagesAsync(ReglagesEnvoi reglages)
    {
        var suivants = Settings with
        {
            Sound = reglages.Sound ?? Settings.Sound,
            Fullscreen = reglages.Fullscreen ?? Settings.Fullscreen,
            AutoUpdate = reglages.AutoUpdate ?? Settings.AutoUpdate,
        };

        Save(suivants);

        if (reglages.Fullscreen is { } pleinEcran)
        {
            FullscreenChanged?.Invoke(pleinEcran);
        }

        if (reglages.Theme is { } theme)
        {
            Me ??= await Server.MeAsync();
            await SetThemeAsync(theme);
        }
    }

    void AnnoncerEnvoi(EnvoiLocal envoi)
    {
        var texte = "Reçu du serveur.";
        var echec = envoi.State == EtatsEnvoi.Failed;

        if (echec)
        {
            texte = "La réception a échoué. " + envoi.Error;
        }
        else if (envoi.State == EtatsEnvoi.Waiting)
        {
            texte = "Le serveur vous propose cet envoi : à vous de l'accepter.";
        }
        else if (envoi.Kind == TypesEnvoi.Software)
        {
            texte = "Ce logiciel est prêt. Lancez-le depuis « Reçus du serveur ».";
        }
        else if (envoi.Kind == TypesEnvoi.Settings)
        {
            texte = "Les réglages envoyés par le serveur sont appliqués.";
        }

        Annoncer([new(TypesNouveaute.Deployment, envoi.Title, texte, envoi.Id, Failed: echec)]);
    }

    // ---------- nouveautés ----------
    async Task ChercherNouveautesAsync(int tic)
    {
        if (Me is not { } moi || _arret.IsCancellationRequested)
        {
            return;
        }

        _veille ??= new(Path.Combine(Program.DataDir, "notifications.json"), $"{moi.Id ?? "invité"}@{Settings.Server}");

        if (moi is { Messages: true, Unread: > 0 })
        {
            Annoncer(_veille.Messages(await Server.ConversationsAsync()));
        }

        if (Catalog is { } catalogue && catalogue != _catalogueVu)
        {
            _catalogueVu = catalogue;
            Annoncer(_veille.Games(catalogue.Games));
        }

        if (Vitrine is { } vitrine && vitrine != _vitrineVue)
        {
            _vitrineVue = vitrine;
            Annoncer(_veille.News(vitrine));
        }

        if (UpdateAvailable)
        {
            Annoncer(_veille.Update(Info!.LauncherVersion));
        }

        if (moi.Forums && tic % 30 == 1)
        {
            Annoncer(_veille.Forums(await Server.ForumsAsync(), moi.Name));
        }
    }

    void AnnoncerInstallations()
    {
        foreach (var tache in Games.State().Jobs.Where(tache => tache.Kind == TypesCommande.Install))
        {
            if (_tachesVues.GetValueOrDefault(tache.GameId) == tache.State)
            {
                continue;
            }

            _tachesVues[tache.GameId] = tache.State;

            if (tache.State == EtatsTache.Done)
            {
                Annoncer([new(TypesNouveaute.Install, tache.Title, "Le jeu est installé.", tache.GameId)]);
            }
            else if (tache.State == EtatsTache.Failed)
            {
                Annoncer(
                    [
                        new(
                            TypesNouveaute.Install,
                            tache.Title,
                            "L'installation a échoué. " + tache.Error,
                            tache.GameId,
                            Failed: true
                        ),
                    ]
                );
            }
        }
    }

    void Annoncer(List<Nouveaute> nouveautes)
    {
        if (_arret.IsCancellationRequested)
        {
            return;
        }

        foreach (var nouveaute in nouveautes.Where(nouveaute => Announces(nouveaute.Kind)))
        {
            Arrived?.Invoke(nouveaute);
        }
    }

    public bool Announces(string genre) => Settings.Muted?.Contains(genre) != true;

    public void SetAnnounced(string genre, bool actif)
    {
        var refuses = (Settings.Muted ?? []).Where(refuse => refuse != genre);
        Save(Settings with { Muted = [.. actif ? refuses : refuses.Append(genre)] });
    }

    int _changementsTheme;

    /// <summary>Enregistre le thème dans le compte : il suit l'utilisateur sur ses autres PC.</summary>
    public async Task SetThemeAsync(string id)
    {
        await Server.SetThemeAsync(id);
        _changementsTheme++;
        Me = Me! with { Theme = id };
        Save(Settings with { Theme = id });
    }

    public void Save(ReglagesLauncher reglages)
    {
        Settings = reglages;
        reglages.Save(Program.SettingsFile);
    }

    /// <summary>Enregistre les répertoires choisis ; ils servent dès la prochaine installation.</summary>
    public void SetFolders(Dictionary<string, string>? choisis)
    {
        Save(Settings with { Folders = choisis });
        Games.Folders = Settings.Paths;
    }

    // ---------- images ----------
    public Task<Bitmap?> Cover(InfosJeu jeu, int largeur = 420)
    {
        if (jeu.HasCover)
        {
            return Charger($"cover/{jeu.Id}/{largeur}", largeur, () => Server.CoverAsync(jeu.Id));
        }

        return Task.FromResult<Bitmap?>(null);
    }

    public Task<Bitmap?> Art(InfosJeu jeu, string nom, int largeur) =>
        Charger($"art/{jeu.Id}/{nom}/{largeur}", largeur, () => Server.ArtAsync(jeu.Id, nom));

    /// <summary>Jaquette réduite à quelques points : agrandie, elle donne un fond flou sans calcul.</summary>
    public Task<Bitmap?> Blur(InfosJeu jeu)
    {
        var cle = $"blur/{jeu.Id}";
        return _images.TryGetValue(cle, out var tache) ? tache : _images[cle] = Executer();

        async Task<Bitmap?> Executer()
        {
            if (await Cover(jeu) is { } image)
            {
                return image.CreateScaledBitmap(new(8, 10), BitmapInterpolationMode.HighQuality);
            }

            return null;
        }
    }

    public Task<Bitmap?> Media(string? nom, int largeur)
    {
        if (nom is null)
        {
            return Task.FromResult<Bitmap?>(null);
        }

        return Charger($"media/{nom}/{largeur}", largeur, () => Server.MediaAsync(nom));
    }

    /// <summary>Image d'un élément de répertoire ; stamp change quand elle est remplacée.</summary>
    public Task<Bitmap?> ShareThumb(string partage, string chemin, string horodatage, int largeur) =>
        Charger($"share/{partage}/{chemin}/{horodatage}/{largeur}", largeur, () =>
            Server.ShareThumbAsync(partage, chemin, largeur)
        );

    /// <summary>Jaquette d'un jeu de boutique, téléchargée directement et jamais par le serveur.</summary>
    public Task<Bitmap?> StoreCover(JeuExterne jeu) =>
        Charger($"boutique/{jeu.Key}", 420, () => Libraries.CoverAsync(jeu));

    /// <summary>Image d'un bloc, à l'adresse donnée par le serveur.</summary>
    public Task<Bitmap?> Picture(string adresse, int largeur) =>
        Charger($"bloc/{adresse}/{largeur}", largeur, () => Server.PictureAsync(adresse, largeur));

    Task<Bitmap?> Charger(string cle, int largeur, Func<Task<byte[]>> obtenir)
    {
        if (_images.TryGetValue(cle, out var tache))
        {
            return tache;
        }

        // Les grands fonds pèsent plusieurs Mo : seuls les derniers restent en mémoire.
        if (largeur >= 1000)
        {
            _grandes.Enqueue(cle);

            if (_grandes.Count > 10)
            {
                _images.Remove(_grandes.Dequeue());
            }
        }

        return _images[cle] = Executer();

        async Task<Bitmap?> Executer()
        {
            await _accesImages.WaitAsync();

            try
            {
                var octets = await obtenir();
                return await Task.Run(() => Bitmap.DecodeToWidth(new MemoryStream(octets), largeur));
            }
            catch (Exception)
            {
                SurFilPrincipal(() => _images.Remove(cle));
                return null;
            }
            finally
            {
                _accesImages.Release();
            }
        }
    }

    // ---------- services ----------
    void ActualiserLed()
    {
        var id = Games.Tracker.PlayingId;

        if (id is null)
        {
            Led.Playing(null, "", "");
        }
        else if (Tools.Local(id) is { } jeu)
        {
            Led.Playing(
                id,
                jeu.Plan.Tool.Id == IdentifiantsEmulateurs.Mame ? jeu.Plan.Rom : jeu.Plan.Title,
                jeu.Plan.Tool.Id == IdentifiantsEmulateurs.Mame ? "MAME" : "DOSBox"
            );
        }
        else
        {
            Led.Playing(id, Games.RomName(id) ?? Games.Tracker.PlayingTitle ?? id, Game(id)?.Platform ?? "");
        }
    }

    readonly Dictionary<string, (DateTime At, Task<JeuRetro?> Task)> _retro = [];

    /// <summary>Succès d'un jeu, relus au plus toutes les cinq minutes.</summary>
    public Task<JeuRetro?> Retro(InfosJeu jeu)
    {
        if (_retro.TryGetValue(jeu.Id, out var recherche) && DateTime.UtcNow - recherche.At < TimeSpan.FromMinutes(5))
        {
            return recherche.Task;
        }

        _retro[jeu.Id] = (DateTime.UtcNow, Executer());
        return _retro[jeu.Id].Task;

        async Task<JeuRetro?> Executer()
        {
            try
            {
                return await Server.RetroGameAsync(jeu.Id);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    public void ForgetRetro() => _retro.Clear();

    public Task<Bitmap?> RetroBadge(string nom) => Charger("retro/" + nom, 128, () => Server.RetroBadgeAsync(nom));

    // ---------- captures ----------
    void ActualiserToucheCapture()
    {
        if (Games.Tracker.PlayingId is null)
        {
            _toucheCapture?.Dispose();
            _toucheCapture = null;
        }
        else if (_toucheCapture is null)
        {
            _toucheCapture = new(Capture);

            if (!_toucheCapture.Registered)
            {
                Notice?.Invoke("Ctrl+F12 est déjà pris par une autre application : les captures sont indisponibles.");
            }
        }
    }

    void Capture()
    {
        var suivi = Games.Tracker;

        try
        {
            var fichier = suivi.NewCapturePath();

            if (suivi.ProcessId is not { } idProcessus || !FonctionsWindows.CaptureGame(idProcessus, fichier))
            {
                return;
            }

            suivi.AddCapture(fichier);
            FonctionsWindows.Play("capture");
        }
        catch (Exception erreur)
        {
            SurFilPrincipal(() => Notice?.Invoke("Capture impossible : " + erreur.Message));
        }
    }

    public void Dispose()
    {
        _arret.Cancel();
        _minuterie.Stop();
        _toucheCapture?.Dispose();
        Led.Dispose();
        Agent.Dispose();
        Deployments.Dispose();
        Games.Dispose();
        Server.Dispose();
    }
}
