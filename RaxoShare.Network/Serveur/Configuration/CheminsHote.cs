using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Avec Docker, le serveur voit « /library/Emulateurs » là où l'utilisateur a choisi « E:\Emulateurs ». Cette classe
/// convertit les chemins dans les deux sens. Hors de Docker, elle ne change rien.
/// </summary>
public sealed class CheminsHote
{
    const string FichierMontages = "/proc/self/mountinfo";

    /// <summary>Dossiers de Linux et du serveur : ils ne viennent pas de l'utilisateur.</summary>
    static readonly string[] DossiersInternes =
    [
        "/data",
        "/dev",
        "/etc",
        "/proc",
        "/releases",
        "/run",
        "/sys",
        "/tmp",
    ];

    /// <summary>Chemins réels, sans séparateur final, par chemin du conteneur.</summary>
    readonly Dictionary<string, string> _cheminsReels = new(StringComparer.Ordinal);

    /// <summary>Dossiers donnés au conteneur par compose.yaml.</summary>
    readonly List<string> _montages = [];

    /// <summary>Aucune conversion : le serveur voit les vrais chemins.</summary>
    public static CheminsHote Aucun { get; } = new([], null);

    /// <param name="lignesMontages">Lignes de « /proc/self/mountinfo ».</param>
    /// <param name="cheminsDeclares">
    /// Valeur de RAXO_CHEMINS, « /library=E:|/jeux=D:/Jeux », pour les systèmes où Docker ne donne pas le chemin réel.
    /// </param>
    public CheminsHote(IEnumerable<string> lignesMontages, string? cheminsDeclares)
    {
        foreach (var ligne in lignesMontages)
        {
            LireMontage(ligne);
        }

        DeduireParents();
        LireCheminsDeclares(cheminsDeclares ?? "");
    }

    /// <summary>Conversion adaptée au système en cours.</summary>
    public static CheminsHote Lire(string? cheminsDeclares)
    {
        if (!RoutesAdministration.Container || !File.Exists(FichierMontages))
        {
            return Aucun;
        }

        return new CheminsHote(File.ReadAllLines(FichierMontages), cheminsDeclares);
    }

    /// <summary>Dossiers de départ pour parcourir ce que Docker donne au serveur.</summary>
    public List<string> Racines
    {
        get
        {
            var racines = new List<string>();

            foreach (var montage in _montages)
            {
                var racine = RacineDe(montage);

                if (!racines.Contains(racine))
                {
                    racines.Add(racine);
                }
            }

            return racines;
        }
    }

    /// <summary>Chemin à montrer à l'utilisateur.</summary>
    public string VersHote(string chemin)
    {
        var courant = chemin;

        while (courant != "")
        {
            if (_cheminsReels.ContainsKey(courant))
            {
                return Presenter(_cheminsReels[courant], chemin[courant.Length..]);
            }

            courant = Parent(courant);
        }

        return chemin;
    }

    /// <summary>Chemin que le serveur peut ouvrir, à partir d'un chemin réel ou d'un chemin du conteneur.</summary>
    public string VersServeur(string chemin)
    {
        var cheminNormalise = Normaliser(chemin);
        var meilleurReel = "";
        string? meilleurServeur = null;
        string resultat;

        if (_montages.Count == 0)
        {
            return chemin;
        }

        foreach (var paire in _cheminsReels)
        {
            var plusPrecis = meilleurServeur is null || paire.Value.Length > meilleurReel.Length;

            if (plusPrecis && Contient(paire.Value, cheminNormalise))
            {
                meilleurReel = paire.Value;
                meilleurServeur = paire.Key;
            }
        }

        if (meilleurServeur is null)
        {
            if (EstWindows(cheminNormalise))
            {
                throw Inaccessible(chemin);
            }

            return chemin;
        }

        resultat = meilleurServeur + cheminNormalise[meilleurReel.Length..].Replace('\\', '/');

        if (!EstDonneAuConteneur(resultat))
        {
            throw Inaccessible(chemin);
        }

        return resultat;
    }

    /// <summary>Nom du disque qui contient ce dossier : « E:\ » sous Windows, sinon le chemin réel.</summary>
    public string Disque(string chemin)
    {
        var cheminReel = VersHote(chemin);

        if (cheminReel.Length >= 3 && cheminReel[1] == ':')
        {
            return cheminReel[..3];
        }

        return cheminReel;
    }

    /// <summary>
    /// Vrai pour « /library/Launchbox », dont seuls des sous-dossiers viennent de l'utilisateur : son espace libre est
    /// celui de Docker, pas celui du vrai disque.
    /// </summary>
    public bool EstIntermediaire(string chemin)
    {
        foreach (var montage in _montages)
        {
            if (Contient(montage, chemin))
            {
                return false;
            }
        }

        foreach (var montage in _montages)
        {
            if (Contient(chemin, montage))
            {
                return true;
            }
        }

        return false;
    }

    static RefusException Inaccessible(string chemin)
    {
        return new RefusException(
            $"Docker ne donne pas accès à « {chemin} ». Ajoutez ce dossier aux « volumes » de compose.yaml, puis lancez « docker compose up -d »."
        );
    }

    // ---------- lecture des montages ----------
    void LireMontage(string ligne)
    {
        var separation = ligne.IndexOf(" - ", StringComparison.Ordinal);
        string[] champs;
        string dossier;
        string? disque;

        if (separation < 0)
        {
            return;
        }

        champs = ligne[..separation].Split(' ');

        if (champs.Length < 5)
        {
            return;
        }

        dossier = Decoder(champs[4]);

        if (dossier == "/" || EstInterne(dossier))
        {
            return;
        }

        _montages.Add(dossier);
        disque = DisqueWindows(ligne[separation..]);

        if (disque is not null)
        {
            _cheminsReels[dossier] = Normaliser(disque + Decoder(champs[3]));
        }
    }

