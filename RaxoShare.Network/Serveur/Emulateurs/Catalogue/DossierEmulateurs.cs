using System.Text;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Pose, remplace et retire les émulateurs dans le dossier des émulateurs. Seuls les fichiers venus d'un paquet sont
/// touchés : roms, BIOS, sauvegardes et réglages rangés à côté restent en place.
/// </summary>
public static class DossierEmulateurs
{
    /// <summary>Ajouté au nom quand l'utilisateur a déjà son propre dossier.</summary>
    const string SuffixeSecondDossier = " (RaxoShare)";

    static readonly string[] NomsReserves = ["con", "prn", "aux", "nul", "com", "lpt"];

    /// <summary>Émulateurs téléchargés, avec leur dossier. Un dossier sans fiche n'en fait pas partie.</summary>
    public static List<(string Dossier, FicheEmulateur Fiche)> Lire(string racine)
    {
        var trouves = new List<(string Dossier, FicheEmulateur Fiche)>();

        if (racine == "" || !Directory.Exists(racine))
        {
            return trouves;
        }

        foreach (var dossier in new DirectoryInfo(racine).EnumerateDirectories().OrderBy(element => element.Name))
        {
            FicheEmulateur? fiche;

            if (dossier.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                continue;
            }

            fiche = FicheEmulateur.Lire(dossier.FullName);

            if (fiche is not null && !trouves.Exists(trouve => trouve.Fiche.Id == fiche.Id))
            {
                trouves.Add((dossier.FullName, fiche));
            }
        }

        return trouves;
    }

    /// <summary>Dossier d'un nouvel émulateur : jamais celui que l'utilisateur a rempli lui-même.</summary>
    public static string ChoisirDossier(string racine, string id, string nom)
    {
        var propre = NettoyerNom(nom);
        string dossier;

        if (propre == "")
        {
            propre = id;
        }

        dossier = Path.Combine(racine, propre);

        if (Path.Exists(dossier))
        {
            dossier += SuffixeSecondDossier;
        }

        if (Path.Exists(dossier))
        {
            throw new RefusException($"Le dossier « {Path.GetFileName(dossier)} » existe déjà. Renommez-le d'abord.", 409);
        }

        return dossier;
    }

    static string NettoyerNom(string nom)
    {
        var propre = new StringBuilder();
        string resultat;
        string sansNumero;

        foreach (var caractere in nom)
        {
            if (char.IsLetterOrDigit(caractere) || caractere is ' ' or '-' or '_' or '.' or '\'' or '(' or ')' or '+')
            {
                propre.Append(caractere);
            }
        }

        resultat = propre.ToString().Trim(' ', '.');
        sansNumero = resultat.Split('.')[0].TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');

        if (NomsReserves.Contains(sansNumero.ToLowerInvariant()))
        {
            return "";
        }

        return resultat;
    }

    /// <summary>
    /// Pose les fichiers d'une version, puis efface ceux que l'ancienne avait en plus. La fiche est écrite avant et
    /// après : une installation interrompue se reprend sans rien laisser d'inconnu.
    /// </summary>
    public static void Poser(string extraits, string dossier, FicheEmulateur nouvelle)
    {
        var ancienne = FicheEmulateur.Lire(dossier) ?? new FicheEmulateur { Id = nouvelle.Id, Name = nouvelle.Name };
        var tous = ancienne.Files.Union(nouvelle.Files, StringComparer.OrdinalIgnoreCase).ToList();
        var gardes = nouvelle.Files.ToHashSet(StringComparer.OrdinalIgnoreCase);

        Directory.CreateDirectory(dossier);
        (ancienne with { Files = tous }).Ecrire(dossier);

        foreach (var chemin in nouvelle.Files)
        {
            var cible = Path.Combine(dossier, chemin);

            VerifierSansLien(dossier, chemin);

            // Des réglages déjà modifiés ne sont pas remplacés par ceux du paquet.
            if (File.Exists(cible) && FichiersPersonnels.Contains(nouvelle.Program, chemin))
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(cible)!);
            File.Move(Path.Combine(extraits, chemin), cible, true);
        }

        foreach (var chemin in ancienne.Files)
        {
            if (!gardes.Contains(chemin) && !FichiersPersonnels.Contains(nouvelle.Program, chemin))
            {
                Effacer(dossier, chemin);
            }
        }

        EffacerDossiersVides(dossier, ancienne.Files);
        nouvelle.Ecrire(dossier);
    }

    /// <summary>Vrai s'il ne reste rien ; faux si le dossier contient encore des fichiers de l'utilisateur.</summary>
    public static bool Retirer(string dossier, FicheEmulateur fiche)
    {
        var fichierFiche = Path.Combine(dossier, FicheEmulateur.NomFichier);

        foreach (var chemin in fiche.Files)
        {
            if (!FichiersPersonnels.Contains(fiche.Program, chemin))
            {
                Effacer(dossier, chemin);
            }
        }

        EffacerDossiersVides(dossier, fiche.Files);

        if (Directory.EnumerateFileSystemEntries(dossier).All(element => element == fichierFiche))
        {
            File.Delete(fichierFiche);
            Directory.Delete(dossier);

            return true;
        }

        // Le dossier reste réservé à cet émulateur : une nouvelle installation y retrouve roms et sauvegardes.
        (fiche with { Program = "", Version = "", Files = [] }).Ecrire(dossier);

        return false;
    }

    static void Effacer(string dossier, string chemin)
    {
        VerifierSansLien(dossier, chemin);

        if (File.Exists(Path.Combine(dossier, chemin)))
        {
            File.Delete(Path.Combine(dossier, chemin));
        }
    }

    /// <summary>Un sous-dossier remplacé par un lien mènerait ailleurs sur le disque.</summary>
    static void VerifierSansLien(string dossier, string chemin)
    {
        var courant = dossier;

        foreach (var partie in chemin.Split('/'))
        {
            courant = Path.Combine(courant, partie);

            if (Path.Exists(courant) && File.GetAttributes(courant).HasFlag(FileAttributes.ReparsePoint))
            {
                throw new RefusException($"« {partie} » est un lien vers un autre endroit : rien n'y est modifié.", 409);
            }
        }
    }

    static void EffacerDossiersVides(string dossier, List<string> fichiers)
    {
        var candidats = new HashSet<string>(StringComparer.Ordinal);

        foreach (var fichier in fichiers)
        {
            var separateur = fichier.LastIndexOf('/');

            while (separateur > 0)
            {
                candidats.Add(fichier[..separateur]);
                separateur = fichier.LastIndexOf('/', separateur - 1);
            }
        }

        foreach (var candidat in candidats.OrderByDescending(chemin => chemin.Length))
        {
            var chemin = Path.Combine(dossier, candidat);

            if (Directory.Exists(chemin) && !Directory.EnumerateFileSystemEntries(chemin).Any())
            {
                Directory.Delete(chemin);
            }
        }
    }
}
