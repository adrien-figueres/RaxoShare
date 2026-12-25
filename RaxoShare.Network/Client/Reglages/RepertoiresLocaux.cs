using System.Runtime.InteropServices;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>
/// Répertoires choisis sur ce PC, un par type de contenu. Sans choix, les jeux suivent le dossier principal et les
/// fichiers copiés vont dans Téléchargements.
/// </summary>
public sealed class RepertoiresLocaux(string racine, IReadOnlyDictionary<string, string>? choisis = null)
{
    public const string Games = "games";
    public const string Emulators = "emulators";
    public const string Images = "images";
    public const string Videos = "videos";
    public const string Music = "music";
    public const string Documents = "documents";
    public const string Captures = "captures";
    public const string Cache = "cache";

    public static readonly TypeContenu[] All =
    [
        new(Games, "Jeux et ROM", "Les jeux installés depuis le Store", "Jeux"),
        new(Emulators, "Émulateurs", "Leurs programmes, réglages et sauvegardes", "Émulateurs"),
        new(Images, "Images", "Les photos et images téléchargées", "Images"),
        new(Videos, "Vidéos", "Les films et vidéos téléchargés", "Vidéos"),
        new(Music, "Musique", "Les morceaux et albums téléchargés", "Musique"),
        new(Documents, "Fichiers", "Documents, archives et tout le reste", "Fichiers"),
        new(Captures, "Captures", "Les captures prises en jeu avec Ctrl+F12", "Captures"),
        new(Cache, "Jeux décompressés", "Copies de travail des jeux livrés en archive", "Cache"),
    ];

    const string DossierReserve = "RaxoShare Installations";

    static string Telechargements =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "RaxoShare");

    public string Root { get; } = Path.GetFullPath(racine);

    /// <summary>Répertoire choisi pour ce type, ou null s'il garde celui d'origine.</summary>
    public string? Custom(string type) => choisis?.GetValueOrDefault(type);

    /// <summary>
    /// Jeux et émulateurs partagent d'office le dossier principal, où les chemins du serveur les séparent déjà.
    /// </summary>
    public string For(string type) =>
        Custom(type)
        ?? type switch
        {
            Games or Emulators => Root,
            Images or Videos or Music or Documents => Telechargements,
            _ => Path.Combine(Root, All.First(typeCourant => typeCourant.Id == type).Sub),
        };

    /// <summary>Répertoire où ranger un élément copié depuis un répertoire partagé (voir TypesElement).</summary>
    public string ForItem(string? type) =>
        For(
            type switch
            {
                TypesElement.Image => Images,
                TypesElement.Video => Videos,
                TypesElement.Audio => Music,
                _ => Documents,
            }
        );

    /// <summary>Choix avec ce type changé ; chemin null revient au répertoire d'origine.</summary>
    public Dictionary<string, string>? With(string type, string? chemin)
    {
        var suivants = choisis is null ? [] : new Dictionary<string, string>(choisis);
        suivants.Remove(type);

        if (chemin is not null && !Identiques(chemin, new RepertoiresLocaux(Root).For(type)))
        {
            suivants[type] = chemin;
        }

        return suivants.Count == 0 ? null : suivants;
    }

    /// <summary>Range chaque type dans un sous-dossier de ce chemin.</summary>
    public Dictionary<string, string> Everything(string chemin) =>
        All.ToDictionary(type => type.Id, type => Prepare(type.Id, Path.Combine(Complet(chemin), type.Sub)));

    static bool Identiques(string un, string autre) =>
        string.Equals(Complet(un), Complet(autre), StringComparison.OrdinalIgnoreCase);

    static string Complet(string chemin)
    {
        chemin = chemin.Trim();

        if (!Path.IsPathFullyQualified(chemin))
        {
            throw new ArgumentException("Indiquez un dossier complet, par exemple D:\\Jeux.");
        }

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(chemin));
    }

    /// <summary>
    /// Vérifie qu'on peut écrire dans le dossier choisi, et renvoie celui à utiliser. Une désinstallation efface des
    /// fichiers : jeux et émulateurs ne se mélangent jamais à ceux déjà présents.
    /// </summary>
    public string Prepare(string type, string chemin)
    {
        var dossier = Complet(chemin);

        if (type is Games or Emulators && !DejaUtilise(dossier))
        {
            dossier = Reserver(dossier);
        }

        VerifierEcriture(dossier);
        return dossier;
    }

    bool DejaUtilise(string dossier) =>
        Identiques(dossier, Root)
        || (Custom(Games) is { } jeux && Identiques(dossier, jeux))
        || (Custom(Emulators) is { } emulateurs && Identiques(dossier, emulateurs));

    /// <summary>Même protection pour le dossier principal, choisi à la première connexion.</summary>
    public static string PrepareRoot(string chemin)
    {
        var dossier = Complet(chemin);

        if (!File.Exists(Path.Combine(dossier, "raxoshare.json")))
        {
            dossier = Reserver(dossier);
        }

        VerifierEcriture(dossier);
        return dossier;
    }

    static string Reserver(string dossier)
    {
        if (
            Path.GetFileName(dossier) != DossierReserve
            && Directory.Exists(dossier)
            && Directory.EnumerateFileSystemEntries(dossier).Any()
        )
        {
            return Path.Combine(dossier, DossierReserve);
        }

        return dossier;
    }

    static void VerifierEcriture(string dossier)
    {
        try
        {
            Directory.CreateDirectory(dossier);
            var essai = Path.Combine(dossier, $"{Guid.NewGuid():n}.tmp");
            File.WriteAllBytes(essai, []);
            File.Delete(essai);
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            // Sans exception interne : Bureau.Explain montre alors ce message.
            throw new IOException($"Impossible d'écrire dans « {dossier} ». Choisissez un autre dossier.");
        }
    }

    /// <summary>
    /// Espace libre et taille du disque, y compris pour un dossier réseau. Zéro si le disque est absent.
    /// </summary>
    public static (long Free, long Total) Space(string chemin)
    {
        // Le dossier n'est peut-être pas encore créé : son parent est sur le même disque.
        for (var dossier = chemin; dossier is not null; dossier = Path.GetDirectoryName(dossier))
        {
            if (!Directory.Exists(dossier))
            {
                continue;
            }

            if (!OperatingSystem.IsWindows())
            {
                var disque = new DriveInfo(dossier);
                return (disque.AvailableFreeSpace, disque.TotalSize);
            }

            return GetDiskFreeSpaceEx(dossier, out var libre, out var total, out _) ? (libre, total) : (0, 0);
        }

        return (0, 0);
    }

    [DllImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool GetDiskFreeSpaceEx(string dossier, out long libre, out long total, out long libreEnTout);
}
