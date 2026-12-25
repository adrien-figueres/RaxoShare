using System.IO.Enumeration;
using SharpCompress.Archives;
using SharpCompress.Common;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Ouvre un paquet .zip ou .7z. Chaque chemin est contrôlé, aucun lien n'est créé et rien n'est exécuté.
/// </summary>
public static class OuvreurPaquet
{
    const long TailleMaximale = 3L << 30;
    const int NombreMaximal = 50_000;

    /// <summary>Mémoire d'un .7z : 64 Mo d'origine, trop peu pour RPCS3, qui en demande 192.</summary>
    const long DictionnaireMaximal = 256L << 20;

    static OuvreurPaquet()
    {
        DictionarySizeLimits.Lzma = DictionnaireMaximal;
        DictionarySizeLimits.Lzma2 = DictionnaireMaximal;
    }

    static readonly char[] CaracteresInterdits = ['\\', ':', '*', '?', '"', '<', '>', '|'];

    /// <summary>Programmes livrés avec un émulateur, mais qui ne sont pas l'émulateur.</summary>
    static readonly string[] ProgrammesAnnexes = ["unins", "setup", "install", "updat", "crash", "redist", "7z", "test"];

    public static bool EstPaquet(string nom)
    {
        return nom.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            || nom.EndsWith(".7z", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Copie le contenu dans un dossier vide. Renvoie les chemins des fichiers, avec des « / », sans le dossier unique
    /// qui enveloppe certains paquets.
    /// </summary>
    public static List<string> Extraire(string paquet, string destination, CancellationToken annulation)
    {
        try
        {
            using var archive = ArchiveFactory.OpenArchive(paquet);

            if (archive.Type is not (ArchiveType.Zip or ArchiveType.SevenZip))
            {
                throw new RefusException("Ce paquet n'est pas une archive .zip ou .7z.");
            }

            return ExtraireFichiers(archive, destination, annulation);
        }
        catch (Exception erreur) when (EstArchiveIllisible(erreur))
        {
            throw new RefusException("Ce paquet est abîmé, ou son format n'est pas pris en charge.");
        }
    }

    static bool EstArchiveIllisible(Exception erreur)
    {
        return erreur
            is SharpCompressException
                or InvalidOperationException
                or InvalidDataException
                or NotSupportedException
                or ArgumentException
                or IndexOutOfRangeException
                or EndOfStreamException;
    }

    static List<string> ExtraireFichiers(IArchive archive, string destination, CancellationToken annulation)
    {
        var enveloppe = TrouverEnveloppe(archive);
        var fichiers = new List<string>();
        var connus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var total = 0L;

        // Un .7z compresse souvent tous ses fichiers ensemble : ils se lisent dans l'ordre, en une fois.
        if (archive.IsSolid || archive.Type == ArchiveType.SevenZip)
        {
            using var lecteur = archive.ExtractAllEntries();

            while (lecteur.MoveToNextEntry())
            {
                if (!lecteur.Entry.IsDirectory)
                {
                    var chemin = Preparer(lecteur.Entry, enveloppe, connus);

                    using (var contenu = lecteur.OpenEntryStream())
                    {
                        total = Ecrire(contenu, Path.Combine(destination, chemin), total, annulation);
                    }

                    fichiers.Add(chemin);
                }
            }
        }
        else
        {
            foreach (var entree in archive.Entries)
            {
                if (!entree.IsDirectory)
                {
                    var chemin = Preparer(entree, enveloppe, connus);

                    using (var contenu = entree.OpenEntryStream())
                    {
                        total = Ecrire(contenu, Path.Combine(destination, chemin), total, annulation);
                    }

                    fichiers.Add(chemin);
                }
            }
        }

        if (fichiers.Count == 0)
        {
            throw new RefusException("Ce paquet est vide.");
        }

        return fichiers;
    }

    /// <summary>Chemin contrôlé d'un fichier du paquet, sans son enveloppe.</summary>
    static string Preparer(IEntry entree, string enveloppe, HashSet<string> connus)
    {
        var chemin = Controler(entree.Key)[enveloppe.Length..];

        if (!string.IsNullOrEmpty(entree.LinkTarget))
        {
            throw new RefusException("Ce paquet contient un lien : installation refusée.");
        }

        if (!connus.Add(chemin) || connus.Count > NombreMaximal)
        {
            throw new RefusException("Le contenu de ce paquet est anormal : installation refusée.");
        }

        return chemin;
    }

    /// <summary>
    /// Écrit un fichier et renvoie le nouveau total. La taille annoncée peut mentir : seuls les octets reçus comptent.
    /// </summary>
    static long Ecrire(Stream contenu, string cible, long total, CancellationToken annulation)
    {
        var tampon = new byte[1 << 16];
        int lus;

        Directory.CreateDirectory(Path.GetDirectoryName(cible)!);
        using var sortie = File.Create(cible);

        do
        {
            annulation.ThrowIfCancellationRequested();
            lus = contenu.Read(tampon, 0, tampon.Length);
            total += lus;

            if (total > TailleMaximale)
            {
                throw new RefusException("Ce paquet est anormalement gros : installation refusée.");
            }

            sortie.Write(tampon, 0, lus);
        } while (lus > 0);

        return total;
    }

    /// <summary>« Dolphin-x64/ » si tous les fichiers sont dans ce dossier, sinon une chaîne vide.</summary>
    static string TrouverEnveloppe(IArchive archive)
    {
        var enveloppe = "";

        foreach (var entree in archive.Entries)
        {
            string chemin;
            int separateur;

            if (entree.IsDirectory)
            {
                continue;
            }

            chemin = Controler(entree.Key);
            separateur = chemin.IndexOf('/');

            if (separateur < 0)
            {
                return "";
            }

            if (enveloppe == "")
            {
                enveloppe = chemin[..(separateur + 1)];
            }

            if (!chemin.StartsWith(enveloppe, StringComparison.Ordinal))
            {
                return "";
            }
        }

        return enveloppe;
    }

    static string Controler(string? cle)
    {
        var chemin = (cle ?? "").Replace('\\', '/');

        if (chemin.StartsWith("./", StringComparison.Ordinal))
        {
            chemin = chemin[2..];
        }

        if (!EstSur(chemin))
        {
            throw new RefusException("Ce paquet contient un chemin anormal : installation refusée.");
        }

        return chemin;
    }

    /// <summary>Vrai si ce chemin relatif reste dans son dossier, sous Windows comme sous Linux.</summary>
    public static bool EstSur(string chemin)
    {
        foreach (var partie in chemin.Split('/'))
        {
            if (
                partie is "" or "." or ".."
                || partie.EndsWith('.')
                || partie.EndsWith(' ')
                || partie.IndexOfAny(CaracteresInterdits) >= 0
                || partie.Any(char.IsControl)
            )
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Programme de l'émulateur : le moins profond, puis le plus gros.</summary>
    public static string TrouverProgramme(string dossier, List<string> fichiers, string modele)
    {
        string? meilleur = null;
        var meilleureProfondeur = 0;
        var meilleureTaille = 0L;

        foreach (var fichier in fichiers)
        {
            var nom = fichier[(fichier.LastIndexOf('/') + 1)..];
            var profondeur = fichier.Count(caractere => caractere == '/');
            long taille;

            if (!EstProgramme(nom, modele))
            {
                continue;
            }

            taille = new FileInfo(Path.Combine(dossier, fichier)).Length;

            if (
                meilleur is null
                || profondeur < meilleureProfondeur
                || (profondeur == meilleureProfondeur && taille > meilleureTaille)
            )
            {
                meilleur = fichier;
                meilleureProfondeur = profondeur;
                meilleureTaille = taille;
            }
        }

        if (meilleur is not null)
        {
            return meilleur;
        }

        if (modele != "")
        {
            throw new RefusException($"Le programme « {modele} » est absent de ce paquet.");
        }

        throw new RefusException("Ce paquet ne contient aucun programme Windows.");
    }

    static bool EstProgramme(string nom, string modele)
    {
        if (!nom.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (modele != "")
        {
            return CorrespondAuModele(modele, nom);
        }

        return !ProgrammesAnnexes.Any(annexe => nom.Contains(annexe, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Vrai si ce nom suit un modèle où « * » remplace une partie.</summary>
    public static bool CorrespondAuModele(string modele, string nom)
    {
        return FileSystemName.MatchesSimpleExpression(modele, nom, ignoreCase: true);
    }
}
