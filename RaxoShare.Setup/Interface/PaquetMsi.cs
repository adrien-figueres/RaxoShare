using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace RaxoShare.Setup.Interface;

/// <summary>Paquet .msi embarqué dans un installateur : extraction, puis installation par Windows sans autre fenêtre.</summary>
public static class PaquetMsi
{
    const int ReussiteAvecRedemarrage = 3010;
    const int InstallationEnCours = 1618;
    const int ProduitInstalle = 5;
    const int EssaisSiOccupe = 5;

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    static extern uint MsiOpenPackageExW(string chemin, uint options, out uint produit);

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    static extern uint MsiGetProductPropertyW(uint produit, string nom, StringBuilder valeur, ref uint longueur);

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    static extern int MsiQueryProductStateW(string code);

    [DllImport("msi.dll")]
    static extern uint MsiCloseHandle(uint poignee);

    /// <summary>Copie dans ce dossier le .msi embarqué dans l'installateur, et renvoie son chemin.</summary>
    public static string Extraire(string ressource, string dossier)
    {
        var chemin = Path.Combine(dossier, ressource);
        using var entree = Assembly.GetEntryAssembly()!.GetManifestResourceStream(ressource);

        if (entree is null)
        {
            throw new InvalidOperationException("Cet installateur est incomplet. Reconstruisez-le avec Construire.ps1.");
        }

        using var sortie = File.Create(chemin);
        entree.CopyTo(sortie);
        return chemin;
    }

    /// <summary>
    /// Installe le paquet et attend la fin. Les options sont de la forme NOM="valeur" : la mise entre guillemets
    /// automatique de .NET les casserait, d'où la chaîne unique.
    /// </summary>
    public static void Installer(string chemin, string options, string journal, string autreVersion)
    {
        var args = $"/i \"{chemin}\" /qn /norestart {options} /l*v \"{journal}\"";

        if (DejaInstalle(chemin))
        {
            args += " REINSTALL=ALL REINSTALLMODE=amus";
        }

        Executer(args, journal, autreVersion);
    }

    /// <summary>
    /// Retire cette version exacte si elle est installée. Windows ne sait pas la déplacer : pour changer de dossier, il
    /// faut la retirer puis l'installer de nouveau.
    /// </summary>
    public static void Retirer(string chemin, string journal)
    {
        if (DejaInstalle(chemin))
        {
            Executer($"/x \"{chemin}\" /qn /norestart /l*v \"{journal}\"", journal, "");
        }
    }

    static void Executer(string args, string journal, string autreVersion)
    {
        int code = Lancer(args);

        // Windows Installer reste parfois occupé quelques instants après une autre opération.
        for (int essai = 0; essai < EssaisSiOccupe && code == InstallationEnCours; essai++)
        {
            Thread.Sleep(2000);
            code = Lancer(args);
        }

        if (code is 0 or ReussiteAvecRedemarrage)
        {
            return;
        }

        throw new InvalidOperationException(
            code switch
            {
                InstallationEnCours => "Une autre installation est en cours sur ce PC. Attendez sa fin, puis réessayez.",
                1638 => autreVersion,
                _ => $"Windows a refusé l'installation (code {code}). Le détail est dans {journal}",
            }
        );
    }

    static int Lancer(string args)
    {
        using var processus = Process.Start(
            new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), args)
            {
                UseShellExecute = false,
            }
        )!;

        processus.WaitForExit();
        return processus.ExitCode;
    }

    /// <summary>Vrai si cette version exacte est déjà installée : il faut alors demander une réinstallation.</summary>
    static bool DejaInstalle(string chemin)
    {
        var code = new StringBuilder(64);
        uint longueur = 64;
        uint paquet;

        if (MsiOpenPackageExW(chemin, 1, out paquet) != 0)
        {
            return false;
        }

        try
        {
            return MsiGetProductPropertyW(paquet, "ProductCode", code, ref longueur) == 0
                && MsiQueryProductStateW(code.ToString()) == ProduitInstalle;
        }
        finally
        {
            MsiCloseHandle(paquet);
        }
    }
}
