using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Cherche les jeux de console dans un dossier. La console vient du nom d'un dossier (« PS2 », « Super Nintendo »),
/// sinon de l'extension du fichier et de l'émulateur à côté duquel il est rangé. Rien n'est modifié.
/// </summary>
public static partial class ChercheurRoms
{
    const int ProfondeurMaximale = 6;
    const string NomDossierRoms = "Roms";
    const string ExtensionArchive = ".zip";

    static readonly EnumerationOptions Options = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden,
    };

    /// <summary>Un fichier qui lance un jeu, et la place de son format parmi ceux de la console.</summary>
    sealed record Lanceur(FileInfo Fichier, ConsoleReconnue Console, int Rang);

    // ---------- lecture du disque ----------
    public static List<FileInfo> Fichiers(DirectoryInfo dossier)
    {
        return dossier.EnumerateFiles("*", Options).OrderBy(fichier => fichier.Name, StringComparer.Ordinal).ToList();
    }

    public static List<DirectoryInfo> SousDossiers(DirectoryInfo dossier)
    {
        return dossier
            .EnumerateDirectories("*", Options)
            .Where(sousDossier => !sousDossier.Name.StartsWith('.'))
            .OrderBy(sousDossier => sousDossier.Name, StringComparer.Ordinal)
            .ToList();
    }

    public static bool EstDossierDeRoms(DirectoryInfo dossier)
    {
        return dossier.Name.Equals(NomDossierRoms, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Numéro qui reste le même tant que l'élément garde son chemin.</summary>
    public static string Numero(string prefixe, string chemin)
    {
        var empreinte = SHA256.HashData(Encoding.UTF8.GetBytes(chemin.ToLowerInvariant()));

        return prefixe + Convert.ToHexStringLower(empreinte)[..20];
    }

    // ---------- recherche ----------
    /// <summary>Consoles : celles de l'émulateur voisin, s'il y en a un.</summary>
    public static List<RomTrouvee> Chercher(DirectoryInfo dossier, List<string> consoles)
    {
        var possibles = new List<ConsoleReconnue>();
        var roms = new List<RomTrouvee>();

        foreach (var nom in consoles)
        {
            var console = ConsolesConnues.Trouver(nom);

            if (console is not null && !possibles.Contains(console))
            {
                possibles.Add(console);
            }
        }

        Parcourir(dossier, ConsolesConnues.Trouver(dossier.Name), possibles, 0, roms);

        return roms;
    }

    static void Parcourir(
        DirectoryInfo dossier,
        ConsoleReconnue? console,
        List<ConsoleReconnue> possibles,
        int profondeur,
        List<RomTrouvee> roms
    )
    {
        if (profondeur > ProfondeurMaximale)
        {
            return;
        }

        foreach (var lanceur in ChoisirLanceurs(dossier, console, possibles))
        {
            var titre = Titre(Path.GetFileNameWithoutExtension(lanceur.Fichier.Name), true);
            roms.Add(new RomTrouvee(titre, lanceur.Console.Nom, lanceur.Fichier, null));
        }

        foreach (var sousDossier in SousDossiers(dossier))
        {
            var consoleDuDossier = ConsolesConnues.Trouver(sousDossier.Name);

            if (consoleDuDossier is not null)
            {
                Parcourir(sousDossier, consoleDuDossier, possibles, profondeur + 1, roms);
                continue;
            }

            var jeu = LireDossierDeJeu(sousDossier, console, possibles);

            if (jeu is not null)
            {
                roms.Add(jeu);
                continue;
            }

            Parcourir(sousDossier, console, possibles, profondeur + 1, roms);
        }
    }

    /// <summary>Jeu rangé seul dans ce dossier, ou null s'il n'y en a pas, ou s'il y en a plusieurs.</summary>
    static RomTrouvee? LireDossierDeJeu(
        DirectoryInfo dossier,
        ConsoleReconnue? console,
        List<ConsoleReconnue> possibles
    )
    {
        var titre = Titre(dossier.Name, false);
        var installe = LireJeuInstalle(dossier, titre);

        if (installe is not null)
        {
            return installe;
        }

        var lanceurs = ChoisirLanceurs(dossier, console, possibles);
        var titres = new HashSet<string>();

        foreach (var lanceur in lanceurs)
        {
            // Les disques d'un même jeu comptent pour un seul.
            titres.Add(Titre(Path.GetFileNameWithoutExtension(lanceur.Fichier.Name), false).ToLowerInvariant());
        }

        if (titres.Count != 1)
        {
            return null;
        }

        return new RomTrouvee(titre, lanceurs[0].Console.Nom, lanceurs[0].Fichier, dossier);
    }

    /// <summary>Jeux PS3 et Wii U déjà décompressés : le programme est à une place fixe.</summary>
    static RomTrouvee? LireJeuInstalle(DirectoryInfo dossier, string titre)
    {
        var programmePs3 = new FileInfo(Path.Combine(dossier.FullName, "PS3_GAME", "USRDIR", "EBOOT.BIN"));
        var codeWiiU = new DirectoryInfo(Path.Combine(dossier.FullName, "code"));

        if (programmePs3.Exists)
        {
            return new RomTrouvee(titre, "Sony Playstation 3", programmePs3, dossier);
        }

        if (!codeWiiU.Exists)
        {
            return null;
        }

        foreach (var fichier in Fichiers(codeWiiU))
        {
            if (fichier.Extension.Equals(".rpx", StringComparison.OrdinalIgnoreCase))
            {
                return new RomTrouvee(titre, "Nintendo Wii U", fichier, dossier);
            }
        }

        return null;
    }

    // ---------- choix du fichier à lancer ----------
    /// <summary>
    /// Fichiers qui lancent un jeu, le meilleur format d'abord. Les pistes citées par un .cue ou un .m3u, les mises à
    /// jour et les contenus supplémentaires n'en sont pas.
    /// </summary>
    static List<Lanceur> ChoisirLanceurs(
        DirectoryInfo dossier,
        ConsoleReconnue? console,
        List<ConsoleReconnue> possibles
    )
    {
        var fichiers = Fichiers(dossier);
        var cites = ReunirFichiersCites(fichiers);
        var retenus = new Dictionary<string, Lanceur>();

        foreach (var fichier in fichiers)
        {
            if (cites.Contains(fichier.Name) || EstComplement(fichier.Name))
            {
                continue;
            }

            var extension = fichier.Extension.ToLowerInvariant();
            var consoleDuFichier = TrouverConsole(extension, console, possibles);

            if (consoleDuFichier is null)
            {
                continue;
            }

            var nom = Path.GetFileNameWithoutExtension(fichier.Name).ToLowerInvariant();
            var rang = Rang(consoleDuFichier, extension);
            var connu = retenus.GetValueOrDefault(nom);

            // Le même jeu en deux formats : un seul est gardé.
            if (connu is null || rang < connu.Rang)
            {
                retenus[nom] = new Lanceur(fichier, consoleDuFichier, rang);
            }
        }

        return retenus
            .Values.OrderBy(lanceur => lanceur.Rang)
            .ThenBy(lanceur => lanceur.Fichier.Name, StringComparer.Ordinal)
            .ToList();
    }

    static int Rang(ConsoleReconnue console, string extension)
    {
        var rang = Array.IndexOf(console.Extensions, extension);

        if (rang < 0)
        {
            return console.Extensions.Length;
        }

        return rang;
    }

    static ConsoleReconnue? TrouverConsole(
        string extension,
        ConsoleReconnue? console,
        List<ConsoleReconnue> possibles
    )
    {
        if (console is not null)
        {
            if (extension == ExtensionArchive || console.Extensions.Contains(extension))
            {
                return console;
            }

            return null;
        }

        // Une archive ne dit rien de son contenu : il faut un émulateur qui ne sert qu'à une console.
        if (extension == ExtensionArchive)
        {
            if (possibles.Count == 1)
            {
                return possibles[0];
            }

            return null;
        }

        if (possibles.Count > 0)
        {
            return possibles.Find(possible => possible.Extensions.Contains(extension));
        }

        var candidates = ConsolesConnues.Toutes.Where(connue => connue.Extensions.Contains(extension)).ToList();

        // « .iso » convient à plusieurs consoles : sans autre indice, le jeu n'est pas proposé.
        if (candidates.Count == 1)
        {
            return candidates[0];
        }

        return null;
    }

    static HashSet<string> ReunirFichiersCites(List<FileInfo> fichiers)
    {
        var cites = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var fichier in fichiers)
        {
            foreach (var reference in LireReferences(fichier))
            {
                if (!reference.Equals(fichier.Name, StringComparison.OrdinalIgnoreCase))
                {
                    cites.Add(reference);
                }
            }
        }

        return cites;
    }

    /// <summary>
    /// Fichiers cités par un .cue ou un .m3u. Seulement leur nom : pas de sortie du dossier possible par « .. ».
    /// </summary>
    public static List<string> LireReferences(FileInfo fichier)
    {
        var references = new List<string>();

        if (fichier.Extension.Equals(".cue", StringComparison.OrdinalIgnoreCase))
        {
            foreach (Match correspondance in FichierDeCue().Matches(File.ReadAllText(fichier.FullName)))
            {
                references.Add(NomSeul(correspondance.Groups[1].Value));
            }
        }
        else if (fichier.Extension.Equals(".m3u", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var ligne in File.ReadAllLines(fichier.FullName))
            {
                var reference = ligne.Trim();

                if (reference.Length > 0 && reference[0] != '#')
                {
                    references.Add(NomSeul(reference));
                }
            }
        }

        return references;
    }

    static string NomSeul(string chemin)
    {
        return Path.GetFileName(chemin.Replace('\\', '/'));
    }

    /// <summary>Mise à jour ou contenu supplémentaire, qui ne se lance pas seul.</summary>
    static bool EstComplement(string nom)
    {
        var numeroSwitch = NumeroSwitch().Match(nom);

        // Sur Switch, le numéro d'un jeu finit par 000 ; les autres sont des compléments.
        if (numeroSwitch.Success && !numeroSwitch.Groups[1].Value.EndsWith("000"))
        {
            return true;
        }

        return Complement().IsMatch(nom);
    }

    // ---------- titres ----------
    /// <summary>
    /// « Legend of Zelda, The - Link (Europe) [!] » devient « The Legend of Zelda - Link ». AvecDisque garde le numéro
    /// du disque, pour distinguer ceux d'un même jeu.
    /// </summary>
    public static string Titre(string nom, bool avecDisque)
    {
        var disque = Disque().Match(nom);
        var titre = nom;

        if (!nom.Contains(' '))
        {
            titre = nom.Replace('_', ' ').Replace('.', ' ');
        }

        // « _ » remplace souvent les deux-points, interdits par Windows.
        titre = titre.Replace("_ ", ": ");
        titre = Parentheses().Replace(titre, " ");
        titre = Espaces().Replace(titre, " ").Trim(' ', '-', ',');

        var article = ArticleRejete().Match(titre);

        if (article.Success)
        {
            titre = article.Groups[1].Value + " " + titre.Remove(article.Index, article.Length);
        }

        if (titre == "")
        {
            return nom;
        }

        if (avecDisque && disque.Success)
        {
            titre += $" (disque {disque.Groups[1].Value})";
        }

        return titre;
    }

    [GeneratedRegex("FILE\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex FichierDeCue();

    [GeneratedRegex(@"\[(0100[0-9A-F]{12})\]", RegexOptions.IgnoreCase)]
    private static partial Regex NumeroSwitch();

    [GeneratedRegex(@"[(\[](update|upd|dlc|[^)\]]*\bdlc unlocker)[)\]]", RegexOptions.IgnoreCase)]
    private static partial Regex Complement();

    [GeneratedRegex(@"[(\[](?:disc|disk|disque|cd)\s*(\d+)[^)\]]*[)\]]", RegexOptions.IgnoreCase)]
    private static partial Regex Disque();

    [GeneratedRegex(@"\([^)]*\)|\[[^\]]*\]")]
    private static partial Regex Parentheses();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Espaces();

    [GeneratedRegex(@",\s*(The|Les|Le|La|An|A)(?=$|\s+-|:)", RegexOptions.IgnoreCase)]
    private static partial Regex ArticleRejete();
}
