namespace RaxoShare.Setup.Launcher;

/// <summary>Contrôle du dossier choisi pour installer le launcher.</summary>
static class DossierInstallation
{
    const string NomDossier = "RaxoShare";

    public static readonly string ParDefaut = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs",
        NomDossier
    );

    /// <summary>Ajoute « RaxoShare » au dossier désigné avec Parcourir : les fichiers ne se mêlent pas aux autres.</summary>
    public static string Completer(string choisi)
    {
        string dossier = Path.TrimEndingDirectorySeparator(choisi);

        if (Path.GetFileName(dossier).Equals(NomDossier, StringComparison.OrdinalIgnoreCase))
        {
            return dossier;
        }

        return Path.Combine(dossier, NomDossier);
    }

    public static string Normaliser(string dossier)
    {
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(dossier));
    }

    public static bool Identiques(string premier, string second)
    {
        return Normaliser(premier).Equals(Normaliser(second), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Problème visible dès la saisie ; null si le chemin convient.</summary>
    public static string? Probleme(string dossier)
    {
        string? racine;

        if (dossier == "")
        {
            return "Indiquez un dossier.";
        }

        if (
            !Path.IsPathFullyQualified(dossier)
            || dossier.StartsWith(@"\\")
            || dossier.IndexOfAny(['"', '<', '>', '|', '?', '*', '/']) >= 0
            || dossier.LastIndexOf(':') != 1
        )
        {
            return @"Indiquez un chemin complet sur un disque de ce PC, comme D:\Programmes\RaxoShare.";
        }

        racine = Path.GetPathRoot(dossier);

        if (!Directory.Exists(racine))
        {
            return $"Le disque {racine} est introuvable.";
        }

        if (Normaliser(dossier).Equals(racine, StringComparison.OrdinalIgnoreCase))
        {
            return "Choisissez un dossier, pas le disque entier.";
        }

        return null;
    }

    /// <summary>Essaie d'écrire dans le dossier, puis retire ce qui a été créé. Renvoie le problème trouvé.</summary>
    public static string? ProblemeEcriture(string dossier)
    {
        List<string> crees = DossiersAbsents(dossier);
        string essai = Path.Combine(dossier, $"essai-{Guid.NewGuid():n}.tmp");

        try
        {
            Directory.CreateDirectory(dossier);
            File.WriteAllText(essai, "");
            File.Delete(essai);
            return null;
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            return "Windows refuse d'écrire dans ce dossier. Choisissez-en un autre, hors de « Program Files ».";
        }
        finally
        {
            Retirer(crees);
        }
    }

    /// <summary>Dossiers à créer pour que celui-ci existe, du plus profond au plus proche de la racine.</summary>
    static List<string> DossiersAbsents(string dossier)
    {
        List<string> absents = [];
        string? courant = Normaliser(dossier);

        while (courant is not null && !Directory.Exists(courant))
        {
            absents.Add(courant);
            courant = Path.GetDirectoryName(courant);
        }

        return absents;
    }

    static void Retirer(List<string> dossiers)
    {
        foreach (string dossier in dossiers)
        {
            try
            {
                if (Directory.Exists(dossier))
                {
                    Directory.Delete(dossier); // refusé s'il n'est pas vide
                }
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
            {
                return;
            }
        }
    }
}
