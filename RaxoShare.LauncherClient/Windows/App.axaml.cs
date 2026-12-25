using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;

namespace RaxoShare.LauncherClient;

public class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        ThemeLauncher.Apply(null);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime bureau)
        {
            // Fermer la fenêtre laisse le launcher actif : il doit pouvoir recevoir les installations à distance.
            bureau.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var icone = new WindowIcon(AssetLoader.Open(new Uri("avares://RaxoShare/Assets/raxo.ico")));
            var fenetre = new FenetrePrincipale { Icon = icone };

            void Afficher()
            {
                fenetre.Show();

                if (fenetre.WindowState == WindowState.Minimized)
                {
                    fenetre.WindowState = WindowState.Normal;
                }

                fenetre.Activate();
            }

            void Quitter()
            {
                fenetre.Shutdown();
                bureau.Shutdown();
            }

            fenetre.QuitRequested += Quitter;

            NotificationsWindows.Register();

            NotificationsWindows.Clicked += nouveaute =>
                Dispatcher.UIThread.Post(() =>
                {
                    Afficher();
                    fenetre.Open(nouveaute);
                });

            var ouvrir = new NativeMenuItem("Ouvrir RaxoShare");
            ouvrir.Click += (_, _) => Afficher();
            var quitter = new NativeMenuItem("Quitter");
            quitter.Click += (_, _) => Quitter();

            var zoneNotification = new TrayIcon
            {
                Icon = icone,
                ToolTipText = "RaxoShare",
                Menu = [ouvrir, quitter],
            };

            zoneNotification.Clicked += (_, _) => Afficher();
            TrayIcon.SetIcons(this, [zoneNotification]);
            bureau.ShutdownRequested += (_, _) => fenetre.Shutdown();

            // Un second lancement réveille la fenêtre existante.
            var reveil = new Thread(() =>
            {
                while (Program.ShowRequested.WaitOne())
                {
                    Dispatcher.UIThread.Post(Afficher);
                }
            })
            {
                IsBackground = true,
            };

            reveil.Start();

            if (bureau.Args?.Contains("--minimized") != true || !fenetre.HasSession)
            {
                Afficher();
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
