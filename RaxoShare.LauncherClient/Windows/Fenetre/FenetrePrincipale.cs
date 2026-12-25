using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Media;
using RaxoShare.Network.Client;

namespace RaxoShare.LauncherClient;

sealed class FenetrePrincipale : Window
{
    readonly ReglagesLauncher? _debut = ReglagesLauncher.Load(Program.SettingsFile);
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
                Hide();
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
        Content = ecran;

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
            Content = new EcranConnexion(this, _debut, null);
        }
    }

    void AfficherBureau()
    {
        _bureau = new(this, _session!);
        Content = _bureau;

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
            if (Watched && _bureau is not null)
            {
                _bureau.Announce(nouveaute);
            }
            else
            {
                NotificationsWindows.Show(nouveaute);
            }
        };

        session.AutoUpdateReady += () => InstallerEnSilence(session);

        return session;
    }

    // ---------- mise à jour ----------
    static async Task<string> TelechargerMiseAJourAsync(SessionLauncher session)
    {
        var dossier = Directory.CreateTempSubdirectory("RaxoShare-").FullName;
        var fichier = Path.Combine(dossier, "RaxoShare-Launcher.msi");

        try
        {
            await session.Server.DownloadInstallerAsync(fichier);
        }
        catch (Exception)
        {
            Directory.Delete(dossier, true);
            throw;
        }

        return fichier;
    }

    /// <summary>Demandée par l'utilisateur : le .msi remplace cette version, puis rouvre le launcher.</summary>
    public async Task InstallUpdateAsync(SessionLauncher session)
    {
        string fichier;

        if (_miseAJour)
        {
            return;
        }

        _miseAJour = true;

        try
        {
            fichier = await TelechargerMiseAJourAsync(session);
            Process.Start("msiexec.exe", ["/i", fichier, "/passive", "RELAUNCH=1"]).Dispose();
            QuitApp();
        }
        finally
        {
            _miseAJour = false;
        }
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

            session.Save(session.Settings with { AutoUpdateTried = session.Info!.Version });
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

        if (ThemeLauncher.Of(_session.Settings.Theme) != ThemeLauncher.Current)
        {
            _session.Save(_session.Settings with { Theme = ThemeLauncher.Current.Id });
        }

        if (_demarrage is not null)
        {
            return; // l'animation de démarrage se termine d'abord
        }

        _bureau?.Close();
        _bureau = new(this, _session, debut);
        Content = _bureau;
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
        Content = new EcranConnexion(this, reglages, message);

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
