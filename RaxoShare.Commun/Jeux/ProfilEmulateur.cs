using System.Text.RegularExpressions;
using Dossier = System.Environment.SpecialFolder;

namespace RaxoShare.Commun;

/// <summary>
/// Émulateur qui range ses réglages dans le profil Windows, sauf en mode portable : tout est alors dans son dossier.
/// </summary>
public sealed partial class ProfilEmulateur
{
    /// <summary>Fichier d'origine gardé à côté de celui qui le remplace.</summary>
    public const string SuffixeCopie = ".raxo-avant";

    /// <summary>Copie en cours vers le dossier de l'émulateur.</summary>
    public const string DossierTemporaire = ".raxo-portable";

    /// <summary>Fichiers qui ne contiennent que des identifiants.</summary>
    static readonly string[] Prives = ["secrets.ini", "RetroAchievements.ini"];

    public required Regex Programme { get; init; }

    /// <summary>S'il existe déjà, l'émulateur est déjà réglé.</summary>
    public required string Principal { get; init; }

    /// <summary>Réglages partagés : fichiers, ou dossiers terminés par « / ».</summary>
    public required string[] Sources { get; init; }

    /// <summary>Dossiers du profil Windows : le premier qui existe sert, sinon le dernier.</summary>
    public required (Dossier Racine, string Nom)[] Places { get; init; }

    /// <summary>Dossier des réglages en mode portable, dans celui de l'émulateur. Vide : à côté du programme.</summary>
    public string DossierPortable { get; init; } = "";

    /// <summary>Un de ces fichiers active le mode portable. Aucun : l'existence de DossierPortable suffit.</summary>
    public string[] Marqueurs { get; init; } = [];

    /// <summary>Fichier dont la présence interdit le mode portable.</summary>
    public string? MarqueurInstalle { get; init; }

    /// <summary>Réglage qui donne le dossier des BIOS, si l'émulateur en a besoin.</summary>
    public string? SectionBios { get; init; }
    public string? CleBios { get; init; }

    static readonly ProfilEmulateur[] Tous =
    [
        new()
        {
            Programme = Pcsx2(),
            Principal = "inis/PCSX2.ini",
            Sources = ["inis/PCSX2.ini", "gamesettings/", "inputprofiles/"],
            Places = [(Dossier.MyDocuments, "PCSX2")],
            Marqueurs = ["portable.ini", "portable.txt"],
            SectionBios = "Folders",
            CleBios = "Bios",
        },
        new()
        {
            Programme = DuckStation(),
            Principal = "settings.ini",
            Sources = ["settings.ini", "gamesettings/", "inputprofiles/"],
            Places = [(Dossier.MyDocuments, "DuckStation"), (Dossier.LocalApplicationData, "DuckStation")],
            Marqueurs = ["portable.txt"],
            SectionBios = "BIOS",
            CleBios = "SearchDirectory",
        },
        new()
        {
            Programme = Dolphin(),
            Principal = "Config/Dolphin.ini",
            Sources = ["Config/", "GameSettings/"],
            Places = [(Dossier.MyDocuments, "Dolphin Emulator"), (Dossier.ApplicationData, "Dolphin Emulator")],
            DossierPortable = "User",
            Marqueurs = ["portable.txt"],
        },
        new()
        {
            Programme = Ppsspp(),
            Principal = "PSP/SYSTEM/ppsspp.ini",
            Sources = ["PSP/SYSTEM/"],
            Places = [(Dossier.MyDocuments, "PPSSPP")],
            DossierPortable = "memstick",
            MarqueurInstalle = "installed.txt",
        },
        CreerFamilleYuzu(Azahar(), "Azahar"),
        CreerFamilleYuzu(Eden(), "eden"),
        CreerFamilleYuzu(Eglantine(), "eglantine"),
    ];

    static ProfilEmulateur CreerFamilleYuzu(Regex programme, string nom)
    {
        return new()
        {
            Programme = programme,
            Principal = "config/qt-config.ini",
            Sources = ["config/qt-config.ini", "config/custom/"],
            Places = [(Dossier.ApplicationData, nom)],
            DossierPortable = "user",
        };
    }

    [GeneratedRegex(@"^pcsx2.*\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex Pcsx2();

    [GeneratedRegex(@"^duckstation.*\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex DuckStation();

    [GeneratedRegex(@"^dolphin\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex Dolphin();

    [GeneratedRegex(@"^ppssppwindows.*\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex Ppsspp();

    [GeneratedRegex(@"^azahar\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex Azahar();

    [GeneratedRegex(@"^eden\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex Eden();

    [GeneratedRegex(@"^eglantine\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex Eglantine();

    /// <summary>Profil d'un programme donné par son chemin, ou null s'il n'est pas pris en charge.</summary>
    public static ProfilEmulateur? Trouver(string? programme)
    {
        if (programme is null)
        {
            return null;
        }

        var nom = programme[(programme.LastIndexOf('/') + 1)..];
        return Tous.FirstOrDefault(profil => profil.Programme.IsMatch(nom));
    }

    /// <summary>Vrai si ce fichier de réglages peut être partagé.</summary>
    public bool Accepte(string chemin)
    {
        var nom = chemin[(chemin.LastIndexOf('/') + 1)..];

        if (
            !chemin.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)
            || Prives.Contains(nom, StringComparer.OrdinalIgnoreCase)
        )
        {
            return false;
        }

        foreach (var source in Sources)
        {
            if (chemin.Equals(source, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (source.EndsWith('/') && chemin.StartsWith(source, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Vrai si l'émulateur de ce dossier est en mode portable.</summary>
    public bool EstPortable(string dossierEmulateur)
    {
        if (MarqueurInstalle is not null)
        {
            return !File.Exists(Path.Combine(dossierEmulateur, MarqueurInstalle));
        }

        if (Marqueurs.Length > 0)
        {
            return Marqueurs.Any(marqueur => File.Exists(Path.Combine(dossierEmulateur, marqueur)));
        }

        return Directory.Exists(DonneesPortables(dossierEmulateur));
    }

    /// <summary>Dossier des réglages de cet émulateur, une fois en mode portable.</summary>
    public string DonneesPortables(string dossierEmulateur)
    {
        return Path.Combine(dossierEmulateur, DossierPortable);
    }
}
