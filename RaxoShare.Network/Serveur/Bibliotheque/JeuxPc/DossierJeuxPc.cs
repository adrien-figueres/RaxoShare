using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Jeux PC des dossiers partagés de type « Jeux », reconnus à leurs programmes. Ces dossiers sont seulement lus, et rien n'y est exécuté.
/// Le parcours se fait en arrière-plan : un grand disque ne bloque pas le catalogue.</summary>
public sealed partial class DossierJeuxPc
{
    const int MaxProfondeur = 6;
    const int MaxJeux = 3000;
    const int MaxProgrammes = 40;

    static readonly TimeSpan Recent = TimeSpan.FromMinutes(5);

    static readonly EnumerationOptions Ici = new()
    {
        MatchCasing = MatchCasing.CaseInsensitive,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
    };

    readonly ConfigurationServeur _config;
    readonly JaquettesDessinees _jaquettes;
    readonly ILogger<DossierJeuxPc> _journal;
    readonly Lock _verrou = new();
    readonly Dictionary<string, (long Stamp, InfosProgramme? Info)> _connus = [];
    List<JeuDossier> _jeux = [];
    string _pour = "";
    DateTime _releveA;
    Task? _travail;

    public DossierJeuxPc(ConfigurationServeur config, JaquettesDessinees jaquettes, ILogger<DossierJeuxPc> journal)
    {
        _config = config;
        _jaquettes = jaquettes;
        _journal = journal;
    }

    /// <summary>Change quand la liste change : le catalogue sait alors qu'il doit se reconstruire.</summary>
    public int Version { get; private set; }

    public bool Scanning
    {
        get
        {
            lock (_verrou)
            {
                return _travail is { IsCompleted: false };
            }
        }
    }

    /// <summary>
    /// Dernière liste connue. Relance le parcours si elle date ou si les dossiers de jeux ont changé.
    /// </summary>
    public List<JeuDossier> Get()
    {
        var dossiers = _config.DossiersDeJeux();
        var signature = Signer(dossiers);

        lock (_verrou)
        {
            if (_pour != signature)
            {
                _jeux = [];
                _releveA = default;
                _pour = signature;
                Version++;
            }

            if (dossiers.Count > 0 && DateTime.UtcNow - _releveA > Recent)
            {
                Refresh();
            }

            return _jeux;
        }
    }

    static string Signer(List<ConfigurationServeur.DossierDeJeux> dossiers)
    {
        return string.Join('|', dossiers);
    }

    public Task Refresh()
    {
        lock (_verrou)
        {
            if (_travail is { IsCompleted: false })
            {
                return _travail;
            }

            _releveA = DateTime.UtcNow;
            _travail = Task.Run(Parcourir);

            return _travail;
        }
    }

