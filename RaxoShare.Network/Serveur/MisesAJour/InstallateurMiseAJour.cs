using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Extensions.Hosting.WindowsServices;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Service Windows « RaxoShareMiseAJour » : même programme que le serveur, démarré par lui avec les droits de Windows,
/// le temps d'installer une version. Il cherche lui-même la version sur GitHub et la garde dans un dossier réservé aux
/// administrateurs : le serveur, joignable depuis le réseau, ne peut rien lui faire installer d'autre.
/// </summary>
public sealed class InstallateurMiseAJour(
    IHostApplicationLifetime application,
    ILogger<InstallateurMiseAJour> journal
) : BackgroundService
{
    /// <summary>Argument du service, écrit dans Package.wxs.</summary>
    public const string Argument = "--mise-a-jour";

    const long Marge = 1L << 30;

    static readonly string Dossier = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "RaxoShare",
        "MiseAJour"
    );

    public static string Journal => Path.Combine(Dossier, "installation.log");

    [SupportedOSPlatform("windows")]
    public static void Run()
    {
        HostApplicationBuilder constructeur;

        if (!WindowsServiceHelpers.IsWindowsService())
        {
            Console.Error.WriteLine("Réservé au service Windows de mise à jour.");
            return;
        }

        constructeur = Host.CreateApplicationBuilder(
            new HostApplicationBuilderSettings { ContentRootPath = AppContext.BaseDirectory }
        );

        constructeur.Services.AddWindowsService(options => options.ServiceName = LanceurInstallation.Service);
        constructeur.Services.AddHostedService<InstallateurMiseAJour>();
        constructeur.Build().Run();
    }

    protected override async Task ExecuteAsync(CancellationToken arret)
    {
        if (OperatingSystem.IsWindows())
        {
            await TravaillerAsync(arret);
        }
    }

    [SupportedOSPlatform("windows")]
    async Task TravaillerAsync(CancellationToken arret)
    {
        try
        {
            await InstallerAsync(arret);
        }
        catch (RefusException erreur)
        {
            LanceurInstallation.Write("", erreur.Message);
        }
        catch (Exception erreur) when (erreur is not OperationCanceledException)
        {
            journal.LogError(erreur, "Mise à jour");
            LanceurInstallation.Write("", "La mise à jour a échoué. Le détail est dans l'Observateur d'événements.");
        }
        finally
        {
            application.StopApplication();
        }
    }

    [SupportedOSPlatform("windows")]
    static async Task InstallerAsync(CancellationToken arret)
    {
        var donnees = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "RaxoShare",
            "data"
        );

        var paquet = Path.Combine(Dossier, ReleasesGitHub.NomPaquet);
        VersionPubliee publiee;

        Nettoyer();

        if (SuiviMiseAJour.Load(donnees).Requested is null)
        {
            LanceurInstallation.Write("", "");
            return;
        }

        LanceurInstallation.Write("Recherche de la dernière version", "");

        using var releases = new ReleasesGitHub();
        publiee = await releases.LatestAsync(arret);

        if (publiee.Numero <= ApplicationServeur.Numero)
        {
            throw new RefusException("La dernière version est déjà installée.");
        }

        // Le paquet, sa copie par Windows Installer, et les fichiers installés.
        if (ServiceSauvegardes.Free(AppContext.BaseDirectory) < publiee.Taille * 5 + Marge)
        {
            throw new RefusException("Le disque de Windows est presque plein.");
        }

        EcrireTelechargement(0);
        Directory.CreateDirectory(Dossier);
        await releases.DownloadAsync(publiee, paquet, arret, EcrireTelechargement);

        LanceurInstallation.Write("Installation", "");
        LancerWindowsInstaller(paquet);
    }

    [SupportedOSPlatform("windows")]
    static void EcrireTelechargement(int pourcentage)
    {
        LanceurInstallation.Write("Téléchargement", "", pourcentage);
    }

    static void Nettoyer()
    {
        if (Directory.Exists(Dossier))
        {
            Directory.Delete(Dossier, true);
        }
    }

    /// <summary>
    /// Le .msi remplace aussi ce service : il ne faut donc pas attendre sa fin. Port, bibliothèque et TLS sont repris
    /// de l'installation en place.
    /// </summary>
    static void LancerWindowsInstaller(string paquet)
    {
        var infos = new ProcessStartInfo(
            Path.Combine(Environment.SystemDirectory, "msiexec.exe"),
            $"/i \"{paquet}\" /qn /norestart /l*v \"{Journal}\""
        )
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WorkingDirectory = Environment.SystemDirectory,
        };

        using var processus = Process.Start(infos);

        if (processus is null)
        {
            throw new RefusException("Windows Installer ne démarre pas.");
        }
    }
}
