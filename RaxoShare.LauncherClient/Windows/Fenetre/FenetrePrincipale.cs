using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Network.Client;

namespace RaxoShare.LauncherClient;

sealed class FenetrePrincipale : Window
{
    readonly ReglagesLauncher? _debut = ReglagesLauncher.Load(Program.SettingsFile);

    /// <summary>Écran affiché, sous les boutons de la fenêtre.</summary>
    readonly ContentControl _ecran = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
    };

    readonly Panel _racine = new();
    readonly DecorationFenetre _decoration;

    SessionLauncher? _session;
    Bureau? _bureau;
    Logo? _demarrage;
    Nouveaute? _aOuvrir;

    bool _fermeture;
    bool _demarre;
    bool _miseAJour;

    /// <summary>Demande l'arrêt complet de l'application.</summary>
    public event Action? QuitRequested;
    public bool HasSession => _session is not null;

    public FenetrePrincipale()
    {
        ThemeLauncher.Apply(_debut?.Theme);
        Title = "RaxoShare";
        Width = 1440;
        Height = 900;
        MinWidth = 980;
        MinHeight = 640;
        Background = Ui.Bg;
        FontFamily = Ui.Body;
        FontWeight = FontWeight.Medium;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        // Windows garde la bordure, l'ombre et le redimensionnement ; la barre de titre est celle de RaxoShare.
        WindowDecorations = WindowDecorations.BorderOnly;
        ExtendClientAreaToDecorationsHint = true;

        _decoration = new(this);
        _racine.Children.Add(_ecran);
        _racine.Children.Add(_decoration);
        Content = _racine;
        _ = new DeplacementFenetre(this, _decoration.BasculerAgrandissement);
        _ = new SonsNavigation(this);
        SonsInterface.Enabled = _debut?.InterfaceSounds != false;

        if (_debut is { Token.Length: > 0 })
        {
            _session = Suivre(new(_debut)); // les commandes à distance marchent dès maintenant
        }

        // Fermer la fenêtre laisse le launcher actif : il doit pouvoir recevoir les installations à distance.
        Closing += (_, evenement) =>
        {
            if (!_fermeture)
            {
                evenement.Cancel = true;
                HideToTray();
            }
        };

        AddHandler(
            KeyDownEvent,
            (_, evenement) =>
            {
                if (_demarrage is not null)
                {
                    _demarrage.Skip();
                    evenement.Handled = true;
                }
                else if (_bureau?.HandleKey(evenement) == true)
                {
                    evenement.Handled = true;
                }
            },
            Avalonia.Interactivity.RoutingStrategies.Tunnel
        );

        Opened += (_, _) => Demarrer();
    }

    /// <summary>Animation et mélodie de démarrage ; un clic ou une touche les passe.</summary>
    async void Demarrer()
    {
        if (_demarre)
        {
            return;
        }

        _demarre = true;

        if (_debut?.Fullscreen == true)
        {
            WindowState = WindowState.FullScreen;
        }

        _demarrage = new Logo();
        var ecran = new Panel { Background = Ui.Bg, Children = { _demarrage } };
        ecran.PointerPressed += (_, _) => _demarrage?.Skip();
        _ecran.Content = ecran;

        if (FonctionsWindows.Animations)
        {
            await Task.Delay(150); // laisse la fenêtre s'afficher avant la première note

            if (_debut?.Sound != false)
            {
                FonctionsWindows.Play("demarrage");
            }

            await _demarrage.PlayAsync();
            await Task.Delay(250);
        }
        else
        {
            await Task.Delay(900);
        }

        _demarrage = null;

        if (_session is not null)
        {
            AfficherBureau();
        }
        else
        {
            _ecran.Content = new EcranConnexion(this, _debut, null);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs changement)
    {
        base.OnPropertyChanged(changement);

        if (changement.Property == WindowStateProperty)
        {
            _decoration?.SuivreEtat();
            _bureau?.ReserveWindowButtons();
        }
        else if (changement.Property == OffScreenMarginProperty && _racine is not null)
        {
            // Agrandie, la fenêtre dépasse un peu de l'écran : le contenu reste dans la partie visible.
            _racine.Margin = OffScreenMargin;
        }
    }

    void AfficherBureau()
    {
        _bureau = new(this, _session!);
        _ecran.Content = _bureau;

        if (_aOuvrir is { } nouveaute)
        {
            _aOuvrir = null;
            _bureau.Open(nouveaute);
        }
    }

    // ---------- notifications ----------
    /// <summary>Vrai si la fenêtre est affichée et au premier plan.</summary>
    public bool Watched => IsVisible && IsActive && WindowState != WindowState.Minimized;

    SessionLauncher Suivre(SessionLauncher session)
    {
        session.Arrived += nouveaute =>
        {
            Annoncer(nouveaute);
        };

        session.AutoUpdateReady += () => InstallerEnSilence(session);
        session.FullscreenChanged += ReglerPleinEcran;

        return session;
    }

    void ReglerPleinEcran(bool actif)
    {
        // Fenêtre fermée : le réglage s'appliquera au prochain démarrage, sans la faire surgir.
        if (!IsVisible)
        {
            return;
        }

        if (actif)
        {
            WindowState = WindowState.FullScreen;
        }
        else if (WindowState == WindowState.FullScreen)
        {
            WindowState = WindowState.Normal;
        }
    }

    /// <summary>
    /// Notification de Windows, même au premier plan, sauf si la page ouverte montre déjà la nouveauté. En plein écran,
    /// Windows masque ses notifications : le bandeau du launcher les remplace.
    /// </summary>
    void Annoncer(Nouveaute nouveaute)
    {
        bool affichee;

        if (!Watched || _bureau is null)
        {
            NotificationsWindows.Show(nouveaute);
            return;
        }

        if (_bureau.AlreadyShows(nouveaute))
        {
            return;
        }

        if (WindowState == WindowState.FullScreen)
        {
            _bureau.Announce(nouveaute);
            return;
        }

        affichee = NotificationsWindows.Show(nouveaute);

        if (!affichee)
        {
            _bureau.Announce(nouveaute);
        }
    }

    /// <summary>Réduit le launcher dans la zone de notification ; la première fois, explique où il est passé.</summary>
    public void HideToTray()
    {
        string temoin = Path.Combine(Program.DataDir, "zone-notification.vu");

        Hide();

        if (File.Exists(temoin))
        {
            return;
        }

        NotificationsWindows.Show(
            new(
                TypesNouveaute.Background,
                "RaxoShare reste actif ici",
                "Il continue près de l'horloge, parfois derrière la flèche ^. Pour l'arrêter : clic droit sur l'icône, puis Quitter."
            )
        );

        try
        {
            Directory.CreateDirectory(Program.DataDir);
            File.WriteAllText(temoin, "");
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            // Au pire, l'explication sera affichée une seconde fois.
        }
    }

    // ---------- mise à jour ----------
    static async Task<string> TelechargerMiseAJourAsync(
        SessionLauncher session,
        IProgress<AvancementTelechargement>? avancement = null,
        CancellationToken annulation = default
    )
    {
        var dossier = Directory.CreateTempSubdirectory("RaxoShare-").FullName;
        var fichier = Path.Combine(dossier, "RaxoShare-Launcher.msi");

        try
        {
            await session.Server.DownloadInstallerAsync(fichier, avancement, annulation);
        }
        catch (Exception)
        {
            Directory.Delete(dossier, true);
            throw;
        }

        return fichier;
    }

    /// <summary>Demandée par l'utilisateur, depuis EcranMiseAJour. Renvoie l'installateur téléchargé.</summary>
    public async Task<string> DownloadUpdateAsync(
        SessionLauncher session,
        IProgress<AvancementTelechargement> avancement,
        CancellationToken annulation
    )
    {
        if (_miseAJour)
        {
            throw new InvalidOperationException("Une mise à jour se prépare déjà. Réessayez dans un instant.");
        }

        _miseAJour = true;

        try
        {
            return await TelechargerMiseAJourAsync(session, avancement, annulation);
        }
        finally
        {
            _miseAJour = false;
        }
    }

    /// <summary>Le .msi remplace cette version, puis rouvre le launcher. Windows montre sa propre jauge.</summary>
    public void InstallUpdate(string fichier)
    {
        Process.Start("msiexec.exe", ["/i", fichier, "/passive", "RELAUNCH=1"]).Dispose();
        QuitApp();
    }

    /// <summary>
    /// Mise à jour automatique, seulement si la fenêtre est fermée : le launcher revient dans la zone de notification.
    /// </summary>
    async void InstallerEnSilence(SessionLauncher session)
    {
        string fichier;

        if (_miseAJour || IsVisible)
        {
            return;
        }

        _miseAJour = true;

        try
        {
            fichier = await TelechargerMiseAJourAsync(session);

            // Fenêtre rouverte, partie lancée ou session fermée pendant le téléchargement : ce sera pour plus tard.
            if (IsVisible || !session.Idle || session != _session)
            {
                Directory.Delete(Path.GetDirectoryName(fichier)!, true);
                return;
            }

            session.Save(session.Settings with { AutoUpdateTried = session.Info!.LauncherVersion });
            Process.Start("msiexec.exe", ["/i", fichier, "/qn", "RELAUNCH=2"]).Dispose();
            QuitApp();
        }
        catch (Exception)
        {
            // Serveur coupé ou disque plein : nouvel essai au prochain passage.
        }
        finally
        {
            _miseAJour = false;
        }
    }

    /// <summary>Ouvre ce qu'annonçait une notification, dès que l'animation de démarrage est finie.</summary>
    public void Open(Nouveaute nouveaute)
    {
        if (nouveaute.Kind == TypesNouveaute.Background)
        {
            return; // la fenêtre revient telle qu'elle était
        }

        if (_bureau is not null)
        {
            _bureau.Open(nouveaute);
        }
        else if (_session is not null)
        {
            _aOuvrir = nouveaute;
        }
    }

    /// <summary>Change de thème : toute la fenêtre est reconstruite, la session reste ouverte.</summary>
    public void UseTheme(string? id, Func<Bureau, Page>? debut = null)
    {
        if (_session is null)
        {
            return;
        }

        ThemeLauncher.Apply(id);
        FontFamily = Ui.Body;
        _decoration.SuivreTheme();

        if (ThemeLauncher.Of(_session.Settings.Theme) != ThemeLauncher.Current)
        {
            _session.Save(_session.Settings with { Theme = ThemeLauncher.Current.Id });
        }

        if (_demarrage is not null)
        {
            return; // l'animation de démarrage se termine d'abord
        }

        double? chargement = _bureau?.LoadingShown;

        _bureau?.Close();
        _bureau = new(this, _session, debut, chargement);
        _ecran.Content = _bureau;
    }

    public void StartSession(ReglagesLauncher reglages)
    {
        _session = Suivre(new(reglages));
        AfficherBureau();
    }

    public void EndSession(string? message)
    {
        if (_session is null)
        {
            return;
        }

        var reglages = _session.Settings with { Token = "", Theme = null };
        _session.Games.Tracker.Forget();
        FermerSession();
        reglages.Save(Program.SettingsFile);

        if (_demarrage is not null)
        {
            return;
        }

        ThemeLauncher.Apply(null); // l'écran de connexion garde l'apparence d'origine
        FontFamily = Ui.Body;
        _decoration.SuivreTheme();
        _ecran.Content = new EcranConnexion(this, reglages, message);

        if (message is not null)
        {
            Show();
        }
    }

    void FermerSession()
    {
        _bureau?.Close();
        _session?.Dispose();
        _aOuvrir = null;
        NotificationsWindows.Clear();
        _bureau = null;
        _session = null;
    }

    public void QuitApp() => QuitRequested?.Invoke();

    public void Shutdown()
    {
        if (_fermeture)
        {
            return;
        }

        _fermeture = true;
        FermerSession();
    }
}