    /// <summary>Docker Desktop indique le disque de Windows dans les options : « aname=drvfs;path=E:\;uid=0 ».</summary>
    static string? DisqueWindows(string options)
    {
        const string Debut = "aname=drvfs;path=";
        var position = options.IndexOf(Debut, StringComparison.Ordinal);
        int fin;

        if (position < 0)
        {
            return null;
        }

        position += Debut.Length;
        fin = options.IndexOf(';', position);

        if (fin < 0)
        {
            return null;
        }

        return Decoder(options[position..fin]).TrimEnd('\\', '/');
    }

    /// <summary>Linux écrit les espaces et les barres inverses sous forme de code : « \040 », « \134 ».</summary>
    static string Decoder(string texte)
    {
        return texte
            .Replace(@"\040", " ")
            .Replace(@"\011", "\t")
            .Replace(@"\012", "\n")
            .Replace(@"\134", @"\");
    }

    /// <summary>
    /// « /library/Launchbox/Data » vient de « E:\Launchbox\Data » : « /library/Launchbox » vaut donc « E:\Launchbox ».
    /// </summary>
    void DeduireParents()
    {
        var deduits = new Dictionary<string, string>(StringComparer.Ordinal);
        var contradictoires = new HashSet<string>(StringComparer.Ordinal);

        foreach (var paire in _cheminsReels)
        {
            var dossier = paire.Key;
            var cheminReel = paire.Value;

            while (true)
            {
                var parent = Parent(dossier);
                var parentReel = ParentReel(cheminReel);
                var memeNom = dossier[parent.Length..].TrimStart('/') == cheminReel[parentReel.Length..].TrimStart('\\', '/');

                if (parent == "" || parentReel == "" || !memeNom || _cheminsReels.ContainsKey(parent))
                {
                    break;
                }

                if (deduits.ContainsKey(parent) && deduits[parent] != parentReel)
                {
                    contradictoires.Add(parent);
                }

                deduits[parent] = parentReel;
                dossier = parent;
                cheminReel = parentReel;
            }
        }

        foreach (var paire in deduits)
        {
            if (!contradictoires.Contains(paire.Key))
            {
                _cheminsReels[paire.Key] = paire.Value;
            }
        }
    }

    void LireCheminsDeclares(string cheminsDeclares)
    {
        foreach (var declaration in cheminsDeclares.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var separation = declaration.IndexOf('=');
            string dossier;
            string cheminReel;

            if (separation <= 0)
            {
                continue;
            }

            dossier = declaration[..separation].Trim().TrimEnd('/');
            cheminReel = declaration[(separation + 1)..].Trim();

            // Un chemin relatif (« ./jeux ») ne dit pas où se trouve le dossier.
            if (!cheminReel.StartsWith('/') && !EstWindows(cheminReel))
            {
                continue;
            }

            // Ce que Docker indique lui-même est plus sûr.
            if (!_cheminsReels.ContainsKey(dossier))
            {
                _cheminsReels[dossier] = Normaliser(cheminReel);
            }
        }
    }

    // ---------- outils ----------
    string RacineDe(string montage)
    {
        var racine = montage;
        var courant = montage;

        while (courant != "")
        {
            if (_cheminsReels.ContainsKey(courant))
            {
                racine = courant;
            }

            courant = Parent(courant);
        }

        return racine;
    }

    /// <summary>Vrai dans un dossier donné au conteneur, ou dans un dossier qui en contient un.</summary>
    bool EstDonneAuConteneur(string chemin)
    {
        foreach (var montage in _montages)
        {
            if (Contient(montage, chemin) || Contient(chemin, montage))
            {
                return true;
            }
        }

        return false;
    }

    static bool EstInterne(string chemin)
    {
        foreach (var dossier in DossiersInternes)
        {
            if (Contient(dossier, chemin))
            {
                return true;
            }
        }

        return false;
    }

    static bool EstWindows(string chemin)
    {
        var avecLettre = chemin.Length >= 2 && char.IsAsciiLetter(chemin[0]) && chemin[1] == ':';

        return avecLettre || chemin.StartsWith(@"\\", StringComparison.Ordinal);
    }

    /// <summary>Vrai si chemin est ce dossier ou se trouve dedans. Windows ignore les majuscules.</summary>
    static bool Contient(string dossier, string chemin)
    {
        var comparaison = StringComparison.Ordinal;

        if (EstWindows(dossier))
        {
            comparaison = StringComparison.OrdinalIgnoreCase;
        }

        if (!chemin.StartsWith(dossier, comparaison))
        {
            return false;
        }

        return chemin.Length == dossier.Length || chemin[dossier.Length] is '/' or '\\';
    }

    /// <summary>Séparateurs du système d'origine, sans séparateur final.</summary>
    static string Normaliser(string chemin)
    {
        if (EstWindows(chemin))
        {
            return chemin.Replace('/', '\\').TrimEnd('\\');
        }

        return chemin.TrimEnd('/');
    }

    static string Presenter(string cheminReel, string suite)
    {
        var separateur = "/";
        string complet;

        if (EstWindows(cheminReel))
        {
            separateur = "\\";
        }

        complet = cheminReel + suite.Replace("/", separateur);

        // Une racine garde son séparateur : « E:\ » ou « / ».
        if (complet == "" || complet.EndsWith(':'))
        {
            return complet + separateur;
        }

        return complet;
    }

    static string Parent(string chemin)
    {
        return chemin[..Math.Max(0, chemin.LastIndexOf('/'))];
    }

    static string ParentReel(string cheminReel)
    {
        return cheminReel[..Math.Max(0, cheminReel.LastIndexOfAny(['\\', '/']))];
    }
}
