using System.Diagnostics;
using System.Reflection;
using Microsoft.Win32;
using RaxoShare.Commun;
using RaxoShare.Setup.Interface;

namespace RaxoShare.Setup.Launcher;

/// <summary>
/// Installe le launcher pour l'utilisateur, avec le .msi embarqué. Les choix d'une installation précédente sont repris.
/// </summary>
sealed class InstallateurLauncher
{
    const string CleChoix = @"Software\RaxoShare\Launcher";

    // Dossier où se trouve la version déjà installée, avant tout changement.
    readonly string _dossierPrecedent;

    readonly Version _versionProposee = Assembly.GetExecutingAssembly().GetName().Version!;

    public string[] Travaux { get; } =
    [
        "Préparation des fichiers",
        "Installation du launcher",
        "Vérification",
    ];

    /// <summary>Version déjà présente sur ce PC ; null pour une première installation.</summary>
    public Version? VersionInstallee { get; }

    /// <summary>Dossier d'installation choisi. Le .msi le retient pour les mises à jour suivantes.</summary>
    public string Dossier { get; set; }

    string Programme => Path.Combine(Dossier, "RaxoShare.exe");

    public bool DemarrerAvecWindows { get; set; }
    public bool RaccourciBureau { get; set; }

    public bool PlusRecentInstalle => VersionInstallee is not null && VersionInstallee > _versionProposee;

    public string VersionAffichee => VersionRaxo.Format(_versionProposee);

    public InstallateurLauncher()
    {
        using var cle = Registry.CurrentUser.OpenSubKey(CleChoix);

        Dossier = LireDossier(cle);
        _dossierPrecedent = Dossier;
        VersionInstallee = LireVersion();
        DemarrerAvecWindows = cle?.GetValue("Autostart") as string != "non";
        RaccourciBureau = cle?.GetValue("Desktop") as string == "oui";
    }

    /// <summary>Dossier noté par le .msi ; celui d'origine pour les versions qui ne le notaient pas encore.</summary>
    static string LireDossier(RegistryKey? cle)
    {
        string? connu = cle?.GetValue("InstallDir") as string;

        if (string.IsNullOrWhiteSpace(connu) || DossierInstallation.Probleme(connu) is not null)
        {
            return DossierInstallation.ParDefaut;
        }

        return DossierInstallation.Normaliser(connu);
    }

    Version? LireVersion()
    {
        FileVersionInfo informations;

        if (!File.Exists(Programme))
        {
            return null;
        }

        // Quatre nombres, comme la version de l'installateur : les deux se comparent directement.
        informations = FileVersionInfo.GetVersionInfo(Programme);

        return new Version(
            informations.FileMajorPart,
            informations.FileMinorPart,
            informations.FileBuildPart,
            informations.FilePrivatePart
        );
    }

    public async Task InstallerAsync(IProgress<int> progression)
    {
        var temporaire = Directory.CreateTempSubdirectory("RaxoShare-");
        var journal = Path.Combine(Path.GetTempPath(), "RaxoShare-Launcher.log");
        string paquet;

        try
        {
            Dossier = DossierInstallation.Normaliser(Dossier);
            progression.Report(0);
            paquet = await Task.Run(() => PaquetMsi.Extraire("launcher.msi", temporaire.FullName));

            progression.Report(1);
            await Task.Run(() => InstallerPaquet(paquet, journal));

            progression.Report(2);

            if (LireVersion() != _versionProposee)
            {
                throw new InvalidOperationException(
                    $"Le launcher n'a pas été installé correctement. Le détail est dans {journal}"
                );
            }

            progression.Report(Travaux.Length);
        }
        finally
        {
            Nettoyer(temporaire);
        }
    }

    void InstallerPaquet(string paquet, string journal)
    {
        bool changeDeDossier =
            VersionInstallee is not null && !DossierInstallation.Identiques(Dossier, _dossierPrecedent);

        if (changeDeDossier)
        {
            PaquetMsi.Retirer(paquet, journal);
        }

        PaquetMsi.Installer(
            paquet,
            $"APPDIR=\"{Dossier}\" AUTOSTART={Valeur(DemarrerAvecWindows)} DESKTOP={Valeur(RaccourciBureau)}",
            journal,
            "Une autre version du launcher est déjà installée. Désinstallez-la depuis les paramètres de Windows, puis réessayez."
        );
    }

    static string Valeur(bool choix)
    {
        if (choix)
        {
            return "1";
        }

        return "0";
    }

    static void Nettoyer(DirectoryInfo dossier)
    {
        try
        {
            dossier.Delete(true);
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            // Antivirus en cours d'analyse : Windows videra ce dossier temporaire.
        }
    }

    public void OuvrirLauncher()
    {
        Process.Start(new ProcessStartInfo(Programme) { WorkingDirectory = Dossier })?.Dispose();
    }
}
