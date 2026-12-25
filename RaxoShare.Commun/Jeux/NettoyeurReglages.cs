using System.Text;
using System.Text.RegularExpressions;

namespace RaxoShare.Commun;

/// <summary>
/// Prépare les réglages d'un émulateur pour un autre PC : comptes et chemins propres à celui-ci retirés, dossiers connus
/// remplacés par des marques.
/// </summary>
public static partial class NettoyeurReglages
{
    const long MaxFichier = 1 << 20;

    /// <summary>
    /// Réglages d'un dossier, nettoyés. Programme : chemin donné par le serveur. Executable : l'émulateur sur cette
    /// machine, s'il est connu.
    /// </summary>
    public static List<FichierReglages> Lire(
        ProfilEmulateur profil,
        string dossier,
        string programme,
        string? executable
    )
    {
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

    public static IEnumerable<string> FichiersDe(string dossier, string source)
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
    public static string? NomDuDossier(string programme) =>
        programme.Split('/') is { Length: >= 3 } parties ? parties[^2] : null;

    /// <summary>Remplace par des marques les dossiers de réglages et de l'émulateur, différents sur chaque PC.</summary>
    public static string MarquerDossiers(string texte, string reglages, string? executable, string? nomEmulateur)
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

    public static string Demarquer(string texte, string reglages, string emulateur) =>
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
    public static IEnumerable<(string Section, string? Cle, string Ligne)> Lignes(string texte)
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
    public static bool EstPersonnelle(string section, string ligne)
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
}
