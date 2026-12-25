using System.Text;
using System.Text.RegularExpressions;
using RaxoShare.Commun;
using Dossier = System.Environment.SpecialFolder;

namespace RaxoShare.Network.Client;

/// <summary>
/// Lit et pose les réglages des émulateurs qui les rangent dans le profil Windows, hors du dossier copié par le serveur.
/// Identifiants et chemins propres au PC sont retirés avant l'envoi.
/// </summary>
public sealed partial class ReglagesEmulateurs(Func<Dossier, string>? dossierWindows = null)
{
    const long MaxFichier = 1 << 20;
    const string SuffixeCopie = ".raxo-avant";

    /// <summary>
    /// Principal : s'il existe déjà, l'émulateur est déjà réglé. Sources : fichiers, ou dossiers terminés par « / ».
    /// Places : la première qui existe sert, sinon la dernière. Portable : dossier de réglages à côté du programme.
    /// SectionBios et CleBios : réglage qui donne le dossier des BIOS, si l'émulateur en a besoin.
    /// </summary>
    sealed record Profil(
        Regex Programme,
        string Principal,
        string[] Sources,
        (Dossier Racine, string Nom)[] Places,
        Func<string, string?> Portable,
        string? SectionBios = null,
        string? CleBios = null
    )
    {
        public bool Accepte(string chemin) =>
            chemin.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)
            && !Prives.Contains(chemin[(chemin.LastIndexOf('/') + 1)..], StringComparer.OrdinalIgnoreCase)
            && Sources.Any(source =>
                source.EndsWith('/')
                    ? chemin.StartsWith(source, StringComparison.OrdinalIgnoreCase)
                    : chemin.Equals(source, StringComparison.OrdinalIgnoreCase)
            );
    }

    /// <summary>Fichiers qui ne contiennent que des identifiants.</summary>
    static readonly string[] Prives = ["secrets.ini", "RetroAchievements.ini"];

    static readonly Profil[] Profils =
    [
        new(
            Pcsx2(),
            "inis/PCSX2.ini",
            ["inis/PCSX2.ini", "gamesettings/", "inputprofiles/"],
            [(Dossier.MyDocuments, "PCSX2")],
            dossier => Existe(dossier, "portable.ini") || Existe(dossier, "portable.txt") ? dossier : null,
            "Folders",
            "Bios"
        ),
        new(
            DuckStation(),
            "settings.ini",
            ["settings.ini", "gamesettings/", "inputprofiles/"],
            [(Dossier.MyDocuments, "DuckStation"), (Dossier.LocalApplicationData, "DuckStation")],
            dossier => Existe(dossier, "portable.txt") ? dossier : null,
            "BIOS",
            "SearchDirectory"
        ),
        new(
            Dolphin(),
            "Config/Dolphin.ini",
            ["Config/", "GameSettings/"],
            [(Dossier.MyDocuments, "Dolphin Emulator"), (Dossier.ApplicationData, "Dolphin Emulator")],
            dossier => Existe(dossier, "portable.txt") ? Path.Combine(dossier, "User") : null
        ),
        new(
            Ppsspp(),
            "PSP/SYSTEM/ppsspp.ini",
            ["PSP/SYSTEM/"],
            [(Dossier.MyDocuments, "PPSSPP")],
            dossier => Existe(dossier, "installed.txt") ? null : Path.Combine(dossier, "memstick")
        ),
        new(
            Azahar(),
            "config/qt-config.ini",
            ["config/qt-config.ini", "config/custom/"],
            [(Dossier.ApplicationData, "Azahar")],
            DossierUser
        ),
        new(
            Eden(),
            "config/qt-config.ini",
            ["config/qt-config.ini", "config/custom/"],
            [(Dossier.ApplicationData, "eden")],
            DossierUser
        ),
    ];

    static bool Existe(string dossier, string fichier) => File.Exists(Path.Combine(dossier, fichier));

    static string? DossierUser(string dossier)
    {
        var user = Path.Combine(dossier, "user");
        return Directory.Exists(user) ? user : null;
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

    static Profil? Trouver(string? programme)
    {
        if (programme is null)
        {
            return null;
        }

        var nom = programme[(programme.LastIndexOf('/') + 1)..];
        return Profils.FirstOrDefault(profil => profil.Programme.IsMatch(nom));
    }

    /// <summary>Vrai si les réglages de cet émulateur se partagent. Programme : chemin donné par le serveur.</summary>
    public static bool IsKnown(string? programme) => Trouver(programme) is not null;

    /// <summary>Dossier de réglages de l'émulateur. Executable : son programme sur ce PC, s'il est installé.</summary>
    string DossierReglages(Profil profil, string? executable)
    {
        if (executable is not null && profil.Portable(Path.GetDirectoryName(executable)!) is { } portable)
        {
            return portable;
        }

        var dossiers = profil
            .Places.Select(place => Path.Combine((dossierWindows ?? Environment.GetFolderPath)(place.Racine), place.Nom))
            .ToList();

        return dossiers.FirstOrDefault(Directory.Exists) ?? dossiers[^1];
    }

    // ---------- partage ----------
    /// <summary>Réglages de ce PC, prêts à être envoyés.</summary>
    public List<FichierReglages> Read(string programme, string? executable)
    {
        var profil = Trouver(programme)
            ?? throw new InvalidOperationException("Cet émulateur n'est pas pris en charge.");
        var dossier = DossierReglages(profil, executable);

        if (!File.Exists(Path.Combine(dossier, profil.Principal)))
        {
            throw new InvalidOperationException(
                "Aucun réglage trouvé sur ce PC. Ouvrez l'émulateur et réglez-le d'abord."
            );
        }

        var fichiers = new List<FichierReglages>();

        foreach (var fichier in profil.Sources.SelectMany(source => FichiersDe(dossier, source)))
        {
            var relatif = Path.GetRelativePath(dossier, fichier).Replace('\\', '/');

            if (profil.Accepte(relatif) && new FileInfo(fichier).Length <= MaxFichier)
            {
                var texte = Nettoyer(File.ReadAllText(fichier), dossier, executable, NomDuDossier(programme));
                fichiers.Add(new(relatif, texte));
            }
        }

        return fichiers;
    }

    static IEnumerable<string> FichiersDe(string dossier, string source)
    {
        var chemin = Path.Combine(dossier, source.TrimEnd('/'));

        if (!source.EndsWith('/'))
        {
            return File.Exists(chemin) ? [chemin] : [];
        }

        if (!Directory.Exists(chemin))
        {
            return [];
        }

        return Directory.EnumerateFiles(
            chemin,
            "*.ini",
            new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }
        );
    }

    /// <summary>« Emulateurs/pcsx2/pcsx2-qt.exe » donne « pcsx2 » ; null si le programme n'a pas son dossier.</summary>
    static string? NomDuDossier(string programme) =>
        programme.Split('/') is { Length: >= 3 } parties ? parties[^2] : null;

    /// <summary>Remplace par des marques les dossiers de réglages et de l'émulateur, différents sur chaque PC.</summary>
    static string MarquerDossiers(string texte, string reglages, string? executable, string? nomEmulateur)
    {
        var dossiers = new List<(string Chemin, string Nom)> { (reglages, "reglages") };

        if (executable is not null)
        {
            dossiers.Insert(0, (Path.GetDirectoryName(executable)!, "emulateur"));
        }

        // Le plus long d'abord : l'un peut contenir l'autre.
        foreach (var (chemin, nom) in dossiers.OrderByDescending(dossier => dossier.Chemin.Length))
        {
            texte = Marquer(texte, DossierExact(chemin), nom);
        }

        // Émulateur d'origine, installé sans le launcher : il se reconnaît au nom de son dossier.
        if (nomEmulateur is not null)
        {
            texte = Marquer(
                texte,
                $"""[A-Za-z]:[\\/]+(?:[^\\/:"<>|?*\r\n]+[\\/]+)*?{Regex.Escape(nomEmulateur)}""",
                "emulateur"
            );
        }

        return texte;
    }

    static string Nettoyer(string texte, string reglages, string? executable, string? nomEmulateur)
    {
        var sortie = new StringBuilder();
        texte = MarquerDossiers(texte, reglages, executable, nomEmulateur);

        foreach (var (section, _, ligne) in Lignes(texte))
        {
            if (!EstPersonnelle(section, ligne))
            {
                sortie.Append(ligne).Append('\n');
            }
        }

        return sortie.ToString();
    }

    static string DossierExact(string dossier) =>
        string.Join(
            @"[\\/]+",
            dossier.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape)
        );

    /// <summary>
    /// Remplace un dossier par une marque, qui retient aussi l'écriture du chemin : « / », « \ » ou « \\ ».
    /// </summary>
    static string Marquer(string texte, string dossier, string nom) =>
        Regex.Replace(
            texte,
            $"""(?<![A-Za-z]){dossier}(?=[\\/"\r\n]|$)""",
            trouve =>
            {
                string style;

                if (trouve.Value.Contains(@":\\"))
                {
                    style = "double";
                }
                else if (trouve.Value.Contains(":/"))
                {
                    style = "barre";
                }
                else
                {
                    style = "simple";
                }

                return $"{{raxo:{nom}:{style}}}";
            },
            RegexOptions.IgnoreCase
        );

    static string Demarquer(string texte, string reglages, string emulateur) =>
        Marque()
            .Replace(texte, trouve =>
            {
                var dossier = trouve.Groups[1].Value == "reglages" ? reglages : emulateur;

                return trouve.Groups[2].Value switch
                {
                    "barre" => dossier.Replace('\\', '/'),
                    "double" => dossier.Replace(@"\", @"\\"),
                    _ => dossier,
                };
            });

    [GeneratedRegex(@"\{raxo:(reglages|emulateur):(barre|simple|double)\}")]
    private static partial Regex Marque();

    /// <summary>Lignes d'un fichier .ini, avec leur section et leur clé (null hors d'un réglage).</summary>
    static IEnumerable<(string Section, string? Cle, string Ligne)> Lignes(string texte)
    {
        var section = "";

        foreach (var brute in texte.TrimEnd('\r', '\n').Split('\n'))
        {
            var ligne = brute.TrimEnd('\r');
            var debut = ligne.TrimStart();
            var fin = debut.IndexOf(']');

            if (debut.StartsWith('[') && fin > 0)
            {
                section = debut[1..fin];
                yield return (section, null, ligne);
                continue;
            }

            var egal = ligne.IndexOf('=');
            yield return (section, egal > 0 ? ligne[..egal].Trim() : null, ligne);
        }
    }

    /// <summary>Compte, jeton, salon de jeu, fichiers récents, ou chemin qui n'existe que sur un PC.</summary>
    static bool EstPersonnelle(string section, string ligne)
    {
        if (CheminDuPc().IsMatch(ligne))
        {
            return true;
        }

        var egal = ligne.IndexOf('=');

        return egal > 0 && (ClePersonnelle().IsMatch(ligne[..egal].Trim()) || SectionPersonnelle().IsMatch(section));
    }

    [GeneratedRegex(@"(?<![A-Za-z])[A-Za-z]:[\\/]|=\s*""?(\\\\|//)[^\\/]")]
    private static partial Regex CheminDuPc();

    [GeneratedRegex(
        @"token|passw|secret|credential|api_?key|user_?name|nick|(?<!ana)login|e-?mail(?!box)|mac_?addr|host_?code|recent|^id$|^multiplayer\\",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex ClePersonnelle();

    [GeneratedRegex("^(recent|netplay|multiplayer|webservice)$", RegexOptions.IgnoreCase)]
    private static partial Regex SectionPersonnelle();

    // ---------- pose ----------
    /// <summary>
    /// Pose les réglages reçus. Sans <paramref name="remplacer"/>, un émulateur déjà réglé n'est pas touché. Avec, les
    /// fichiers d'origine sont gardés à côté (.raxo-avant), ainsi que les comptes enregistrés sur ce PC.
    /// </summary>
    public bool Write(string programme, string executable, List<FichierReglages> fichiers, bool remplacer)
    {
        if (Trouver(programme) is not { } profil)
        {
            return false;
        }

        var dossier = DossierReglages(profil, executable);

        if (!remplacer && File.Exists(Path.Combine(dossier, profil.Principal)))
        {
            return false;
        }

        // Le fichier principal en dernier : une pose interrompue sera reprise.
        var voulus = fichiers
            .Where(fichier => profil.Accepte(fichier.Path))
            .OrderBy(fichier => fichier.Path.Equals(profil.Principal, StringComparison.OrdinalIgnoreCase))
            .Select(fichier => (Local: GestionnaireJeux.SafePath(dossier, fichier.Path), fichier.Content))
            .ToList();

        foreach (var (local, contenu) in voulus)
        {
            var texte = Demarquer(contenu, dossier, Path.GetDirectoryName(executable)!);

            if (File.Exists(local))
            {
                if (!remplacer)
                {
                    continue;
                }

                if (!File.Exists(local + SuffixeCopie))
                {
                    File.Copy(local, local + SuffixeCopie);
                }

                texte = GarderPersonnel(texte, File.ReadAllText(local));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(local)!);
            File.WriteAllText(local + ".tmp", texte);
            File.Move(local + ".tmp", local, true);
        }

        return voulus.Count > 0;
    }

    /// <summary>Remet les comptes et chemins de ce PC, absents des réglages reçus.</summary>
    static string GarderPersonnel(string nouveau, string ancien)
    {
        var lignes = Lignes(nouveau).ToList();
        var connues = lignes.Select(ligne => (ligne.Section, ligne.Cle)).ToHashSet();

        var gardees = Lignes(ancien)
            .Where(ligne =>
                ligne.Cle is not null
                && EstPersonnelle(ligne.Section, ligne.Ligne)
                && !connues.Contains((ligne.Section, ligne.Cle))
            )
            .ToLookup(ligne => ligne.Section, ligne => ligne.Ligne);

        var sortie = new List<string>(gardees[""]);
        var placees = new HashSet<string> { "" };

        foreach (var (section, _, ligne) in lignes)
        {
            sortie.Add(ligne);

            // Juste après l'en-tête de la section.
            if (placees.Add(section))
            {
                sortie.AddRange(gardees[section]);
            }
        }

        foreach (var groupe in gardees.Where(groupe => placees.Add(groupe.Key)))
        {
            sortie.Add($"[{groupe.Key}]");
            sortie.AddRange(groupe);
        }

        return string.Join('\n', sortie) + "\n";
    }
}
