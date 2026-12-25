using System.Text.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Réglages du serveur, enregistrés dans « reglages.json », et emplacements des dossiers.</summary>
public sealed class ConfigurationServeur
{
    readonly Lock _verrou = new();

    readonly string _fichier;
    readonly string _donnees;
    readonly string _racine;
    readonly string _stockage;

    readonly ReglagesReseau _installes;
    public DonneesConfiguration Current { get; private set; }

    /// <summary>Dossier des données du serveur.</summary>
    public string Donnees => _donnees;

    /// <summary>Port et TLS en service, lus au démarrage.</summary>
    public ReglagesReseau Network { get; }

    /// <summary>Chemins réels des dossiers, à montrer à la place de ceux du conteneur Docker.</summary>
    public CheminsHote CheminsHote { get; }

    public ConfigurationServeur(
        string donnees,
        string bibliotheque = "/library",
        int port = 8443,
        bool tls12 = false,
        string? stockage = null,
        CheminsHote? cheminsHote = null
    )
    {
        CheminsHote = cheminsHote ?? CheminsHote.Aucun;
        _donnees = Path.GetFullPath(donnees);
        _racine = Path.GetFullPath(bibliotheque);
        _installes = new(port, tls12);
        Directory.CreateDirectory(_donnees);

        if (string.IsNullOrWhiteSpace(stockage))
        {
            _stockage = Path.Combine(_donnees, "repertoires");
        }
        else
        {
            _stockage = Path.GetFullPath(stockage);
        }

        _fichier = Path.Combine(_donnees, "reglages.json");

        if (File.Exists(_fichier))
        {
            Current = JsonSerializer.Deserialize<DonneesConfiguration>(File.ReadAllText(_fichier)) ?? new();
        }
        else
        {
            Current = new();
        }

        Network = WantedNetwork;
    }

    public ReglagesReseau WantedNetwork =>
        Current.Network is { } reseau && Current.NetworkBase == _installes ? reseau : _installes;

    public void Update(Func<DonneesConfiguration, DonneesConfiguration> changement)
    {
        lock (_verrou)
        {
            var suivant = changement(Current);
            File.WriteAllText(_fichier + ".tmp", JsonSerializer.Serialize(suivant));
            File.Move(_fichier + ".tmp", _fichier, true);
            Current = suivant;
        }
    }

    public void SetNetwork(ReglagesReseau reseau) =>
        Update(donnees =>
            donnees with
            {
                Network = reseau == _installes ? null : reseau,
                NetworkBase = reseau == _installes ? null : _installes,
            }
        );

    // ---------- emplacements ----------
    public string Default(string id) =>
        id switch
        {
            Emplacements.LaunchBox => Path.Combine(_racine, "Launchbox"),
            Emplacements.Emulators => Path.Combine(_racine, "Emulateurs"),
            Emplacements.Images => Path.Combine(Place(Emplacements.LaunchBox), "Images"),
            Emplacements.Videos => Path.Combine(Place(Emplacements.LaunchBox), "Videos"),
            Emplacements.Manuals => Path.Combine(Place(Emplacements.LaunchBox), "Manuals"),
            Emplacements.Captures or Emplacements.Photos => Path.Combine(_donnees, "media"),
            Emplacements.Backups => Path.Combine(_donnees, "sauvegardes"),
            Emplacements.Storage => _stockage,
            _ => "", // dossier de jeux séparé : facultatif
        };

    /// <summary>Dossier en service, ou une chaîne vide si cet emplacement facultatif n'est pas réglé.</summary>
    public string Place(string id) => Current.Places.GetValueOrDefault(id) ?? Default(id);

    /// <summary>Emplacements à montrer dans le backoffice, avec leurs chemins réels.</summary>
    public List<InfosEmplacement> List() =>
        [
            .. Emplacements.All.Select(id => new InfosEmplacement(
                id,
                CheminsHote.VersHote(Place(id)),
                CheminsHote.VersHote(Default(id)),
                Current.Places.ContainsKey(id),
                Emplacements.Written.Contains(id),
                ProblemeEnService(id)
            )),
        ];

