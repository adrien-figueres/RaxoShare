using System.Text.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Place occupée par les dossiers partagés et volume envoyé chaque jour par chacun, pour appliquer les limites. Les
/// envois en cours sont comptés au fur et à mesure : plusieurs envois simultanés ne dépassent donc pas une limite.
/// </summary>
public sealed class SuiviEnvois
{
    static readonly TimeSpan DureeMesure = TimeSpan.FromMinutes(10);

    static readonly EnumerationOptions ToutLeDossier = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    /// <summary>Volume envoyé pendant une journée, par dossier et par compte.</summary>
    sealed record Journee(DateOnly Jour, Dictionary<string, long> Volumes);

    sealed class Place
    {
        public long Mesuree { get; set; }
        public long EnCours { get; set; }
        public DateTime Date { get; set; }
    }

    readonly Lock _verrou = new();
    readonly string _fichier;
    readonly Dictionary<string, Place> _places = [];
    Journee _journee;

    public SuiviEnvois(string donnees)
    {
        _fichier = Path.Combine(donnees, "envois-dossiers.json");
        _journee = Lire(_fichier);
    }

    static Journee Lire(string fichier)
    {
        var vide = new Journee(Aujourdhui(), []);

        try
        {
            if (!File.Exists(fichier))
            {
                return vide;
            }

            return JsonSerializer.Deserialize<Journee>(File.ReadAllText(fichier)) ?? vide;
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException or JsonException)
        {
            // Un compteur illisible ne doit pas empêcher le serveur de démarrer.
            return vide;
        }
    }

    static DateOnly Aujourdhui()
    {
        return DateOnly.FromDateTime(DateTime.Now);
    }

    static string Cle(RepertoirePartage partage, IdentiteDossiers identite)
    {
        return partage.Id + "/" + (identite.Compte ?? identite.Role);
    }

    /// <summary>Compte ces octets avant de les écrire, ou refuse s'ils dépassent une limite.</summary>
    public void Reserver(RepertoirePartage partage, IdentiteDossiers identite, long octets)
    {
        var limites = partage.Limits;

        if (limites is null)
        {
            return;
        }

        if (limites.Quota > 0)
        {
            MesurerSiBesoin(partage);
        }

        lock (_verrou)
        {
            ChangerDeJour();

            var place = PlaceDe(partage.Id);
            var cle = Cle(partage, identite);
            var envoyes = _journee.Volumes.GetValueOrDefault(cle);

            if (limites.Quota > 0 && place.Mesuree + place.EnCours + octets > limites.Quota)
            {
                throw new RefusException(
                    $"Ce dossier partagé est plein : sa taille est limitée à {EnClair(limites.Quota)}.",
                    507
                );
            }

            if (limites.Daily > 0 && envoyes + octets > limites.Daily)
            {
                throw new RefusException(
                    $"Vous avez atteint la limite d'envoi de ce dossier : {EnClair(limites.Daily)} par jour.",
                    403
                );
            }

            place.EnCours += octets;
            _journee.Volumes[cle] = envoyes + octets;
        }
    }

    /// <summary>Fin d'un envoi : les octets restent comptés s'il a réussi, et sont rendus sinon.</summary>
    public void Terminer(RepertoirePartage partage, IdentiteDossiers identite, long octets, bool reussi)
    {
        if (partage.Limits is null)
        {
            return;
        }

        lock (_verrou)
        {
            var place = PlaceDe(partage.Id);
            var cle = Cle(partage, identite);

            place.EnCours = Math.Max(0, place.EnCours - octets);

            if (reussi)
            {
                place.Mesuree += octets;
            }
            else
            {
                _journee.Volumes[cle] = Math.Max(0, _journee.Volumes.GetValueOrDefault(cle) - octets);
            }

            if (partage.Limits.Daily > 0)
            {
                Enregistrer();
            }
        }
    }

    /// <summary>Oblige à mesurer de nouveau ce dossier, après une suppression ou un remplacement.</summary>
    public void Oublier(string idPartage)
    {
        lock (_verrou)
        {
            PlaceDe(idPartage).Date = default;
        }
    }

    Place PlaceDe(string idPartage)
    {
        Place? place = _places.GetValueOrDefault(idPartage);

        if (place is null)
        {
            place = new Place();
            _places[idPartage] = place;
        }

        return place;
    }

    void ChangerDeJour()
    {
        if (_journee.Jour != Aujourdhui())
        {
            _journee = new Journee(Aujourdhui(), []);
        }
    }

    /// <summary>La mesure d'un grand dossier est longue : elle se fait hors du verrou.</summary>
    void MesurerSiBesoin(RepertoirePartage partage)
    {
        long taille = 0;

        lock (_verrou)
        {
            if (DateTime.UtcNow - PlaceDe(partage.Id).Date < DureeMesure)
            {
                return;
            }
        }

        try
        {
            foreach (var fichier in new DirectoryInfo(partage.Path).EnumerateFiles("*", ToutLeDossier))
            {
                // Un envoi en cours est déjà compté.
                if (!fichier.Name.StartsWith(".raxo-", StringComparison.Ordinal))
                {
                    taille += fichier.Length;
                }
            }
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            throw new RefusException("Le serveur ne peut pas mesurer la place occupée par ce dossier.", 503);
        }

        lock (_verrou)
        {
            var place = PlaceDe(partage.Id);

            place.Mesuree = taille;
            place.Date = DateTime.UtcNow;
        }
    }

    void Enregistrer()
    {
        try
        {
            File.WriteAllText(_fichier + ".tmp", JsonSerializer.Serialize(_journee));
            File.Move(_fichier + ".tmp", _fichier, true);
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            // Le compte reste en mémoire : il sera enregistré au prochain envoi.
        }
    }

    public static string EnClair(long octets)
    {
        string[] unites = ["o", "Ko", "Mo", "Go", "To"];
        double valeur = octets;
        var rang = 0;

        while (valeur >= 1024 && rang < unites.Length - 1)
        {
            valeur /= 1024;
            rang++;
        }

        return $"{valeur:0.#} {unites[rang]}";
    }
}
