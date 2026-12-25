using System.IO.Enumeration;
using System.Text.RegularExpressions;

namespace RaxoShare.Commun;

/// <summary>
/// Ce qui appartient à une personne dans le dossier d'un émulateur : comptes, sauvegardes, réglages, caches. Le serveur
/// ne le donne jamais. Les réglages utiles sont envoyés à part, nettoyés (NettoyeurReglages).
/// </summary>
public static partial class FichiersPersonnels
{
    /// <summary>Fiche que le serveur écrit dans le dossier d'un émulateur téléchargé depuis le backoffice.</summary>
    public const string FicheEmulateur = ".raxo-emulateur.json";

    /// <summary>Fichiers écrits par RaxoShare, quel que soit l'émulateur.</summary>
    static readonly string[] FichiersRaxo =
    [
        "*" + ProfilEmulateur.SuffixeCopie,
        ProfilEmulateur.DossierTemporaire + "*",
        FicheEmulateur + "*",
    ];

    /// <summary>
    /// Chemins relatifs au dossier de l'émulateur. Un dossier vaut pour tout son contenu ; « * » remplace une partie
    /// d'un nom. Les BIOS et les licences de jeux n'y sont pas : ils servent sur tous les PC.
    /// </summary>
    static readonly (Regex Programme, string[] Chemins)[] ParEmulateur =
    [
        (
            Pcsx2(),
            [
                "portable.ini",
                "portable.txt",
                "inis",
                "gamesettings",
                "inputprofiles",
                "memcards",
                "sstates",
                "snaps",
                "videos",
                "covers",
                "cache",
                "logs",
            ]
        ),
        (
            DuckStation(),
            [
                "portable.txt",
                "settings.ini",
                "gamesettings",
                "inputprofiles",
                "memcards",
                "savestates",
                "screenshots",
                "videos",
                "covers",
                "gameicons",
                "cache",
                "dump",
                "logs",
                "duckstation.log",
            ]
        ),
        (Dolphin(), ["portable.txt", "User"]),
        (Ppsspp(), ["memstick"]),
        (FamilleYuzu(), ["user"]),
        (
            Rpcs3(),
            [
                "config/rpcn.yml",
                "config/uuid",
                "config/players_history.yml",
                "dev_hdd0/home/*/savedata",
                "dev_hdd0/home/*/trophy",
                "dev_hdd0/home/*/localusername",
                "dev_hdd0/savedata",
                "savestates",
                "captures",
                "cache",
                "log",
                "shaderlog",
                "portable",
            ]
        ),
        (
            Xenia(),
            ["portable.txt", "content/E*", "cache", "cache0", "cache1", "cache_host", "recent.toml", "xenia*.log"]
        ),
        (Cemu(), ["portable/mlc01/usr/save", "mlc01/usr/save", "log.txt"]),
        (Flycast(), ["emu.cfg", "data"]),
        (RetroArch(), ["retroarch.cfg", "saves", "states", "screenshots", "playlists", "logs", "content_*.lpl"]),
        (ShadPs4(), ["user"]),
        (Xemu(), ["xemu.toml", "eeprom.bin"]),
    ];

    [GeneratedRegex(@"^pcsx2.*\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex Pcsx2();

    [GeneratedRegex(@"^duckstation.*\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex DuckStation();

    [GeneratedRegex(@"^dolphin\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex Dolphin();

    [GeneratedRegex(@"^ppssppwindows.*\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex Ppsspp();

    [GeneratedRegex(@"^(azahar|eden|eglantine)\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex FamilleYuzu();

    [GeneratedRegex(@"^rpcs3\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex Rpcs3();

    [GeneratedRegex(@"^xenia.*\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex Xenia();

    [GeneratedRegex(@"^cemu\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex Cemu();

    [GeneratedRegex(@"^flycast\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex Flycast();

    [GeneratedRegex(@"^retroarch\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex RetroArch();

    [GeneratedRegex(@"^shadps4\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex ShadPs4();

    [GeneratedRegex(@"^xemu\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex Xemu();

    /// <summary>Vrai si ce chemin, relatif au dossier de l'émulateur, ne doit pas quitter le serveur.</summary>
    public static bool Contains(string programme, string relatif)
    {
        var nomProgramme = programme[(programme.LastIndexOf('/') + 1)..];
        var parties = relatif.Replace('\\', '/').Split('/');

        foreach (var partie in parties)
        {
            if (FichiersRaxo.Any(modele => Correspond(modele, partie)))
            {
                return true;
            }
        }

        foreach (var (emulateur, chemins) in ParEmulateur)
        {
            if (emulateur.IsMatch(nomProgramme) && chemins.Any(chemin => CommencePar(parties, chemin.Split('/'))))
            {
                return true;
            }
        }

        return false;
    }

    static bool CommencePar(string[] parties, string[] modeles)
    {
        if (parties.Length < modeles.Length)
        {
            return false;
        }

        for (var position = 0; position < modeles.Length; position++)
        {
            if (!Correspond(modeles[position], parties[position]))
            {
                return false;
            }
        }

        return true;
    }

    static bool Correspond(string modele, string nom)
    {
        return FileSystemName.MatchesSimpleExpression(modele, nom, ignoreCase: true);
    }
}
