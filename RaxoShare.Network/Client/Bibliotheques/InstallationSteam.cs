using System.Globalization;
using System.Text.RegularExpressions;

namespace RaxoShare.Network.Client;

/// <summary>Ce que Steam a enregistré sur ce PC : comptes utilisés et jeux installés. Rien n'y est modifié.</summary>
public sealed partial class InstallationSteam(string dossier)
{
    /// <summary>Bit de « StateFlags » d'un jeu complètement installé.</summary>
    const int EtatInstalle = 4;

    [GeneratedRegex("\"(7656\\d{13})\"\\s*\\{([^}]*)\\}")]
    private static partial Regex CompteEnregistre();

    [GeneratedRegex("\"MostRecent\"\\s+\"1\"", RegexOptions.IgnoreCase)]
    private static partial Regex CompteRecent();

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex CheminBibliotheque();

    [GeneratedRegex("\"StateFlags\"\\s+\"(\\d+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex EtatDuJeu();

    [GeneratedRegex("^appmanifest_(\\d+)\\.acf$", RegexOptions.IgnoreCase)]
    private static partial Regex NomManifeste();

    /// <summary>SteamID du dernier compte utilisé, ou un texte vide.</summary>
    public string RecentAccount()
    {
        var contenu = Lire(Path.Combine(dossier, "config", "loginusers.vdf"));
        var trouve = "";

        foreach (Match compte in CompteEnregistre().Matches(contenu))
        {
            if (trouve == "" || CompteRecent().IsMatch(compte.Groups[2].Value))
            {
                trouve = compte.Groups[1].Value;
            }
        }

        return trouve;
    }

    public HashSet<string> InstalledIds()
    {
        var installes = new HashSet<string>();

        foreach (var bibliotheque in Bibliotheques())
        {
            var manifestes = Path.Combine(bibliotheque, "steamapps");

            // Un disque amovible peut être débranché.
            if (!Directory.Exists(manifestes))
            {
                continue;
            }

            foreach (var fichier in Directory.EnumerateFiles(manifestes, "appmanifest_*.acf"))
            {
                var nom = NomManifeste().Match(Path.GetFileName(fichier));

                if (nom.Success && EstInstalle(Lire(fichier)))
                {
                    installes.Add(nom.Groups[1].Value);
                }
            }
        }

        return installes;
    }

    HashSet<string> Bibliotheques()
    {
        var contenu = Lire(Path.Combine(dossier, "steamapps", "libraryfolders.vdf"));
        var chemins = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(dossier) };

        foreach (Match chemin in CheminBibliotheque().Matches(contenu))
        {
            chemins.Add(Path.GetFullPath(chemin.Groups[1].Value.Replace(@"\\", @"\")));
        }

        return chemins;
    }

    static bool EstInstalle(string manifeste)
    {
        var etat = EtatDuJeu().Match(manifeste);
        int valeur;

        if (!etat.Success)
        {
            return false;
        }

        if (!int.TryParse(etat.Groups[1].Value, CultureInfo.InvariantCulture, out valeur))
        {
            return false;
        }

        return (valeur & EtatInstalle) != 0;
    }

    static string Lire(string fichier)
    {
        try
        {
            if (File.Exists(fichier))
            {
                return File.ReadAllText(fichier);
            }
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            // Steam est en train de l'écrire : relu au prochain passage.
        }

        return "";
    }
}
