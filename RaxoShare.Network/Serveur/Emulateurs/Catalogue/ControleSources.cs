using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Contrôle les sources d'émulateurs ajoutées dans le backoffice.</summary>
public static class ControleSources
{
    const int MaxNom = 60;
    const int MaxAdresse = 500;
    const int MaxModele = 120;
    const int MaxArguments = 200;
    const int MaxConsoles = 20;

    /// <summary>Source prête à être enregistrée, ou un refus qui dit quoi corriger.</summary>
    public static SourceEmulateur Verifier(string id, DemandeSourceEmulateur demande)
    {
        var nom = Nettoyer(demande.Name, MaxNom, "Le nom");
        var type = demande.Kind ?? "";
        var filtre = Nettoyer(demande.Filter, MaxModele, "Le nom du paquet");
        var programme = Nettoyer(demande.Program, MaxModele, "Le nom du programme");
        var consoles = LireConsoles(demande.Platforms);
        string? arguments = null;
        string adresse;

        if (nom == "")
        {
            throw new RefusException("Donnez un nom à cet émulateur.");
        }

        if (!TypesSource.Ajoutables.Contains(type))
        {
            throw new RefusException("Choisissez le type de la source.");
        }

        if (programme != "" && !programme.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new RefusException("Le nom du programme se termine par .exe.");
        }

        if (consoles.Count > 0)
        {
            arguments = Nettoyer(demande.Arguments, MaxArguments, "Le texte des options de lancement");
        }

        adresse = VerifierAdresse(type, Nettoyer(demande.Address, MaxAdresse, "Le texte de l'adresse"));

        return new SourceEmulateur(
            id,
            nom,
            "",
            consoles,
            type,
            adresse,
            filtre,
            programme,
            arguments,
            Custom: true
        );
    }

    static string Nettoyer(string? texte, int maximum, string libelle)
    {
        var valeur = (texte ?? "").Trim();

        if (valeur.Length > maximum || valeur.Any(char.IsControl))
        {
            throw new RefusException($"{libelle} est trop long ou contient un caractère interdit.");
        }

        return valeur;
    }

    static List<string> LireConsoles(List<string>? demandees)
    {
        var consoles = new List<string>();

        foreach (var demandee in demandees ?? [])
        {
            var console = Nettoyer(demandee, MaxNom, "Le nom d'une console");

            if (console != "" && !consoles.Contains(console))
            {
                consoles.Add(console);
            }
        }

        if (consoles.Count > MaxConsoles)
        {
            throw new RefusException($"Choisissez {MaxConsoles} consoles au plus.");
        }

        return consoles;
    }

    static string VerifierAdresse(string type, string texte)
    {
        Uri? adresse;
        List<string> parties;

        if (
            !Uri.TryCreate(texte, UriKind.Absolute, out adresse)
            || adresse.Scheme != Uri.UriSchemeHttps
            || !adresse.IsDefaultPort
            || adresse.UserInfo != ""
        )
        {
            throw new RefusException("Indiquez une adresse complète, qui commence par https://.");
        }

        if (type == TypesSource.Direct)
        {
            if (!OuvreurPaquet.EstPaquet(adresse.AbsolutePath))
            {
                throw new RefusException("Un lien direct doit mener à un fichier .zip ou .7z.");
            }

            return adresse.AbsoluteUri;
        }

        if (type == TypesSource.GitHub && adresse.Host != "github.com")
        {
            throw new RefusException("Une source GitHub commence par https://github.com/.");
        }

        parties = LirePartiesDuProjet(adresse);

        if (parties.Count < 2 || (parties.Count > 2 && type != TypesSource.GitLab))
        {
            throw new RefusException("Indiquez la page du projet, par exemple https://github.com/auteur/projet.");
        }

        return $"https://{adresse.Host}/{string.Join('/', parties)}";
    }

    /// <summary>« auteur » et « projet », même si l'adresse mène à la page des versions.</summary>
    static List<string> LirePartiesDuProjet(Uri adresse)
    {
        var parties = new List<string>();

        foreach (var partie in adresse.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (partie is "releases" or "-")
            {
                break;
            }

            parties.Add(partie);
        }

        return parties;
    }
}