    /// <summary>Fiches et visuels de LaunchBox : leur emplacement d'origine peut ne pas exister.</summary>
    static readonly string[] Facultatifs =
    [
        Emplacements.LaunchBox,
        Emplacements.Images,
        Emplacements.Videos,
        Emplacements.Manuals,
    ];

    string? ProblemeEnService(string id)
    {
        if (EstFacultatifEtAbsent(id))
        {
            return null;
        }

        return Probleme(id, Place(id));
    }

    /// <summary>Vrai si cet emplacement facultatif n'a jamais été choisi et n'existe pas.</summary>
    public bool EstFacultatifEtAbsent(string id)
    {
        if (!Facultatifs.Contains(id) || Current.Places.ContainsKey(id))
        {
            return false;
        }

        // Docker crée des dossiers vides à la place de ceux qui manquent.
        if (id == Emplacements.LaunchBox)
        {
            return !ContientDesFiches(Place(id));
        }

        return !Directory.Exists(Place(id));
    }

    static bool ContientDesFiches(string dossier)
    {
        return Directory.Exists(Path.Combine(dossier, "Data", "Platforms"));
    }

    /// <summary>
    /// Raison pour laquelle aucun jeu ne peut être proposé, ou null. Des fiches choisies à la main puis disparues
    /// comptent aussi : le disque est sans doute débranché, et le catalogue ne doit pas se vider pour autant.
    /// </summary>
    public string? ProblemeDeBibliotheque()
    {
        const string conseil = " Un administrateur peut choisir son emplacement dans le backoffice.";

        if (Current.Places.ContainsKey(Emplacements.LaunchBox) && !ContientDesFiches(Place(Emplacements.LaunchBox)))
        {
            return "La bibliothèque LaunchBox est introuvable." + conseil;
        }

        if (
            Directory.Exists(Place(Emplacements.Emulators))
            || DossiersDeJeux().Exists(dossier => Directory.Exists(dossier.Chemin))
        )
        {
            return null;
        }

        return "Le dossier des émulateurs et des jeux est introuvable." + conseil;
    }

    /// <summary>Vérifie un dossier choisi et le renvoie sous sa forme complète.</summary>
    public string Check(string id, string? chemin)
    {
        if (!Emplacements.All.Contains(id))
        {
            throw new RefusException("Emplacement inconnu.", 404);
        }

        chemin = CheminsHote.VersServeur((chemin ?? "").Trim().Trim('"'));

        if (!Path.IsPathFullyQualified(chemin))
        {
            string message;

            if (OperatingSystem.IsWindows())
            {
                message = "Indiquez un chemin complet, par exemple D:\\Jeux.";
            }
            else
            {
                message = "Indiquez un chemin complet, par exemple /srv/Jeux.";
            }

            throw new RefusException(message);
        }

        chemin = Path.TrimEndingDirectorySeparator(Path.GetFullPath(chemin));

        // Dossier parent choisi par habitude : le vrai dossier LaunchBox est dedans.
        if (
            id == Emplacements.LaunchBox
            && !Directory.Exists(Path.Combine(chemin, "Data"))
            && Directory.Exists(Path.Combine(chemin, "Launchbox", "Data"))
        )
        {
            chemin = Path.Combine(chemin, "Launchbox");
        }

        if (Emplacements.Written.Contains(id))
        {
            if (
                Emplacements
                    .Content
                    .Where(valeur => valeur != id)
                    .Select(Place)
                    .Append(id == Emplacements.Backups ? "" : Place(Emplacements.Backups))
                    .Any(probleme => probleme != "" && Under(probleme, chemin) is not null)
            )
            {
                throw new RefusException(
                    "Ce dossier est dans la bibliothèque ou dans les sauvegardes. Choisissez-en un autre."
                );
            }

            try
            {
                Directory.CreateDirectory(chemin);
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
            {
                throw new RefusException("Le serveur ne peut pas créer ce dossier. " + Droits);
            }
        }

        if (Probleme(id, chemin) is { } problemeCourant)
        {
            throw new RefusException(problemeCourant);
        }

        return chemin;
    }

    static string Droits
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                return "Créez-le, puis donnez le droit « Modifier » au compte SERVICE LOCAL (clic droit, Propriétés, Sécurité).";
            }