    void Parcourir()
    {
        var dossiers = _config.DossiersDeJeux();
        var signature = Signer(dossiers);
        var jeux = new List<JeuDossier>();

        foreach (var dossier in dossiers.Where(dossier => Directory.Exists(dossier.Chemin)))
        {
            try
            {
                jeux.AddRange(Balayer(dossier, MaxJeux - jeux.Count));
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
            {
                _journal.LogWarning("Dossier de jeux illisible : {Message}", erreur.Message);
            }
        }

        var liste = jeux
            .DistinctBy(jeu => jeu.Dir)
            .OrderBy(jeu => jeu.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        lock (_verrou)
        {
            // Les dossiers ont changé pendant le parcours : le suivant s'en chargera.
            if (_pour != "" && _pour != signature)
            {
                _releveA = default;
                return;
            }

            _pour = signature;

            if (SontIdentiques(_jeux, liste))
            {
                return;
            }

            _jeux = liste;
            Version++;
        }

        _journal.LogInformation("Dossiers de jeux : {Count} jeux PC trouvés", liste.Count);
    }

    /// <summary>Jeu qui contient ce fichier ou ce dossier, ou null.</summary>
    public JeuDossier? Contenant(string chemin)
    {
        return Get().FirstOrDefault(jeu => ConfigurationServeur.Under(jeu.Dir, chemin) is not null);
    }

    static bool SontIdentiques(List<JeuDossier> premiers, List<JeuDossier> seconds)
    {
        static string Resumer(JeuDossier jeu)
        {
            var modifie = jeu.Files.Count > 0 ? jeu.Files.Max(fichier => fichier.LastWriteTimeUtc) : default;

            return string.Join(
                '|',
                jeu.Id,
                jeu.Title,
                jeu.Exe,
                jeu.Year,
                jeu.Hidden,
                jeu.OuvertATous,
                jeu.LocalCover,
                jeu.DrawnCover,
                jeu.Files.Count,
                jeu.Size,
                modifie.Ticks
            );
        }

        return premiers.Select(Resumer).SequenceEqual(seconds.Select(Resumer));
    }

    // ---------- détection ----------
    /// <summary>Programmes qui accompagnent un jeu sans être le jeu.</summary>
    [GeneratedRegex(
        @"unins|setup|install|crash|redist|vc_?red|dxwebsetup|dotnet|directx|oalinst|physx|prereq|touchup|cleanup|report|updat|patch|helper|cefprocess|subprocess|webview|easyanticheat|^eac|^be(service|client)|battleye|benchmark|dedicated|server|editor|^ue\d?|shadercompile|config|settings|^ffmpeg|^7z|^unrar|^python|^java|^node|activat|register|quicksfv|language|^dxdiag|^notification|elevat",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex Side();

    /// <summary>Dossiers techniques : ils appartiennent au jeu qui les contient.</summary>
    [GeneratedRegex(
        @"^(_?bin(ary|aries)?(32|64)?|win(32|64|dows)?|x(86|64)|system(32|64)?|engine|game|release|retail|data|content|app|build|client|exe|program|shipping|mono.*|support|tools?|_?redist.*|_?commonredist|__installer|directx|extras?|bonus|_bonus|plugins?|mods?|dlcs?|launcher)$",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex Technical();

    sealed class Node(DirectoryInfo dossier)
    {
        public readonly DirectoryInfo Dir = dossier;
        public readonly List<FileInfo> Programs = [];
        public readonly List<Node> Children = [];
        public bool Any => Programs.Count > 0 || Children.Any(noeud => noeud.Any);
        public IEnumerable<FileInfo> All => Programs.Concat(Children.SelectMany(noeud => noeud.All));
    }

    static Node Look(DirectoryInfo dossier, int profondeur)
    {
        var noeud = new Node(dossier);

        noeud.Programs.AddRange(
            dossier
                .EnumerateFiles("*.exe", Ici)
                .Where(fichier =>
                    fichier.Extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) && fichier.Length > 1024
                )
        );

        if (profondeur < MaxProfondeur)
        {
            noeud.Children.AddRange(
                dossier
                    .EnumerateDirectories("*", Ici)
                    .Where(dossierCourant => !dossierCourant.Name.StartsWith('.'))
                    .Select(dossierCourant => Look(dossierCourant, profondeur + 1))
            );
        }

        return noeud;
    }

    /// <summary>Un dossier est un jeu s'il contient un programme, directement ou dans ses dossiers techniques.
    /// S'il contient plusieurs jeux rangés chacun dans leur dossier (« Aventure », « Courses »), c'est une catégorie : on descend.</summary>
    static IEnumerable<Node> ListerJeux(Node noeud, int profondeur)
    {
        if (!noeud.Any)
        {
            yield break;
        }

        var aDesProgrammes = noeud.Programs.Any(fichier =>
            !Side().IsMatch(Path.GetFileNameWithoutExtension(fichier.Name))
        );

        var interieur = noeud
            .Children.Where(noeudCourant =>
                noeudCourant.Any
                && !Technical().IsMatch(noeudCourant.Dir.Name)
                && noeudCourant.All.Any(fichier => !Side().IsMatch(Path.GetFileNameWithoutExtension(fichier.Name)))
            )
            .ToList();

        var technique = noeud.Children.Any(noeudCourant =>
            noeudCourant.Any && Technical().IsMatch(noeudCourant.Dir.Name)
        );

        if (
            profondeur < 3
            && !aDesProgrammes
            && !technique
            && interieur.Count > 1
        )
        {
            foreach (var jeu in interieur.SelectMany(noeudCourant => ListerJeux(noeudCourant, profondeur + 1)))
            {
                yield return jeu;
            }

            yield break;
        }

        yield return noeud;
    }

    List<JeuDossier> Balayer(ConfigurationServeur.DossierDeJeux dossier, int maximum)
    {
        var corrections = _config.Current.GameEdits;
        var jeux = new List<JeuDossier>();

        var candidats = new DirectoryInfo(dossier.Chemin)
            .EnumerateDirectories("*", Ici)
            .Where(sousDossier => !sousDossier.Name.StartsWith('.'))
            .OrderBy(sousDossier => sousDossier.Name, StringComparer.OrdinalIgnoreCase)
            .SelectMany(sousDossier => ListerJeux(Look(sousDossier, 1), 1));

        foreach (var candidat in candidats)
        {
            if (jeux.Count >= maximum)
            {
                break;
            }

            try
            {
                if (Decrire(dossier, candidat, corrections) is { } jeu)
                {
                    jeux.Add(jeu);
                }
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
            {
                _journal.LogWarning("Dossier de jeu ignoré : {Message}", erreur.Message);
            }
        }

        return jeux;
    }

    InfosProgramme? Informations(FileInfo fichier)
    {
        var horodatage = fichier.LastWriteTimeUtc.Ticks ^ fichier.Length;

        lock (_connus)
        {
            if (_connus.TryGetValue(fichier.FullName, out var connu) && connu.Stamp == horodatage)
            {
                return connu.Info;
            }
        }

        var infos = LecteurProgramme.Read(fichier.FullName);

        lock (_connus)
        {
            if (_connus.Count > 20000)
            {
                _connus.Clear();
            }

            _connus[fichier.FullName] = (horodatage, infos);
        }

        return infos;
    }

    public static string IdOf(string dossier) =>
        "pc-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(dossier)))[..20];

    static string CheminRelatif(string racine, string entier) =>
        Path.GetRelativePath(racine, entier).Replace('\\', '/');

    JeuDossier? Decrire(
        ConfigurationServeur.DossierDeJeux dossier,
        Node noeud,
        Dictionary<string, ModificationJeuPc> corrections
    )
    {
        var relatif = CheminRelatif(dossier.Chemin, noeud.Dir.FullName);
        var id = IdOf(dossier.Prefixe + relatif);
        var correction = corrections.GetValueOrDefault(id);
        var nom = CleanTitle(noeud.Dir.Name);

        var programmes = noeud
            .All
            .Select(fichier => (File: fichier, Pe: Informations(fichier)))
            .Where(programme => programme.Pe is not null)
            .Select(programme =>
                (programme.File, Pe: programme.Pe!, Score: Score(noeud.Dir, nom, programme.File, programme.Pe!))
            )
            .OrderByDescending(programme => programme.Score)
            .ThenBy(programme => programme.File.FullName.Length)
            .ThenBy(programme => programme.File.FullName, StringComparer.Ordinal)
            .Take(MaxProgrammes)
            .ToList();

        if (programmes.Count == 0)
        {
            return null;
        }

        static bool EstAccessoire(FileInfo fichier)
        {
            return Side().IsMatch(Path.GetFileNameWithoutExtension(fichier.Name));
        }

        // Un dossier où ne se trouvent que des installateurs ou des outils n'est pas un jeu, sauf si quelqu'un l'a
        // corrigé à la main.
        if (correction is null && EstAccessoire(programmes[0].File))
        {
            return null;
        }

        var chemins = programmes
            .Select(programme => CheminRelatif(noeud.Dir.FullName, programme.File.FullName))
            .ToList();

        var rang = correction?.Exe is null ? 0 : Math.Max(0, chemins.IndexOf(correction.Exe));
        var (principal, programmeCourant, _) = programmes[rang];

        // Le programme choisi n'a pas toujours d'icône : celle d'un autre programme du jeu convient.
        var icone = programmeCourant.Icon
            ?? programmes
                .Where(programme => !EstAccessoire(programme.File))
                .Select(programme => programme.Pe.Icon)
                .FirstOrDefault(image => image is not null);

        var fichiers = ParcourirDossier(noeud.Dir).ToList();
        var titre = correction?.Title ?? BestTitle(nom, programmeCourant.Product, programmeCourant.Description);

        return new JeuDossier(
            id,
            relatif,
            titre,
            AnneeDe(noeud.Dir.Name),
            Fabricant(programmeCourant.Company),
            chemins[rang],
            chemins,
            fichiers,
            JaquetteLocale(noeud.Dir, principal),
            _jaquettes.Draw(titre, icone),
            correction?.Hidden == true,
            correction is not null
        )
        {
            Root = dossier.Chemin,
            OuvertATous = dossier.EstOuvert(relatif),
        };
    }

    /// <summary>
    /// Le jeu lui-même : nom proche du dossier, à la racine, avec une fenêtre, et les fichiers propres aux moteurs
    /// courants à côté.
    /// </summary>
    static double Score(DirectoryInfo jeu, string titre, FileInfo fichier, InfosProgramme programme)
    {
        var racineNom = Path.GetFileNameWithoutExtension(fichier.Name);
        var profondeur = CheminRelatif(jeu.FullName, fichier.FullName).Count(caractere => caractere == '/');

        double points =
            -4 * profondeur
            + (programme.Gui ? 6 : -4)
            + (programme.Icon is not null ? 4 : 0)
            + Math.Min(6, Math.Log2(fichier.Length / 65536.0 + 1));

        string nomFichier = ServiceVisuels.Plain(racineNom);
        string titreSimple = ServiceVisuels.Plain(titre);

        if (nomFichier.Length > 1 && titreSimple.Length > 1)
        {
            if (nomFichier == titreSimple)
            {
                points += 24;
            }
            else if (
                nomFichier.StartsWith(titreSimple)
                || titreSimple.StartsWith(nomFichier) && nomFichier.Length > 2
            )
            {
                points += 16;
            }
            else if (
                nomFichier.Contains(titreSimple)
                || titreSimple.Contains(nomFichier) && nomFichier.Length > 3
            )
            {
                points += 10;
            }
            else if (Initiales(titre) is { Length: > 1 } initiales && nomFichier == initiales)
            {
                points += 14;
            }
        }

        if (programme.Product is { } nomProduit && ServiceVisuels.Plain(nomProduit) == titreSimple)
        {
            points += 6;
        }

        if (Directory.Exists(Path.Combine(fichier.DirectoryName!, racineNom + "_Data")))
        {
            points += 20; // Unity
        }

        if (Directory.Exists(Path.Combine(fichier.DirectoryName!, racineNom, "Binaries")))
        {
            points += 20; // Unreal : le petit programme à la racine
        }

        if (racineNom.EndsWith("-Shipping", StringComparison.OrdinalIgnoreCase))
        {
            points += 4;
        }

        if (racineNom.Contains("launcher", StringComparison.OrdinalIgnoreCase))
        {
            points -= 6;
        }

        if (Side().IsMatch(racineNom))
        {
            points -= 60;
        }

        if (CheminRelatif(jeu.FullName, fichier.FullName).Split('/')[..^1].Any(dossier => Junk().IsMatch(dossier)))
        {
            points -= 40;
        }

        return points;
    }

    [GeneratedRegex(
        @"redist|installer|directx|support|tools|engine|plugins|mono|extras|bonus",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex Junk();

    static string Initiales(string titre) =>
        string.Concat(
                titre
                    .Split(' ', '-', ':')
                    .Where(mot => mot.Length > 0)
                    .Select(mot => char.IsDigit(mot[0]) ? mot : mot[..1])
            )
            .ToLowerInvariant();

    static IEnumerable<FileInfo> ParcourirDossier(DirectoryInfo dossier)
    {
        var tous = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };

        foreach (var fichier in dossier.EnumerateFiles("*", tous))
        {
            yield return fichier;
        }

        foreach (var dossierCourant in dossier.EnumerateDirectories("*", tous))
        {
            foreach (var fichierCourant in ParcourirDossier(dossierCourant))
            {
                yield return fichierCourant;
            }
        }
    }

    // ---------- titres ----------
    /// <summary>« Mon_Jeu.v1.2.3-build 45 [FR] (2019) » devient « Mon Jeu ».</summary>
    public static string CleanTitle(string dossier)
    {
        var titre = dossier.Contains(' ') ? dossier.Replace('_', ' ') : dossier.Replace('_', ' ').Replace('.', ' ');
        titre = Site().Replace(titre, "");
        titre = Brackets().Replace(titre, " ");

        // « Jeu 1.4 win64 » demande deux passages.
        for (var i = 0; i < 3; i++)
        {
            titre = VersionMark().Replace(titre.TrimEnd(' ', '-', '.', ',', '_', '+'), " ");
        }

        if (!dossier.Contains(' ') && !titre.Contains(' '))
        {
            titre = Camel().Replace(titre, " ");
        }

        titre = Spaces().Replace(titre, " ").Trim(' ', '-', '.', ',');
        return titre.Length > 0 ? titre : dossier;
    }

    [GeneratedRegex(@"\s*[-–]?\s*\b[\w-]+\.(com|net|org|info|io|gg)\b.*$", RegexOptions.IgnoreCase)]
    private static partial Regex Site();

    [GeneratedRegex(@"\([^)]*\)|\[[^\]]*\]|\{[^}]*\}")]
    private static partial Regex Brackets();

    [GeneratedRegex(
        @"\b(v|ver|version|build|update|patch)[ .]?\d[\w. ]*$|\b\d+\.\d+(\.\d+)+\b|(?<=\w )\d+\.\d+\s*$|\b(win(dows)?[ -]?(32|64)?|x64|x86|64[ -]?bit|32[ -]?bit|portable|repack|gog|multi\d*|fr|en|french|english)\s*$",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex VersionMark();

    [GeneratedRegex(@"(?<=[a-zà-ÿ])(?=[A-Z])|(?<=[A-Z][a-zà-ÿ]{2,})(?=\d{1,2}$)")]
    private static partial Regex Camel();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"[(\[]((?:19[89]|20[0-4])\d)[)\]]")]
    private static partial Regex YearMark();

    static string? AnneeDe(string dossier) =>
        YearMark().Match(dossier) is { Success: true } correspondance ? correspondance.Groups[1].Value : null;

    /// <summary>Le nom du dossier est celui que vous avez choisi : il passe avant celui du programme, qui ne sert qu'à mieux l'écrire,
    /// ou à le remplacer quand le dossier ne dit rien (« game », « jeu1 »).</summary>
    public static string BestTitle(string dossier, params string?[] programme)
    {
        var simple = ServiceVisuels.Plain(dossier);

        foreach (
            var nomProduit in programme
                .OfType<string>()
                .Select(nomProduitCourant => Marks().Replace(nomProduitCourant, "").Trim())
                .Where(nomProduitCourant =>
                    nomProduitCourant.Length is > 1 and < 80
                    && !Generic().IsMatch(ServiceVisuels.Plain(nomProduitCourant))
                )
        )
        {
            if (
                ServiceVisuels.Plain(nomProduit) == simple && nomProduit.Any(char.IsLower)
                || Generic().IsMatch(simple)
            )
            {
                return nomProduit;
            }
        }

        return dossier;
    }

    [GeneratedRegex("[®™©]")]
    private static partial Regex Marks();

    [GeneratedRegex(
        @"^(jeu|game|games|nouveaudossier|newfolder|dossier|app|application|bootstrappackagedgame|unity(player)?|unrealengine|microsoft\w*operatingsystem|launcher|setup|windows|main|exe|bin|release|build)?\d*$"
    )]
    private static partial Regex Generic();

    static string? Fabricant(string? editeur)
    {
        if (
            editeur is null
            || editeur.Contains("://")
            || Regex.IsMatch(
                editeur,
                "^(microsoft|unity technologies|epic games|default ?company|my ?company|valve)",
                RegexOptions.IgnoreCase
            )
        )
        {
            return null;
        }

        return Marks().Replace(editeur, "").Trim();
    }

    // ---------- jaquette rangée avec le jeu ----------
    static readonly string[] NomsJaquettes =
    [
        "cover",
        "boxart",
        "box",
        "jaquette",
        "poster",
        "affiche",
        "folder",
        "grid",
        "front",
    ];

    static readonly string[] ExtensionsImage = [".jpg", ".jpeg", ".png", ".webp"];

    static string? JaquetteLocale(DirectoryInfo dossier, FileInfo principal)
    {
        var images = dossier
            .EnumerateFiles("*", Ici)
            .Where(fichier =>
                ExtensionsImage.Contains(fichier.Extension.ToLowerInvariant())
                && fichier.Length is > 2048 and < 40 << 20
            )
            .ToList();

        foreach (var nom in NomsJaquettes.Append(Path.GetFileNameWithoutExtension(principal.Name)).Append(dossier.Name))
        {
            if (
                images.FirstOrDefault(fichier =>
                    fichier.Name.Split('.')[0].Equals(nom, StringComparison.OrdinalIgnoreCase)
                    || Path.GetFileNameWithoutExtension(fichier.Name).Equals(nom, StringComparison.OrdinalIgnoreCase)
                ) is
                { } trouve
            )
            {
                return trouve.FullName;
            }
        }

        return null;
    }

    // ---------- corrections ----------
    public JeuDossier? Find(string id) => Get().FirstOrDefault(jeu => jeu.Id == id);

    public async Task EditAsync(string id, ModificationJeuPc modification)
    {
        var jeu = Find(id) ?? throw new RefusException("Jeu inconnu. Relancez la recherche.", 404);
        var titre = modification.Title?.Trim();

        if (titre is { Length: > 120 })
        {
            throw new RefusException("Titre trop long (120 caractères au maximum).");
        }

        if (modification.Exe is not null && !jeu.Programs.Contains(modification.Exe))
        {
            throw new RefusException("Ce programme n'est pas dans le dossier du jeu.");
        }

        string? titreModifie;

        if (
            string.IsNullOrEmpty(titre)
            || !jeu.Edited && titre == jeu.Title
        )
        {
            titreModifie = null;
        }
        else
        {
            titreModifie = titre;
        }

        var suivant = new ModificationJeuPc(
            titreModifie,
            !jeu.Edited && modification.Exe == jeu.Exe ? null : modification.Exe,
            modification.Hidden
        );

        _config.Update(donnees =>
        {
            var tous = new Dictionary<string, ModificationJeuPc>(donnees.GameEdits);

            if (suivant == new ModificationJeuPc(null, null, false))
            {
                tous.Remove(id);
            }
            else
            {
                tous[id] = suivant;
            }

            return donnees with
            {
                GameEdits = tous,
            };
        });

        await Rescan();
    }

    /// <summary>
    /// Parcourt de nouveau les dossiers de jeux, même si un parcours vient de commencer avec les anciens réglages.
    /// </summary>
    public async Task Rescan()
    {
        Task? precedent;

        lock (_verrou)
        {
            precedent = _travail;
        }

        if (precedent is not null)
        {
            await precedent;
        }

        await Refresh();
    }
}
