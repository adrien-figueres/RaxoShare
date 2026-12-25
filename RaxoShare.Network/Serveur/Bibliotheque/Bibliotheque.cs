using System.Text.RegularExpressions;
using System.Xml.Linq;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Décrit les jeux et les émulateurs trouvés dans les dossiers. Les fiches LaunchBox sont lues s'il y en a, jamais
/// modifiées.
/// </summary>
public sealed partial class Bibliotheque(
    ConfigurationServeur config,
    ILogger<Bibliotheque> journal,
    MagasinVisuels? media = null,
    DossierJeuxPc? dossierCourant = null,
    GestionnaireEmulateurs? outils = null,
    CatalogueEmulateurs? telecharges = null
)
{
    /// <summary>
    /// Premier élément des chemins envoyés aux launchers, quel que soit le vrai dossier sur le serveur.
    /// </summary>
    const string NomEmulateurs = "Emulateurs";
    const string NomJeux = ConfigurationServeur.NomDossierJeux;

    static readonly string[] TypesJaquette =
    [
        "Box - Front",
        "Box - Front - Reconstructed",
        "Fanart - Box - Front",
        "Box - 3D",
        "Clear Logo",
        "Screenshot - Game Title",
        "Screenshot - Gameplay",
    ];

    static readonly string[] TypesFond = ["Fanart - Background"];
    static readonly string[] TypesLogo = ["Clear Logo"];
    static readonly string[] TypesTranche = ["Box - Spine"];
    static readonly string[] TypesDos = ["Box - Back", "Box - Back - Reconstructed"];

    static readonly string[] TypesCapture =
    [
        "Screenshot - Gameplay",
        "Steam Screenshot",
        "Screenshot - Game Title",
        "Screenshot - Game Select",
    ];

    const int MaxCaptures = 8;
    static readonly string[] Regions = ["", "france", "europe", "world", "united kingdom", "north america"];

    static readonly string[] ExtensionsImage = [".jpg", ".jpeg", ".png", ".webp"];
    static readonly string[] ExtensionsVideo = [".mp4", ".webm", ".mkv", ".avi", ".wmv", ".mov"];
    static readonly string[] ExtensionsManuel = [".pdf"];

    public sealed record Snapshot(
        Catalogue Catalog,
        Dictionary<string, ManifesteJeu> Games,
        Dictionary<string, ManifesteEmulateur> Emulators,
        Dictionary<string, string> Files,
        Dictionary<string, string> Covers,
        Dictionary<(string Game, string Name), string> Art
    )
    {
        /// <summary>Jeux dont la jaquette est dessinée : une vraie image reste à trouver.</summary>
        public HashSet<string> Drawn { get; init; } = [];

        /// <summary>Jeux PC trouvés qui sont déjà dans LaunchBox.</summary>
        public HashSet<string> Known { get; init; } = [];

        /// <summary>Contenu masqué : connu du backoffice, absent du catalogue des membres.</summary>
        public Dictionary<string, ManifesteJeu> HiddenGames { get; init; } = [];
        public Dictionary<string, ManifesteEmulateur> HiddenEmulators { get; init; } = [];
        public Dictionary<string, string> HiddenCovers { get; init; } = [];

        /// <summary>
        /// Fichiers et dossiers des jeux et émulateurs masqués : ils ne s'ouvrent pas non plus en parcourant les
        /// dossiers.
        /// </summary>
        public HashSet<string> CheminsMasques { get; init; } = [];

        /// <summary>Dossier et programme de chaque émulateur, pour y reconnaître les fichiers personnels.</summary>
        public List<(string Dossier, string Programme)> DossiersEmulateurs { get; init; } = [];
    }

    readonly Lock _verrou = new();
    Snapshot? _instantane;
    string _horodatage = "";
    string _datesDesRoms = "";
    DateTime _construit;
    Task? _actualisation;

    /// <summary>Âge à partir duquel le catalogue est relu en arrière-plan, même si rien ne semble avoir changé.</summary>
    public TimeSpan Fraicheur { get; init; } = TimeSpan.FromMinutes(10);

    string Donnees => Path.Combine(config.Place(Emplacements.LaunchBox), "Data");

    /// <summary>Dossiers dont les fichiers sont copiés sur les autres PC.</summary>
    (string Name, string Dir)[] Racines
    {
        get
        {
            var dossiersDeJeux = config.DossiersDeJeux().Select(dossier => (dossier.Nom, dossier.Chemin));

            return new[] { (EmulatorsName: NomEmulateurs, config.Place(Emplacements.Emulators)) }
                .Concat(dossiersDeJeux)
                .Where(racine => racine.Item2 != "")
                .ToArray();
        }
    }

    /// <summary>Titre d'un jeu, ou null s'il est inconnu ou si la bibliothèque est illisible.</summary>
    public string? Title(string id)
    {
        try
        {
            return Get().Games.GetValueOrDefault(id)?.Game.Title;
        }
        catch (Exception erreur)
            when (erreur is RefusException or IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return null;
        }
    }

    public Snapshot Get()
    {
        lock (_verrou)
        {
            var horodatage = Horodatage();
            var datesDesRoms = DatesDesRoms();

            if (_instantane is not null && horodatage == _horodatage)
            {
                if (DateTime.UtcNow - _construit >= Fraicheur || datesDesRoms != _datesDesRoms)
                {
                    _datesDesRoms = datesDesRoms;
                    LancerActualisation(_instantane, horodatage);
                }

                return _instantane;
            }

            var chrono = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                _instantane = Build();
            }
            // LaunchBox est peut-être en train d'écrire ses XML : on garde le catalogue précédent.
            catch (Exception erreur) when (_instantane is not null && erreur is IOException or System.Xml.XmlException)
            {
                journal.LogWarning("Catalogue non actualisé : {Message}", erreur.Message);
                return _instantane ?? throw new InvalidOperationException("Données LaunchBox illisibles.", erreur);
            }

            NoterConstruction(_instantane, chrono.ElapsedMilliseconds);

            _horodatage = horodatage;
            _datesDesRoms = datesDesRoms;
            _construit = DateTime.UtcNow;
            return _instantane;
        }
    }

    /// <summary>
    /// Relit les fichiers en arrière-plan : la construction peut durer plusieurs secondes, et aucune page ne doit
    /// l'attendre. À appeler sous le verrou.
    /// </summary>
    void LancerActualisation(Snapshot precedent, string horodatage)
    {
        if (_actualisation is { IsCompleted: false })
        {
            return;
        }

        _actualisation = Task.Run(() => Actualiser(precedent, horodatage));
    }

    /// <summary>Se termine quand l'actualisation en cours, s'il y en a une, est finie.</summary>
    public Task AttendreActualisationAsync()
    {
        lock (_verrou)
        {
            return _actualisation ?? Task.CompletedTask;
        }
    }

    void Actualiser(Snapshot precedent, string horodatage)
    {
        var chrono = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            var suivant = Build();

            lock (_verrou)
            {
                // Un réglage ou une suppression a changé le catalogue entre-temps : ce résultat est dépassé.
                if (!ReferenceEquals(_instantane, precedent) || _horodatage != horodatage)
                {
                    return;
                }

                _instantane = suivant;
                _construit = DateTime.UtcNow;
            }

            NoterConstruction(suivant, chrono.ElapsedMilliseconds);
        }
        catch (Exception erreur)
        {
            journal.LogWarning("Catalogue non actualisé : {Message}", erreur.Message);
        }
    }

    void NoterConstruction(Snapshot instantane, long duree)
    {
        journal.LogInformation(
            "Catalogue : {Games} jeux, {Emus} émulateurs ({Ms} ms)",
            instantane.Games.Count,
            instantane.Emulators.Count,
            duree
        );
    }

    /// <summary>Oblige à relire la bibliothèque, après une suppression.</summary>
    public void Forget()
    {
        lock (_verrou)
        {
            _horodatage = "";
        }
    }

    /// <summary>
    /// Vrai si ce chemin appartient à un jeu ou à un émulateur masqué dans le backoffice, ou aux données personnelles
    /// d'un émulateur.
    /// </summary>
    public bool EstMasque(string chemin)
    {
        var instantane = LireInstantane();

        if (instantane is null)
        {
            return false;
        }

        foreach (var (dossier, programme) in instantane.DossiersEmulateurs)
        {
            if (
                ConfigurationServeur.Under(dossier, chemin) is { } relatif
                && relatif != "."
                && FichiersPersonnels.Contains(programme, relatif)
            )
            {
                return true;
            }
        }

        var masques = instantane.CheminsMasques;

        if (masques.Count == 0)
        {
            return false;
        }

        var courant = chemin;

        while (!string.IsNullOrEmpty(courant))
        {
            if (masques.Contains(courant))
            {
                return true;
            }

            courant = Path.GetDirectoryName(courant);
        }

        return false;
    }

    Snapshot? LireInstantane()
    {
        if (_instantane is { } connu)
        {
            return connu;
        }

        try
        {
            return Get();
        }
        catch (Exception erreur)
            when (erreur is RefusException or IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return null; // bibliothèque illisible : il n'y a pas non plus de jeu à masquer
        }
    }

    /// <summary>Chemin complet d'un fichier cité dans un manifeste.</summary>
    public string? FullOf(string relatif)
    {
        var parties = relatif.Split('/');
        var racine = Racines.FirstOrDefault(racineCourante => racineCourante.Name == parties[0]).Dir;

        return racine is null ? null : Path.Combine([racine, .. parties[1..]]);
    }

    /// <summary>Toutes les images, vidéos et notices d'un titre, quel que soit leur type ou leur région.</summary>
    public List<string> MediaOf(string plateforme, string titre)
    {
        var cle = MediaKey(titre);
        var dossierPlateforme = BadChars().Replace(plateforme, "_");

        return new[] { Emplacements.Images, Emplacements.Videos, Emplacements.Manuals }
            .Select(emplacement => new DirectoryInfo(Path.Combine(config.Place(emplacement), dossierPlateforme)))
            .Where(dossier => dossier.Exists)
            .SelectMany(dossier => ParcourirDossier(dossier))
            .Where(fichier => CleDuFichier(fichier) == cle)
            .Select(fichier => fichier.FullName)
            .Distinct()
            .ToList();
    }

    /// <summary>Titre porté par un fichier de LaunchBox, sans son numéro : « Titre-01.png » donne « titre ».</summary>
    static string CleDuFichier(FileInfo fichier)
    {
        var nom = Path.GetFileNameWithoutExtension(fichier.Name);

        return Numbered().Replace(nom, "").Trim().ToLowerInvariant();
    }

    /// <summary>Change dès que le catalogue doit être reconstruit.</summary>
    string Horodatage()
    {
        if (config.ProblemeDeBibliotheque() is { } probleme)
        {
            throw new RefusException(probleme, 503);
        }

        dossierCourant?.Get(); // relance le parcours s'il date
        telecharges?.Installed(); // relit les fiches si le dossier des émulateurs a changé

        var datesDesFiches = FichesDesConsoles()
            .Append(Path.Combine(Donnees, "Emulators.xml"))
            .Select(fiche => $"{Path.GetFileName(fiche)}:{File.GetLastWriteTimeUtc(fiche).Ticks}");

        var reglages = new[]
        {
            media?.Version.ToString(),
            dossierCourant?.Version.ToString(),
            telecharges?.Version.ToString(),
            config.Current.FlatGames.ToString(),
        };

        var elements = reglages
            .Concat(config.Current.Hidden)
            .Concat(Emplacements.Content.Select(config.Place))
            .Concat(config.DossiersDeJeux().Select(dossier => dossier.ToString()))
            .Append(config.DossierDesEmulateurs().ToString())
            .Concat(datesDesFiches);

        return string.Join('|', elements);
    }

    /// <summary>Fiches LaunchBox, une par console. Vide sans LaunchBox.</summary>
    List<string> FichesDesConsoles()
    {
        var dossier = Path.Combine(Donnees, "Platforms");

        if (!Directory.Exists(dossier))
        {
            return [];
        }

        return Directory.EnumerateFiles(dossier, "*.xml").Order().ToList();
    }

    static string? Texte(XElement element, string nom) =>
        element.Element(nom)?.Value.Trim() is { Length: > 0 } valeur ? valeur : null;

    /// <summary>Convertit un chemin LaunchBox (relatif à son dossier, ou complet) en chemin partagé ;
    /// null s'il ne désigne pas un fichier des dossiers d'émulateurs ou de jeux.</summary>
    string? Normaliser(string chemin)
    {
        var entier =
            chemin.Length > 2
                && char.IsAsciiLetter(chemin[0])
                && chemin[1] == ':'
                && chemin[2] is '\\' or '/'
            || chemin.StartsWith(@"\\");

        if (!entier && chemin.Contains(':'))
        {
            return null; // steam://, xbox://
        }

        if (entier && !OperatingSystem.IsWindows())
        {
            return null;
        }

        if (!entier)
        {
            // « ..\Emulateurs » reste reconnu par son nom, même si ce dossier a été déplacé depuis.
            var parties = new List<string> { "" };

            foreach (var partie in chemin.Split('\\', '/'))
            {
                if (partie is "" or ".")
                {
                    continue;
                }

                if (partie != "..")
                {
                    parties.Add(partie);
                    continue;
                }

                if (parties.Count == 0)
                {
                    break;
                }

                parties.RemoveAt(parties.Count - 1);
            }

            foreach (var (nom, dossier) in Racines)
            {
                if (
                    parties.Count > 1
                    && (
                        parties[0].Equals(nom, StringComparison.OrdinalIgnoreCase)
                        || parties[0].Equals(Path.GetFileName(dossier), StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    return string.Join('/', parties.Skip(1).Prepend(nom));
                }
            }
        }

        return CheminRelatif(
            Path.GetFullPath(
                entier ? chemin : Path.Combine(config.Place(Emplacements.LaunchBox), chemin.Replace('\\', '/'))
            )
        );
    }

    /// <summary>
    /// Résout un chemin sans tenir compte de la casse, et renvoie celle du disque (le conteneur est sous Linux).
    /// </summary>
    FileInfo? Trouver(string relatif)
    {
        var parties = relatif.Split('/');
        var courant = Racines.First(racine => racine.Name == parties[0]).Dir;

        foreach (var partie in parties.Skip(1))
        {
            if (!Directory.Exists(courant))
            {
                return null;
            }

            var correspondance = Directory
                .EnumerateFileSystemEntries(courant)
                .Where(dossier => Path.GetFileName(dossier).Equals(partie, StringComparison.OrdinalIgnoreCase))
                .MaxBy(dossier => Path.GetFileName(dossier) == partie);

            if (correspondance is null)
            {
                return null;
            }

            courant = correspondance;
        }

        return File.Exists(courant) ? new FileInfo(courant) : null;
    }

    /// <summary>Chemin partagé d'un fichier, ou null s'il est hors des dossiers partagés.</summary>
    string? CheminRelatif(string chemin)
    {
        foreach (var (nom, dossier) in Racines)
        {
            if (ConfigurationServeur.Under(dossier, chemin) is { } relatif && relatif != ".")
            {
                return nom + "/" + relatif;
            }
        }

        return null;
    }

    FichierJeu Entree(FileInfo fichier) =>
        new(
            CheminRelatif(fichier.FullName)!,
            fichier.Length,
            new DateTimeOffset(fichier.LastWriteTimeUtc).ToUnixTimeMilliseconds()
        );

    static IEnumerable<FileInfo> ParcourirDossier(DirectoryInfo dossier, Func<DirectoryInfo, bool>? ignorer = null)
    {
        foreach (var fichier in dossier.EnumerateFiles())
        {
            if (!fichier.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                yield return fichier;
            }
        }

        foreach (var dossierVoulu in dossier.EnumerateDirectories())
        {
            if (dossierVoulu.Attributes.HasFlag(FileAttributes.ReparsePoint) || ignorer?.Invoke(dossierVoulu) == true)
            {
                continue;
            }

            foreach (var fichierCourant in ParcourirDossier(dossierVoulu, ignorer))
            {
                yield return fichierCourant;
            }
        }
    }

    List<FileInfo> FichiersDuJeu(FileInfo principal)
    {
        var parties = CheminRelatif(principal.FullName)!.Split('/');
        // Émulateur/Roms/Jeu/… ou, dans le dossier de jeux, Console/Jeu/…
        int roms;

        if (parties[0] == NomJeux)
        {
            roms = 1;
        }
        else
        {
            roms = Array.FindIndex(parties, partie => partie.Equals("Roms", StringComparison.OrdinalIgnoreCase));
        }

        // « Roms/Wii/jeu.iso » : « Wii » est le dossier de la console, pas celui du jeu.
        if (
            parties[0] != NomJeux
            && roms >= 0
            && roms + 2 < parties.Length
            && ConsolesConnues.Trouver(parties[roms + 1]) is not null
        )
        {
            roms++;
        }

        // Jeu rangé dans son propre sous-dossier : tout le sous-dossier.
        if (roms >= 0 && roms + 2 < parties.Length)
        {
            return
            [
                .. ParcourirDossier(
                    new DirectoryInfo(
                        Path.Combine([
                            Racines.First(racine => racine.Name == parties[0]).Dir,
                            .. parties[1..(roms + 2)],
                        ])
                    )
                ),
            ];
        }

        return FichiersVoisins(principal);
    }

    /// <summary>Un jeu rangé parmi d'autres : les fichiers du même nom, et ceux que cite un .cue ou un .m3u.</summary>
    static List<FileInfo> FichiersVoisins(FileInfo principal)
    {
        var fichiers = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase)
        {
            [principal.FullName] = principal,
        };

        var racineNom = Path.GetFileNameWithoutExtension(principal.Name);

        foreach (var fichier in principal.Directory!.EnumerateFiles())
        {
            if (Path.GetFileNameWithoutExtension(fichier.Name).Equals(racineNom, StringComparison.OrdinalIgnoreCase))
            {
                fichiers[fichier.FullName] = fichier;
            }
        }

        foreach (
            var fichierCourant in fichiers
                .Values.Where(fichierVoulu => fichierVoulu.Extension.ToLowerInvariant() is ".cue" or ".m3u")
                .ToList()
        )
        {
            foreach (var reference in ChercheurRoms.LireReferences(fichierCourant))
            {
                var fichierVoulu = new FileInfo(Path.Combine(fichierCourant.DirectoryName!, reference));

                if (fichierVoulu.Exists)
                {
                    fichiers[fichierVoulu.FullName] = fichierVoulu;
                }
            }
        }

        return [.. fichiers.Values];
    }

    /// <summary>
    /// Parent, BIOS et puces d'un jeu MAME, rangés à côté de lui. Rien si la liste des jeux de MAME n'est pas installée.
    /// </summary>
    List<FileInfo> FichiersNecessairesMame(FileInfo principal)
    {
        var fichiers = new List<FileInfo>();
        var jeu = outils?.Arcade(principal.Name);

        if (jeu is null)
        {
            return fichiers;
        }

        foreach (var fichier in principal.Directory!.EnumerateFiles())
        {
            var ensemble = Path.GetFileNameWithoutExtension(fichier.Name).ToLowerInvariant();

            if (jeu.Needs.Contains(ensemble))
            {
                fichiers.Add(fichier);
            }
        }

        return fichiers;
    }

    public static string MediaKey(string titre) => BadChars().Replace(titre, "_").Trim().ToLowerInvariant();

    /// <summary>
    /// Images d'une console, par clé de titre. Chaque liste est triée : type préféré d'abord, puis région, puis numéro.
    /// </summary>
    Dictionary<string, List<string>> IndexDesVisuels(
        string plateforme,
        string[] types,
        string emplacement = Emplacements.Images,
        string[]? extensions = null
    )
    {
        const int pointsParType = 100;
        const int pointsRegionInconnue = 50;

        var trouves = new Dictionary<string, List<(int Rang, string Chemin)>>();
        var dossierPlateforme = Path.Combine(config.Place(emplacement), BadChars().Replace(plateforme, "_"));
        var extensionsVoulues = extensions ?? ExtensionsImage;

        for (var type = 0; type < types.Length; type++)
        {
            var dossier = new DirectoryInfo(Path.Combine(dossierPlateforme, types[type]));

            if (!dossier.Exists)
            {
                continue;
            }

            foreach (var fichier in ParcourirDossier(dossier))
            {
                if (
                    !extensionsVoulues.Contains(fichier.Extension.ToLowerInvariant())
                    || config.IsHidden(fichier.FullName)
                )
                {
                    continue;
                }

                var region = Path.GetRelativePath(dossier.FullName, fichier.DirectoryName!).ToLowerInvariant();
                var rangRegion = Array.IndexOf(Regions, region == "." ? "" : region);

                if (rangRegion < 0)
                {
                    rangRegion = pointsRegionInconnue;
                }

                var cle = CleDuFichier(fichier);

                if (!trouves.TryGetValue(cle, out var images))
                {
                    images = [];
                    trouves[cle] = images;
                }

                images.Add((type * pointsParType + rangRegion, fichier.FullName));
            }
        }

        return trouves.ToDictionary(paire => paire.Key, paire => TrierParRang(paire.Value));
    }

    static List<string> TrierParRang(List<(int Rang, string Chemin)> images)
    {
        return images
            .OrderBy(image => image.Rang)
            .ThenBy(image => image.Chemin, StringComparer.Ordinal)
            .Select(image => image.Chemin)
            .ToList();
    }

    [GeneratedRegex(@"[\\/:*?""<>|']")]
    private static partial Regex BadChars();

    [GeneratedRegex(@"-\d{2}$")]
    private static partial Regex Numbered();
}