            return "Vérifiez les volumes du conteneur.";
        }
    }

    static string? Probleme(string id, string chemin)
    {
        if (chemin == "")
        {
            return null;
        }

        if (!Directory.Exists(chemin))
        {
            return "Dossier introuvable, ou illisible par le service. Un dossier utilisateur ou un lecteur réseau connecté ne lui est pas accessible.";
        }

        try
        {
            _ = Directory.EnumerateFileSystemEntries(chemin).FirstOrDefault();
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            return "Le serveur n'a pas le droit de lire ce dossier.";
        }

        if (id == Emplacements.LaunchBox && !Directory.Exists(Path.Combine(chemin, "Data", "Platforms")))
        {
            return "Ce dossier n'est pas une bibliothèque LaunchBox : « Data\\Platforms » est absent.";
        }

        if (!Emplacements.Written.Contains(id))
        {
            return null;
        }

        var sonde = Path.Combine(chemin, $".raxo-{Guid.NewGuid():n}");

        try
        {
            File.WriteAllText(sonde, "");
            File.Delete(sonde);
            return null;
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            return "Le serveur n'a pas le droit d'écrire dans ce dossier. " + Droits;
        }
    }

    // ---------- contenu masqué ----------
    /// <summary>
    /// Dossiers dont le backoffice peut masquer ou supprimer le contenu. Les fiches de LaunchBox n'en font pas partie.
    /// </summary>
    public List<(string Id, string Dir)> ContentRoots()
    {
        var emplacements = new[]
        {
            Emplacements.Emulators,
            Emplacements.Games,
            Emplacements.Images,
            Emplacements.Videos,
            Emplacements.Manuals,
        }.Select(id => (Id: id, Dir: Place(id)));

        var repertoires = Shares.Select(repertoire => (Id: "share:" + repertoire.Id, Dir: repertoire.Path));

        return emplacements
            .Concat(repertoires)
            .Where(racine => racine.Dir != "" && Directory.Exists(racine.Dir))
            .ToList();
    }

    /// <summary>Dossiers qui ne doivent jamais disparaître avec un dossier parent.</summary>
    public List<string> Protected()
    {
        return Emplacements
            .All
            .Select(Place)
            .Where(dossier => dossier != "")
            .Concat(Shares.Select(repertoire => repertoire.Path))
            .Append(_donnees)
            .Append(AppContext.BaseDirectory)
            .ToList();
    }

    static readonly StringComparer ComparateurChemins =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>Chemins masqués, avec les réglages dont ils viennent.</summary>
    sealed record CheminsMasques(DonneesConfiguration Reglages, Dictionary<string, List<string>> Cles);

    CheminsMasques? _cheminsMasques;

    /// <summary>Chemins complets masqués, avec leurs clés. Recalculés quand un réglage change.</summary>
    Dictionary<string, List<string>> LireCheminsMasques()
    {
        var reglages = Current;
        var connus = _cheminsMasques;

        if (connus is not null && ReferenceEquals(connus.Reglages, reglages))
        {
            return connus.Cles;
        }

        var clesParChemin = new Dictionary<string, List<string>>(ComparateurChemins);

        var clesDeFichiers = reglages
            .Hidden.Where(cle => !cle.StartsWith("game:") && !cle.StartsWith("emulator:"))
            .ToList();

        if (clesDeFichiers.Count > 0)
        {
            foreach (var (id, dossier) in ContentRoots())
            {
                AjouterCheminsMasques(id + ":", dossier, clesDeFichiers, clesParChemin);
            }
        }

        _cheminsMasques = new CheminsMasques(reglages, clesParChemin);

        return clesParChemin;
    }

    static void AjouterCheminsMasques(
        string prefixe,
        string dossier,
        List<string> cles,
        Dictionary<string, List<string>> clesParChemin
    )
    {
        foreach (
            var cle in cles.Where(cle =>
                cle.Length > prefixe.Length && cle.StartsWith(prefixe, StringComparison.Ordinal)
            )
        )
        {
            var chemin = Path.Combine(dossier, cle[prefixe.Length..].Replace('/', Path.DirectorySeparatorChar));

            if (!clesParChemin.TryGetValue(chemin, out var clesDuChemin))
            {
                clesDuChemin = [];
                clesParChemin[chemin] = clesDuChemin;
            }

            clesDuChemin.Add(cle);
        }
    }

    /// <summary>Vrai si ce fichier, ou un dossier qui le contient, est masqué.</summary>
    public bool IsHidden(string chemin)
    {
        return HidingKeys(chemin).Count > 0;
    }

    /// <summary>Clés qui masquent ce fichier, directement ou par un de ses dossiers.</summary>
    public List<string> HidingKeys(string chemin)
    {
        var masques = LireCheminsMasques();
        var cles = new List<string>();

        if (masques.Count == 0)
        {
            return cles;
        }

        var courant = chemin;

        while (!string.IsNullOrEmpty(courant))
        {
            if (masques.TryGetValue(courant, out var clesDuChemin))
            {
                cles.AddRange(clesDuChemin);
            }

            courant = Path.GetDirectoryName(courant);
        }

        return cles;
    }

    /// <summary>Raison qui empêche de supprimer dans un dossier de contenu, ou null.</summary>
    public static string? WriteProblem(string dossier)
    {
        var essai = Path.Combine(dossier, $".raxo-{Guid.NewGuid():n}");

        try
        {
            File.WriteAllText(essai, "");
            File.Delete(essai);

            return null;
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            return "Le serveur peut lire ce dossier, mais pas y supprimer de fichiers. " + Droits;
        }
    }

    // ---------- dossiers partagés ----------
    /// <summary>
    /// Dossiers de la bibliothèque : partagés avec tout le monde, tant qu'un fondateur n'en décide pas autrement.
    /// </summary>
    static readonly List<RepertoirePartage> DossiersBibliotheque =
    [
        new(
            Emplacements.Games,
            "Jeux",
            "Des jeux et tous les fichiers rangés avec eux.",
            TypesRepertoire.Games,
            ApparencesRepertoire.Box,
            "",
            true,
            Roles.Guest,
            Roles.Admin
        ),
        new(
            Emplacements.Emulators,
            "Émulateurs et roms",
            "Les émulateurs et les jeux de console.",
            TypesRepertoire.Files,
            ApparencesRepertoire.Binder,
            "",
            true,
            Roles.Guest,
            Roles.Admin
        ),
        new(
            Emplacements.Images,
            "Images des jeux",
            "Jaquettes, fonds, logos et captures d'écran.",
            TypesRepertoire.Images,
            ApparencesRepertoire.Film,
            "",
            true,
            Roles.Guest,
            Roles.Admin
        ),
        new(
            Emplacements.Videos,
            "Vidéos des jeux",
            "Bandes-annonces et extraits.",
            TypesRepertoire.Videos,
            ApparencesRepertoire.Dvd,
            "",
            true,
            Roles.Guest,
            Roles.Admin
        ),
        new(
            Emplacements.Manuals,
            "Notices",
            "Les modes d'emploi des jeux.",
            TypesRepertoire.Files,
            ApparencesRepertoire.Binder,
            "",
            true,
            Roles.Guest,
            Roles.Admin
        ),
    ];

    public static bool EstBibliotheque(string id)
    {
        return DossiersBibliotheque.Any(dossier => dossier.Id == id);
    }

    /// <summary>
    /// Dossiers ajoutés dans le backoffice, avec leur chemin actuel : ceux créés par le serveur suivent l'espace de
    /// stockage s'il a été déplacé.
    /// </summary>
    public List<RepertoirePartage> Shares
    {
        get
        {
            return Current
                .Shares
                .Where(partage => !EstBibliotheque(partage.Id))
                .Select(SuivreStockage)
                .ToList();
        }
    }

    RepertoirePartage SuivreStockage(RepertoirePartage partage)
    {
        if (partage.Linked || Directory.Exists(partage.Path))
        {
            return partage;
        }

        var deplace = Path.Combine(Place(Emplacements.Storage), Path.GetFileName(partage.Path));

        return Directory.Exists(deplace) ? partage with { Path = deplace } : partage;
    }

    /// <summary>Tout ce qui est partagé : la bibliothèque, puis les dossiers ajoutés.</summary>
    public List<RepertoirePartage> DossiersPartages
    {
        get
        {
            var partages = new List<RepertoirePartage>();

            foreach (var origine in DossiersBibliotheque)
            {
                var chemin = Place(origine.Id);

                // Un emplacement trop large contiendrait les comptes et les clés du serveur : il sert au catalogue,
                // sans être parcouru.
                if (chemin == "" || ContientDonneesServeur(chemin))
                {
                    continue;
                }

                var reglage = Current.Shares.FirstOrDefault(partage => partage.Id == origine.Id) ?? origine;
                partages.Add(reglage with { Path = chemin });
            }

            partages.AddRange(Shares);

            return partages;
        }
    }

    /// <summary>
    /// Dossier où chaque sous-dossier peut être un jeu. OuvertATous : ses jeux rejoignent la bibliothèque commune, sauf
    /// ceux des sous-dossiers réservés, listés dans Reserves et séparés par « // ».
    /// </summary>
    public sealed record DossierDeJeux(
        string Prefixe,
        string Nom,
        string Chemin,
        bool OuvertATous,
        string Reserves = ""
    )
    {
        /// <summary>Vrai si ce dossier, ou un de ses parents, est réservé.</summary>
        public bool EstReserveEnEntier(string relatif)
        {
            var reserves = Reserves.Split("//", StringSplitOptions.RemoveEmptyEntries);

            return reserves.Any(reserve => CalculDroits.Contient(reserve, relatif));
        }

        /// <summary>
        /// Faux aussi pour un jeu qui contient un dossier réservé : la bibliothèque le distribuerait en entier.
        /// </summary>
        public bool EstOuvert(string relatif)
        {
            var reserves = Reserves.Split("//", StringSplitOptions.RemoveEmptyEntries);

            return OuvertATous
                && !reserves.Any(reserve =>
                    CalculDroits.Contient(reserve, relatif) || CalculDroits.Contient(relatif, reserve)
                );
        }
    }

    static string SousDossiersReserves(RepertoirePartage partage)
    {
        var reserves = new List<string>();

        foreach (var regles in partage.Rights ?? [])
        {
            if (regles.Path != "" && !CalculDroits.EstOuvertATous(regles.Rules))
            {
                reserves.Add(regles.Path);
            }
        }

        return string.Join("//", reserves);
    }

    public const string NomDossierJeux = "Jeux";

    /// <summary>Dossier des émulateurs et de leurs roms, avec les droits que lui donne le backoffice.</summary>
    public DossierDeJeux DossierDesEmulateurs()
    {
        const string nom = "Emulateurs";

        var partage = Current.Shares.FirstOrDefault(connu => connu.Id == Emplacements.Emulators);
        var chemin = Place(Emplacements.Emulators);

        if (partage is null)
        {
            return new DossierDeJeux("", nom, chemin, true);
        }

        return new DossierDeJeux("", nom, chemin, partage.Read == Roles.Guest, SousDossiersReserves(partage));
    }

    /// <summary>Tous les dossiers de jeux. Nom : premier élément des chemins envoyés aux launchers.</summary>
    public List<DossierDeJeux> DossiersDeJeux()
    {
        var dossiers = new List<DossierDeJeux>();
        var principal = Place(Emplacements.Games);

        if (principal != "")
        {
            var acces = Current.Shares.FirstOrDefault(partage => partage.Id == Emplacements.Games)?.Read ?? Roles.Guest;
            dossiers.Add(new DossierDeJeux("", NomDossierJeux, principal, acces == Roles.Guest));
        }

        // Les répertoires liés à MAME ou à DOSBox ont leur propre lancement.
        var ajoutes = Shares.Where(partage => partage.Kind == TypesRepertoire.Games && partage.Player == "");

        foreach (var partage in ajoutes)
        {
            dossiers.Add(
                new DossierDeJeux(
                    $"share:{partage.Id}/",
                    "Partage-" + partage.Id,
                    partage.Path,
                    partage.Read == Roles.Guest,
                    SousDossiersReserves(partage)
                )
            );
        }

        return dossiers.DistinctBy(dossier => dossier.Chemin, ComparateurChemins).ToList();
    }

    /// <summary>
    /// Vrai si ce sous-dossier est aussi un partage réservé à moins de monde, ou si un autre partage lui donne ses
    /// propres droits : il ne s'ouvre que par cette autre entrée.
    /// </summary>
    public bool EstReserve(RepertoirePartage depuis, string dossier)
    {
        foreach (var autre in Current.Shares)
        {
            var chemin = autre.Path;

            if (autre.Id == depuis.Id)
            {
                continue;
            }

            if (EstBibliotheque(autre.Id))
            {
                chemin = Place(autre.Id);
            }

            if (Roles.Rank(autre.Read) > Roles.Rank(depuis.Read) && ComparateurChemins.Equals(chemin, dossier))
            {
                return true;
            }

            if (ADesReglesPour(autre, chemin, dossier))
            {
                return true;
            }
        }

        return false;
    }

    static bool ADesReglesPour(RepertoirePartage partage, string racine, string dossier)
    {
        if (partage.Rights is null || racine == "")
        {
            return false;
        }

        return partage.Rights.Exists(regles =>
            Path.Combine(racine, regles.Path.Replace('/', Path.DirectorySeparatorChar))
                .TrimEnd(Path.DirectorySeparatorChar)
                .Equals(dossier, StringComparison.OrdinalIgnoreCase)
        );
    }

    bool ContientDonneesServeur(string chemin)
    {
        var donnees = new[]
        {
            _donnees,
            Place(Emplacements.Backups),
            Place(Emplacements.Photos),
            Place(Emplacements.Captures),
            AppContext.BaseDirectory,
        };

        return donnees.Any(dossier => SeChevauchent(dossier, chemin));
    }

    static bool SeChevauchent(string premier, string second) =>
        premier != ""
        && second != ""
        && (Under(premier, second) is not null || Under(second, premier) is not null);

    /// <summary>
    /// Vérifie un dossier existant à partager. Les données du serveur (comptes, clés, sauvegardes) et le système ne se
    /// partagent pas.
    /// </summary>
    public string CheckShared(string? chemin)
    {
        chemin = CheminsHote.VersServeur((chemin ?? "").Trim().Trim('"'));

        if (
            !Path.IsPathFullyQualified(chemin)
            || chemin.StartsWith(@"\\?")
            || chemin.StartsWith(@"\\.")
        )
        {
            throw new RefusException("Choisissez un dossier avec son chemin complet.");
        }

        chemin = Path.TrimEndingDirectorySeparator(Path.GetFullPath(chemin));
        string[] systeme;

        if (OperatingSystem.IsWindows())
        {
            systeme = new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows) };
        }
        else
        {
            systeme = ["/etc", "/proc", "/sys", "/dev", "/run", "/usr", "/var"];
        }

        if (ContientDonneesServeur(chemin) || systeme.Any(dossier => SeChevauchent(dossier, chemin)))
        {
            throw new RefusException(
                "Ce dossier contient des données du serveur ou de Windows, ou en fait partie. Choisissez-en un autre."
            );
        }

        var dossierChoisi = new DirectoryInfo(chemin);

        if (dossierChoisi.Exists && dossierChoisi.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            throw new RefusException("Ce dossier est un lien. Choisissez le dossier d'origine.");
        }

        if (Probleme(Emplacements.Games, chemin) is { } probleme)
        {
            throw new RefusException(probleme);
        }

        return chemin;
    }

    public void CheckWritable(string chemin)
    {
        if (Probleme(Emplacements.Storage, chemin) is { } probleme)
        {
            throw new RefusException(probleme);
        }
    }

    public void SetPlace(string id, string? chemin) =>
        Update(donnees =>
        {
            var places = new Dictionary<string, string>(donnees.Places);

            if (chemin is null || chemin == Default(id))
            {
                places.Remove(id);
            }
            else
            {
                places[id] = chemin;
            }

            return donnees with
            {
                Places = places,
            };
        });

    /// <summary>Chemin relatif de path dans folder, avec des « / », ou null s'il est ailleurs.</summary>
    public static string? Under(string dossier, string chemin)
    {
        var relatif = Path.GetRelativePath(dossier, chemin);

        if (
            relatif == ".."
            || relatif.StartsWith(".." + Path.DirectorySeparatorChar)
            || Path.IsPathRooted(relatif)
        )
        {
            return null;
        }

        return relatif.Replace('\\', '/');
    }

    /// <summary>
    /// Sous-dossiers d'un dossier du PC serveur. Si path est vide : les disques, ou les dossiers donnés à Docker.
    /// </summary>
    public ListeDossiers Browse(string? chemin)
    {
        var racines = CheminsHote.Racines;

        if (string.IsNullOrWhiteSpace(chemin))
        {
            if (racines.Count > 0)
            {
                return ListerRacines(racines);
            }

            if (!OperatingSystem.IsWindows())
            {
                return Browse("/");
            }

            return new(
                "",
                null,
                [
                    .. DriveInfo
                        .GetDrives()
                        .Where(disque => disque.IsReady)
                        .Select(disque => new InfosDossier(disque.Name, disque.Name)),
                ]
            );
        }

        chemin = CheminsHote.VersServeur(chemin.Trim());

        if (!Path.IsPathFullyQualified(chemin))
        {
            throw new RefusException("Chemin incomplet.");
        }

        var dossier = new DirectoryInfo(chemin);
        var parent = dossier.Parent?.FullName;

        if (parent is null)
        {
            if (OperatingSystem.IsWindows())
            {
                parent = "";
            }
        }
        else if (racines.Count > 0 && (parent == "/" || racines.Contains(dossier.FullName)))
        {
            // Au-dessus, il n'y a que le système du conteneur : retour à la liste des dossiers donnés à Docker.
            parent = "";
        }
        else
        {
            parent = CheminsHote.VersHote(parent);
        }

        try
        {
            return new(
                CheminsHote.VersHote(dossier.FullName),
                parent,
                [
                    .. dossier
                        .EnumerateDirectories(
                            "*",
                            new EnumerationOptions
                            {
                                IgnoreInaccessible = true,
                                AttributesToSkip = FileAttributes.System | FileAttributes.Hidden,
                            }
                        )
                        .OrderBy(dossierCourant => dossierCourant.Name, StringComparer.CurrentCultureIgnoreCase)
                        .Take(2000)
                        .Select(dossierCourant => new InfosDossier(
                            dossierCourant.Name,
                            CheminsHote.VersHote(dossierCourant.FullName)
                        )),
                ]
            );
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            throw new RefusException("Le serveur ne peut pas lire ce dossier.");
        }
    }

    ListeDossiers ListerRacines(List<string> racines)
    {
        var dossiers = new List<InfosDossier>();

        foreach (var racine in racines)
        {
            var cheminReel = CheminsHote.VersHote(racine);
            dossiers.Add(new InfosDossier(cheminReel, cheminReel));
        }

        return new ListeDossiers("", null, dossiers);
    }
}
