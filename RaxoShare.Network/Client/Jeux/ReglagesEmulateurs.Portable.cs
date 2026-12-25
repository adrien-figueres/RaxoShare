using System.Diagnostics;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>
/// Mode portable : réglages, BIOS et sauvegardes rangés dans le dossier de l'émulateur. Ceux du profil Windows sont
/// copiés, jamais effacés.
/// </summary>
public sealed partial class ReglagesEmulateurs
{
    /// <summary>Dossiers que l'émulateur refait tout seul.</summary>
    static readonly string[] Inutiles = ["cache", "log", "logs", "crash_dumps"];

    /// <summary>Dossiers livrés avec l'émulateur : ce qui s'y trouve déjà est gardé.</summary>
    static readonly string[] LivresAvecEmulateur = ["bios", "resources", "shaders"];

    /// <summary>
    /// Passe un émulateur en mode portable, en copiant ce que le profil Windows contient. Renvoie faux s'il n'y avait
    /// rien à faire. Le mode n'est activé qu'une fois la copie complète : interrompue, elle sera reprise.
    /// </summary>
    public bool MakePortable(string programme, string executable)
    {
        var profil = ProfilEmulateur.Trouver(programme);

        if (profil is null || !File.Exists(executable))
        {
            return false;
        }

        var dossierEmulateur = Path.GetDirectoryName(executable)!;
        var destination = profil.DonneesPortables(dossierEmulateur);
        var portable = profil.EstPortable(dossierEmulateur);

        var source = DossiersDuProfil(profil)
            .FirstOrDefault(dossier => File.Exists(Path.Combine(dossier, profil.Principal)));

        if (portable && (source is null || File.Exists(Path.Combine(destination, profil.Principal))))
        {
            return false;
        }

        if (EstOuvert(profil))
        {
            throw new IOException("Fermez d'abord l'émulateur.");
        }

        if (source is not null)
        {
            CopierProfil(profil, source, destination, dossierEmulateur);
        }

        ActiverModePortable(profil, dossierEmulateur, destination);
        return true;
    }

    static bool EstOuvert(ProfilEmulateur profil)
    {
        var ouvert = false;

        foreach (var processus in Process.GetProcesses())
        {
            using (processus)
            {
                if (profil.Programme.IsMatch(processus.ProcessName + ".exe"))
                {
                    ouvert = true;
                }
            }
        }

        return ouvert;
    }

    static void ActiverModePortable(ProfilEmulateur profil, string dossierEmulateur, string destination)
    {
        Directory.CreateDirectory(destination);

        if (profil.MarqueurInstalle is not null)
        {
            var marqueur = Path.Combine(dossierEmulateur, profil.MarqueurInstalle);

            if (File.Exists(marqueur))
            {
                File.Move(marqueur, marqueur + ProfilEmulateur.SuffixeCopie, true);
            }
        }

        if (profil.Marqueurs.Length > 0 && !profil.EstPortable(dossierEmulateur))
        {
            File.WriteAllText(Path.Combine(dossierEmulateur, profil.Marqueurs[0]), "");
        }
    }

    // ---------- copie ----------
    static void CopierProfil(ProfilEmulateur profil, string source, string destination, string dossierEmulateur)
    {
        var temporaire = Path.Combine(dossierEmulateur, ProfilEmulateur.DossierTemporaire);
        var fichiers = FichiersACopier(source);
        var besoin = fichiers.Sum(fichier => new FileInfo(Path.Combine(source, fichier)).Length);

        if (besoin > RepertoiresLocaux.Space(dossierEmulateur).Free)
        {
            throw new IOException("Espace disque insuffisant pour copier les réglages et sauvegardes de l'émulateur.");
        }

        if (Directory.Exists(temporaire))
        {
            Directory.Delete(temporaire, true);
        }

        foreach (var fichier in fichiers)
        {
            var copie = Path.Combine(temporaire, fichier);
            Directory.CreateDirectory(Path.GetDirectoryName(copie)!);
            File.Copy(Path.Combine(source, fichier), copie);
            AdapterChemins(profil, fichier, copie, source, destination, dossierEmulateur);
        }

        // Dossier créé d'un seul coup : pour certains émulateurs, sa présence active déjà le mode portable.
        if (profil.DossierPortable != "" && !Directory.Exists(destination))
        {
            Directory.Move(temporaire, destination);
            return;
        }

        // Le réglage principal en dernier : une copie interrompue sera reprise.
        foreach (var fichier in fichiers.OrderBy(relatif => EstPrincipal(profil, relatif)))
        {
            Placer(Path.Combine(temporaire, fichier), Path.Combine(destination, fichier), fichier);
        }

        Directory.Delete(temporaire, true);
    }

    static bool EstPrincipal(ProfilEmulateur profil, string fichier)
    {
        return fichier.Replace('\\', '/').Equals(profil.Principal, StringComparison.OrdinalIgnoreCase);
    }

    static string PremierDossier(string fichier)
    {
        return fichier.Split('/', '\\')[0];
    }

    /// <summary>Chemins relatifs des fichiers du profil, sans les caches ni les raccourcis vers d'autres dossiers.</summary>
    static List<string> FichiersACopier(string source)
    {
        var fichiers = new List<string>();

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = false,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };

        foreach (var fichier in Directory.EnumerateFiles(source, "*", options))
        {
            var relatif = Path.GetRelativePath(source, fichier);
            var aLaRacine = PremierDossier(relatif) == relatif;

            if (aLaRacine || !Inutiles.Contains(PremierDossier(relatif), StringComparer.OrdinalIgnoreCase))
            {
                fichiers.Add(relatif);
            }
        }

        return fichiers;
    }

    /// <summary>Les réglages qui citaient l'ancien dossier citent le nouveau.</summary>
    static void AdapterChemins(
        ProfilEmulateur profil,
        string fichier,
        string copie,
        string source,
        string destination,
        string dossierEmulateur
    )
    {
        if (!profil.Accepte(fichier.Replace('\\', '/')))
        {
            return;
        }

        var texte = File.ReadAllText(copie);
        var marque = NettoyeurReglages.MarquerDossiers(texte, source, null, null);
        var adapte = NettoyeurReglages.Demarquer(marque, destination, dossierEmulateur);

        if (adapte != texte)
        {
            File.WriteAllText(copie, adapte);
        }
    }

    static void Placer(string copie, string place, string relatif)
    {
        if (File.Exists(place))
        {
            if (LivresAvecEmulateur.Contains(PremierDossier(relatif), StringComparer.OrdinalIgnoreCase))
            {
                return;
            }

            if (!File.Exists(place + ProfilEmulateur.SuffixeCopie))
            {
                File.Move(place, place + ProfilEmulateur.SuffixeCopie);
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(place)!);
        File.Move(copie, place, true);
    }
}
