namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>
/// Emplacements utilisés par l'import. Scripts : dossier des scripts d'import et de rangement. RomStation : dossier où
/// RomStation télécharge.
/// </summary>
public sealed record DossiersImport(string LaunchBox, string Emulateurs, string RomStation, string Scripts)
{
    /// <summary>Suit les réglages de l'import automatique.</summary>
    public string RomStation { get; set; } = RomStation;

    const string LaunchBoxHabituel = @"E:\Launchbox";

    public string FichierEmulateurs => Path.Combine(LaunchBox, "Emulateurs.json");
    public string Sauvegardes => Path.Combine(LaunchBox, "Backups");
    public string SeptZip => Path.Combine(Scripts, "ThirdParty", "7-Zip", "7z.exe");
    public string Telechargements => Path.Combine(RomStation, "downloads");

    /// <summary>Null si ce PC n'a pas les scripts d'import. RAXO_LAUNCHBOX change leur dossier.</summary>
    public static DossiersImport? Trouver()
    {
        var launchBox = Environment.GetEnvironmentVariable("RAXO_LAUNCHBOX") ?? LaunchBoxHabituel;
        var parent = Path.GetDirectoryName(launchBox);

        if (parent is null)
        {
            return null;
        }

        var dossiers = new DossiersImport(
            launchBox,
            Path.Combine(parent, "Emulateurs"),
            Path.Combine(parent, "RomStation", "games"),
            launchBox
        );

        var complet =
            File.Exists(dossiers.FichierEmulateurs)
            && File.Exists(dossiers.Script("Ranger-RomStation.py"))
            && File.Exists(dossiers.Script("Import-Emulateurs.ps1"));

        if (!complet)
        {
            return null;
        }

        return dossiers;
    }

    /// <summary>
    /// Dossier qui contient « downloads », à partir de celui que l'utilisateur a choisi : RomStation, « games » ou
    /// « downloads ».
    /// </summary>
    public static string DossierRomStation(string choisi)
    {
        var dossier = Path.TrimEndingDirectorySeparator(choisi);

        if (Path.GetFileName(dossier).Equals("downloads", StringComparison.OrdinalIgnoreCase))
        {
            return Path.GetDirectoryName(dossier)!;
        }

        var jeux = Path.Combine(dossier, "games");

        if (Directory.Exists(jeux))
        {
            return jeux;
        }

        return dossier;
    }

    public string Script(string nom)
    {
        return Path.Combine(Scripts, nom);
    }

    public string DossierDe(Emulateur emulateur)
    {
        return Path.Combine(Emulateurs, emulateur.Dossier);
    }

    public string ProgrammeDe(Emulateur emulateur)
    {
        return Path.Combine(DossierDe(emulateur), emulateur.Programme);
    }

    public string JeuxDe(Emulateur emulateur)
    {
        return emulateur.DossierJeux ?? JeuxHabituelsDe(emulateur);
    }

    public string JeuxHabituelsDe(Emulateur emulateur)
    {
        return Path.Combine(DossierDe(emulateur), "Roms");
    }

    public string FichesDe(string console)
    {
        return Path.Combine(LaunchBox, "Data", "Platforms", console + ".xml");
    }

    /// <summary>Vrai si les deux chemins sont les mêmes, ou si le premier est à l'intérieur du second.</summary>
    public static bool EstDans(string chemin, string parent)
    {
        var cheminComplet = Path.TrimEndingDirectorySeparator(chemin) + @"\";
        var parentComplet = Path.TrimEndingDirectorySeparator(parent).TrimEnd('\\') + @"\";

        return cheminComplet.StartsWith(parentComplet, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Vrai si le dossier est propre à un émulateur. Sinon (Téléchargements, racine d'un disque, programme installé),
    /// on ne propose pas de le déplacer en entier.
    /// </summary>
    public bool EstPropreAUnEmulateur(string dossier)
    {
        var profil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        string[] personnels =
        [
            Path.Combine(profil, "Downloads"),
            Path.Combine(profil, "Desktop"),
            Path.Combine(profil, "Documents"),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        ];

        string[] programmesInstalles =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        ];

        string[] aNePasEmporter = [profil, Emulateurs, LaunchBox];

        var estPersonnel = personnels.Contains(
            Path.TrimEndingDirectorySeparator(dossier),
            StringComparer.OrdinalIgnoreCase
        );

        return !estPersonnel
            && !programmesInstalles.Any(racine => EstDans(dossier, racine))
            && !aNePasEmporter.Any(contenu => EstDans(contenu, dossier))
            && Path.GetPathRoot(dossier) != dossier;
    }
}
