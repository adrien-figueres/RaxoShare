using System.Collections.Concurrent;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Dossiers partagés façon NAS : droits, parcours et fichiers. Aucun chemin reçu ne peut sortir du répertoire, ni par «
/// .. », ni par un lien.
/// </summary>
public sealed class GestionnaireRepertoires
{
    const int MaxElements = 5000;
    const int MaxComptes = 200_000;

    const long Marge = 1L << 30;

    static readonly string[] ExtensionsVoisines = [".jpg", ".jpeg", ".png", ".webp"];
    static readonly string[] VisuelsDossier = ["cover", "folder", "poster", "jaquette", "affiche"];

    static readonly TimeSpan Recent = TimeSpan.FromMinutes(2);

    static readonly EnumerationOptions Tous = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
    };

    readonly ConfigurationServeur _config;
    readonly MagasinVisuels _media;
    readonly GestionnaireEmulateurs? _outils;
    readonly Bibliotheque? _bibliotheque;
    readonly DossierJeuxPc? _jeux;

    readonly ConcurrentDictionary<
        string,
        (DateTime At, Task<(int Files, long Size, List<string> Preview)> Work)
    > _comptages = [];

    public GestionnaireRepertoires(
        ConfigurationServeur config,
        MagasinVisuels media,
        GestionnaireEmulateurs? outils = null,
        Bibliotheque? bibliotheque = null,
        DossierJeuxPc? jeux = null
    )
    {
        _config = config;
        _media = media;
        _outils = outils;
        _bibliotheque = bibliotheque;
        _jeux = jeux;

        try
        {
            Directory.CreateDirectory(config.Place(Emplacements.Storage));
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            // Le backoffice signale un espace de stockage inaccessible.
        }
    }

    // ---------- droits ----------
    public RepertoirePartage Find(string id, string role)
    {
        // Un dossier interdit répond comme s'il n'existait pas.
        var partage = _config.DossiersPartages.FirstOrDefault(partage => partage.Id == id);

        if (partage is null || !Roles.AtLeast(role, partage.Read))
        {
            throw new RefusException("Dossier inconnu.", 404);
        }

        return partage;
    }

    static bool PeutEcrire(RepertoirePartage repertoire, string role) =>
        repertoire.Write != "" && Roles.AtLeast(role, repertoire.Write);

    RepertoirePartage ExigerEcriture(string id, string role)
    {
        var repertoire = Find(id, role);

        if (PeutEcrire(repertoire, role))
        {
            return repertoire;
        }

        throw new RefusException("Vous ne pouvez pas modifier ce dossier.", 403);
    }

    public List<InfosRepertoire> List(string role)
    {
        // Un emplacement de la bibliothèque qui n'existe pas n'est pas une panne : il ne sert simplement pas.
        var partages = _config
            .DossiersPartages
            .Where(partage => Roles.AtLeast(role, partage.Read))
            .Where(partage => !ConfigurationServeur.EstBibliotheque(partage.Id) || Directory.Exists(partage.Path))
            .ToList();

        ToutCompter(partages);

        return partages.Select(partage => Informations(partage, role)).ToList();
    }

    /// <summary>Lance tous les comptages ensemble, sans attendre plus d'une demi-seconde en tout.</summary>
    void ToutCompter(List<RepertoirePartage> liste)
    {
        foreach (var repertoire in liste)
        {
            CompterFichiers(repertoire, 0);
        }

        Task.WaitAll(
            [
                .. liste.Select(repertoireCourant =>
                {
                    Task travail;

                    if (_comptages.TryGetValue(repertoireCourant.Id, out var comptage))
                    {
                        travail = (Task)comptage.Work;
                    }
                    else
                    {
                        travail = Task.CompletedTask;
                    }

                    return travail;
                }),
            ],
            500
        );
    }

    InfosRepertoire Informations(RepertoirePartage repertoire, string role)
    {
        var (fichiers, taille, apercu) = CompterFichiers(repertoire);

        return new(
            repertoire.Id,
            repertoire.Name,
            repertoire.Description,
            repertoire.Kind,
            repertoire.Look,
            PeutEcrire(repertoire, role),
            fichiers,
            taille,
            apercu,
            repertoire.Player
        );
    }

    /// <summary>Compte les fichiers en arrière-plan ; -1 tant que le premier calcul n'est pas fini.</summary>
    (int Files, long Size, List<string> Preview) CompterFichiers(RepertoirePartage partage, int patience = 400)
    {
        var connu = _comptages.TryGetValue(partage.Id, out var comptage);

        var aRefaire =
            !connu
            || comptage.Work.IsCompleted && DateTime.UtcNow - comptage.At > Recent;

        if (!aRefaire)
        {
            return comptage.Work.IsCompletedSuccessfully ? comptage.Work.Result : (-1, -1, []);
        }

        var travail = Task.Run(() => Compter(partage));
        _comptages[partage.Id] = (DateTime.UtcNow, travail);

        if (travail.Wait(patience))
        {
            return travail.Result;
        }

        return connu && comptage.Work.IsCompletedSuccessfully ? comptage.Work.Result : (-1, -1, []);
    }

    (int Files, long Size, List<string> Preview) Compter(RepertoirePartage partage)
    {
        const int maxApercus = 5;

        var nombre = 0;
        var taille = 0L;
        var apercus = new List<string>();

        try
        {
            foreach (var fichier in ParcourirDossier(partage, new DirectoryInfo(partage.Path)).Take(MaxComptes))
            {
                nombre++;
                taille += fichier.Length;

                if (apercus.Count < maxApercus && TypesElement.Of(fichier.Name) == TypesElement.Image)
                {
                    apercus.Add(CheminRelatif(partage, fichier.FullName));
                }
            }
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            // Disque débranché : le compte s'arrête là.
        }

        return (nombre, taille, apercus);
    }

    // ---------- chemins ----------
    static bool EstCache(string nom) =>
        nom.StartsWith('.')
        || nom.Equals("thumbs.db", StringComparison.OrdinalIgnoreCase)
        || nom.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Vrai pour un fichier système, un contenu masqué dans le backoffice, ou un dossier partagé à part avec moins de
    /// monde.
    /// </summary>
    bool EstInvisible(RepertoirePartage partage, FileSystemInfo element)
    {
        return EstCache(element.Name)
            || EstMasque(element.FullName)
            || element is DirectoryInfo && _config.EstReserve(partage, element.FullName);
    }

    bool EstMasque(string chemin)
    {
        return _config.IsHidden(chemin) || _bibliotheque?.EstMasque(chemin) == true;
    }

    IEnumerable<FileInfo> ParcourirDossier(RepertoirePartage partage, DirectoryInfo dossier)
    {
        foreach (var fichier in dossier.EnumerateFiles("*", Tous))
        {
            if (!EstInvisible(partage, fichier))
            {
                yield return fichier;
            }
        }

        foreach (var sousDossier in dossier.EnumerateDirectories("*", Tous))
        {
            if (EstInvisible(partage, sousDossier))
            {
                continue;
            }

            foreach (var fichier in ParcourirDossier(partage, sousDossier))
            {
                yield return fichier;
            }
        }
    }

    static string CheminRelatif(RepertoirePartage repertoire, string entier) =>
        Path.GetRelativePath(repertoire.Path, entier).Replace('\\', '/');

    /// <summary>
    /// Chemin complet d'un élément. Chaque partie est contrôlée : ni remontée, ni nom caché, ni lien vers l'extérieur.
    /// </summary>
    string Resoudre(RepertoirePartage repertoire, string? relatif)
    {
        var chemin = repertoire.Path;

        if (string.IsNullOrEmpty(relatif))
        {
            return chemin;
        }

        foreach (var partie in relatif.Split('/'))
        {
            var nomRefuse =
                partie == ""
                || EstCache(partie)
                || partie.AsSpan().ContainsAny('\\', ':', '\0')
                || partie.EndsWith(' ')
                || partie.EndsWith('.');

            if (nomRefuse)
            {
                throw Inconnu();
            }

            chemin = Path.Combine(chemin, partie);
            FileSystemInfo element = Directory.Exists(chemin) ? new DirectoryInfo(chemin) : new FileInfo(chemin);

            var refuse =
                !element.Exists
                || (element.Attributes & Tous.AttributesToSkip) != 0
                || _config.EstReserve(repertoire, chemin);

            if (refuse)
            {
                throw Inconnu();
            }
        }

        // Masqué dans le backoffice : introuvable pour tout le monde, même avec son adresse exacte.
        if (EstMasque(chemin))
        {
            throw Inconnu();
        }

        return chemin;
    }

    static RefusException Inconnu() => new("Fichier inconnu.", 404);

    /// <summary>Nom acceptable sous Windows comme sous Linux, sans caractère qui changerait de dossier.</summary>
    public static string CleanName(string? nom)
    {
        nom = string
            .Concat(
                    (nom ?? "")
                        .Where(caractere => !char.IsControl(caractere))
                        .Select(caractere => "\\/:*?\"<>|".Contains(caractere) ? '_' : caractere)
                )
            .Trim()
            .TrimEnd('.', ' ')
            .TrimStart('.');

        if (nom.Length > 150)
        {
            var extension = Path.GetExtension(nom);
            nom = extension.Length is > 0 and < 12 ? nom[..(150 - extension.Length)] + extension : nom[..150];
        }

        var racineNom = nom.Split('.')[0].ToUpperInvariant();

        if (
            racineNom is "CON" or "PRN" or "AUX" or "NUL"
            || racineNom.Length == 4
                && (racineNom.StartsWith("COM") || racineNom.StartsWith("LPT"))
                && char.IsDigit(racineNom[3])
        )
        {
            nom = "_" + nom;
        }

        return EstCache(nom) || nom == "" ? throw new RefusException("Ce nom n'est pas utilisable.") : nom;
    }

    /// <summary>Un fichier existant n'est jamais remplacé : le nouveau reçoit un numéro.</summary>
    static string Libre(string dossier, string nom)
    {
        string racineNom = Path.GetFileNameWithoutExtension(nom);
        string extension = Path.GetExtension(nom);
        string chemin = Path.Combine(dossier, nom);

        for (var i = 2; Path.Exists(chemin); i++)
        {
            chemin = Path.Combine(dossier, $"{racineNom} ({i}){extension}");
        }

        return chemin;
    }

    // ---------- lecture ----------
    public ContenuRepertoire Open(string id, string role, string? relatif)
    {
        var repertoire = Find(id, role);
        var dossier = new DirectoryInfo(Resoudre(repertoire, relatif));

        if (!dossier.Exists)
        {
            if (string.IsNullOrEmpty(relatif))
            {
                throw new RefusException(
                    "Ce dossier est introuvable sur le serveur. Un administrateur peut le vérifier dans le backoffice.",
                    503
                );
            }

            throw Inconnu();
        }

        try
        {
            var fichiers = dossier
                .EnumerateFiles("*", Tous)
                .Where(fichier => !EstInvisible(repertoire, fichier))
                .Take(MaxElements + 1)
                .ToList();

            var sousDossiers = dossier
                .EnumerateDirectories("*", Tous)
                .Where(sousDossier => !EstInvisible(repertoire, sousDossier))
                .Take(MaxElements)
                .ToList();

            var dossiersMontres = sousDossiers
                .OrderBy(sousDossier => sousDossier.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(sousDossier => DecrireElement(repertoire, sousDossier, 0));

            var fichiersMontres = SansLesAffiches(repertoire, fichiers)
                .OrderBy(fichier => fichier.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(fichier => DecrireElement(repertoire, fichier, fichier.Length));

            var elements = dossiersMontres
                .Concat(fichiersMontres)
                .Take(MaxElements)
                .ToList();

            var tronque = fichiers.Count + sousDossiers.Count > MaxElements;

            return new ContenuRepertoire(Informations(repertoire, role), relatif ?? "", elements, tronque);
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            throw new RefusException("Le serveur ne peut pas lire ce dossier.", 503);
        }
    }

    /// <summary>
    /// L'affiche « film.jpg » rangée à côté de « film.mkv » habille la vidéo au lieu d'apparaître seule.
    /// </summary>
    static IEnumerable<FileInfo> SansLesAffiches(RepertoirePartage repertoire, List<FileInfo> fichiers)
    {
        if (repertoire.Kind == TypesRepertoire.Images)
        {
            return fichiers;
        }

        var nomsHabilles = fichiers
            .Where(fichier => TypesElement.Of(fichier.Name) != TypesElement.Image)
            .Select(fichier => Path.GetFileNameWithoutExtension(fichier.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        bool EstAffiche(FileInfo fichier)
        {
            if (TypesElement.Of(fichier.Name) != TypesElement.Image)
            {
                return false;
            }

            var nom = Path.GetFileNameWithoutExtension(fichier.Name);
            var estJaquetteDuDossier =
                repertoire.Kind != TypesRepertoire.Files && VisuelsDossier.Contains(nom.ToLowerInvariant());

            return nomsHabilles.Contains(nom) || estJaquetteDuDossier;
        }

        return fichiers.Where(fichier => !EstAffiche(fichier));
    }

    ElementRepertoire DecrireElement(RepertoirePartage repertoire, FileSystemInfo element, long taille)
    {
        var relatif = CheminRelatif(repertoire, element.FullName);
        var visuel = Image(repertoire, element.FullName, relatif);
        var connus = _media.Get(Key(repertoire.Id, relatif));

        JeuArcade? arcade;

        if (repertoire.Player == IdentifiantsEmulateurs.Mame && !relatif.Contains('/'))
        {
            arcade = _outils?.Arcade(element.Name);
        }
        else
        {
            arcade = null;
        }

        return new(
            element.Name,
            relatif,
            element is DirectoryInfo ? TypesElement.Folder : TypesElement.Of(element.Name),
            taille,
            element.LastWriteTimeUtc,
            visuel is not null,
            visuel is null ? "" : File.GetLastWriteTimeUtc(visuel).Ticks.ToString("x"),
            arcade is { Playable: false } ? arcade.Title + " (fichier système)" : arcade?.Title ?? connus?.Title,
            connus?.Year ?? arcade?.Year,
            connus?.Notes
        );
    }

    public static string Key(string partage, string relatif) => $"share:{partage}/{relatif}";

    /// <summary>Image d'un élément : lui-même, l'affiche rangée à côté, puis le visuel téléchargé.</summary>
    string? Image(RepertoirePartage repertoire, string entier, string relatif)
    {
        if (Directory.Exists(entier))
        {
            foreach (var nom in VisuelsDossier)
            {
                foreach (var extension in ExtensionsVoisines)
                {
                    if (
                        Path.Combine(entier, nom + extension) is var chemin
                        && File.Exists(chemin)
                        && (File.GetAttributes(chemin) & FileAttributes.ReparsePoint) == 0
                    )
                    {
                        return chemin;
                    }
                }
            }
        }
        else
        {
            if (TypesElement.Of(entier) == TypesElement.Image)
            {
                return entier;
            }

            foreach (var extension in ExtensionsVoisines)
            {
                if (
                    Path.ChangeExtension(entier, extension) is var chemin
                    && File.Exists(chemin)
                    && (File.GetAttributes(chemin) & FileAttributes.ReparsePoint) == 0
                )
                {
                    return chemin;
                }
            }
        }

        return _media.Cover(Key(repertoire.Id, relatif));
    }

    /// <summary>Description d'un seul élément.</summary>
    public ElementRepertoire One(string id, string role, string chemin)
    {
        var repertoire = Find(id, role);
        var entier = Resoudre(repertoire, chemin);

        if (chemin == "")
        {
            throw Inconnu();
        }

        if (Directory.Exists(entier))
        {
            return DecrireElement(repertoire, new DirectoryInfo(entier), 0);
        }

        if (new FileInfo(entier) is { Exists: true } fichier)
        {
            return DecrireElement(repertoire, fichier, fichier.Length);
        }

        throw Inconnu();
    }

    public string? PictureOf(string id, string role, string chemin)
    {
        var repertoire = Find(id, role);
        return Image(repertoire, Resoudre(repertoire, chemin), chemin);
    }

    public FileInfo File_(string id, string role, string chemin)
    {
        var fichier = new FileInfo(Resoudre(Find(id, role), chemin));

        if (!fichier.Exists)
        {
            throw Inconnu();
        }

        return fichier;
    }

    /// <summary>Fichiers d'un sous-dossier, avec leur chemin dans l'archive.</summary>
    public (string Name, List<(string Entry, string File)> Files) Folder(string id, string role, string chemin)
    {
        var partage = Find(id, role);
        var dossier = new DirectoryInfo(Resoudre(partage, chemin));

        if (!dossier.Exists || string.IsNullOrEmpty(chemin))
        {
            throw Inconnu();
        }

        var fichiers = ParcourirDossier(partage, dossier)
            .Select(fichier =>
                (
                    Entry: dossier.Name
                        + "/"
                        + Path.GetRelativePath(dossier.FullName, fichier.FullName).Replace('\\', '/'),
                    File: fichier.FullName
                )
            )
            .ToList();

        return (dossier.Name, fichiers);
    }

    /// <summary>
    /// Fichiers à copier pour jouer. Pour l'arcade, le parent et les BIOS présents dans le même dossier sont ajoutés.
    /// </summary>
    public PlanPartie Plan(string id, string role, string relatif)
    {
        var repertoire = Find(id, role);

        if (repertoire.Player == "" || _outils is null)
        {
            throw new RefusException("Aucun émulateur n'est associé à ce dossier.");
        }

        var emulateur = _outils.Installed(repertoire.Player);

        if (emulateur is null)
        {
            throw new RefusException(
                "L'émulateur de ce dossier n'est pas installé sur le serveur. Un fondateur peut l'installer dans le backoffice, page API Externe.",
                409
            );
        }

        if (string.IsNullOrEmpty(relatif))
        {
            throw Inconnu();
        }

        var chemin = Resoudre(repertoire, relatif);

        if (repertoire.Player == IdentifiantsEmulateurs.DosBox)
        {
            return PlanDos(repertoire, emulateur, relatif, chemin);
        }

        return PlanArcade(repertoire, _outils, emulateur, chemin);
    }

    static FichierPartie FichierAJouer(RepertoirePartage repertoire, FileInfo fichier)
    {
        var date = new DateTimeOffset(fichier.LastWriteTimeUtc).ToUnixTimeMilliseconds();

        return new FichierPartie(CheminRelatif(repertoire, fichier.FullName), fichier.Length, date);
    }

    static string NomSansExtension(FileSystemInfo element)
    {
        return element is DirectoryInfo ? element.Name : Path.GetFileNameWithoutExtension(element.Name);
    }

    PlanPartie PlanDos(RepertoirePartage repertoire, EmulateurInstalle emulateur, string relatif, string chemin)
    {
        FileSystemInfo jeu = Directory.Exists(chemin) ? new DirectoryInfo(chemin) : new FileInfo(chemin);
        IEnumerable<FileInfo> fichiers = [];

        if (jeu is DirectoryInfo dossier)
        {
            fichiers = ParcourirDossier(repertoire, dossier).Take(MaxElements);
        }
        else if (jeu.Extension.ToLowerInvariant() is ".zip" or ".exe" or ".com" or ".bat")
        {
            fichiers = [(FileInfo)jeu];
        }

        var aCopier = fichiers.Select(fichier => FichierAJouer(repertoire, fichier)).ToList();

        if (aCopier.Count == 0)
        {
            throw new RefusException("Un jeu DOS est un dossier, un .zip ou un programme .exe, .com ou .bat.");
        }

        var titre = _media.Get(Key(repertoire.Id, relatif))?.Title ?? NomSansExtension(jeu);

        return new PlanPartie(emulateur, titre, relatif, aCopier, []);
    }

    PlanPartie PlanArcade(
        RepertoirePartage repertoire,
        GestionnaireEmulateurs outils,
        EmulateurInstalle emulateur,
        string chemin
    )
    {
        FileSystemInfo element = Directory.Exists(chemin) ? new DirectoryInfo(chemin) : new FileInfo(chemin);
        var ensemble = NomSansExtension(element).ToLowerInvariant();
        var jeu = outils.Arcade(ensemble);

        if (jeu is null)
        {
            throw new RefusException(
                "MAME ne connaît pas ce fichier. Son nom doit rester celui de l'ensemble MAME, par exemple « pacman.zip »."
            );
        }

        if (!jeu.Playable)
        {
            throw new RefusException("Ce fichier sert à d'autres jeux : il ne se lance pas seul.");
        }

        var voisins = new DirectoryInfo(Path.GetDirectoryName(chemin)!)
            .EnumerateFileSystemInfos("*", Tous)
            .Where(voisin => !EstInvisible(repertoire, voisin))
            .ToLookup(voisin => NomSansExtension(voisin).ToLowerInvariant());

        var aCopier = new List<FichierPartie>();
        var absents = new List<string>();

        foreach (var nom in jeu.Needs.Prepend(ensemble))
        {
            var trouves = voisins[nom]
                .SelectMany(trouve => FichiersDeRom(repertoire, trouve))
                .Select(fichier => FichierAJouer(repertoire, fichier))
                .ToList();

            if (trouves.Count == 0)
            {
                absents.Add(nom);
            }

            aCopier.AddRange(trouves);
        }

        return new PlanPartie(emulateur, jeu.Title, ensemble, aCopier, absents);
    }

    /// <summary>Archive d'un ensemble MAME, ou contenu de son dossier de disques.</summary>
    IEnumerable<FileInfo> FichiersDeRom(RepertoirePartage repertoire, FileSystemInfo element)
    {
        if (element is DirectoryInfo dossier)
        {
            return ParcourirDossier(repertoire, dossier);
        }

        var estArchive = element.Extension.ToLowerInvariant() is ".zip" or ".7z";

        return estArchive ? [(FileInfo)element] : [];
    }

    // ---------- écriture ----------
    public async Task<string> UploadAsync(
        string id,
        string role,
        string? dossier,
        string nom,
        Stream corps,
        long? longueur,
        CancellationToken annulation
    )
    {
        var repertoire = ExigerEcriture(id, role);
        nom = CleanName(nom);
        var dossierCourant = Resoudre(repertoire, dossier);

        if (!Directory.Exists(dossierCourant))
        {
            throw Inconnu();
        }

        void VerifierPlace(long besoin)
        {
            if (ServiceSauvegardes.Free(dossierCourant) < besoin + Marge)
            {
                throw new RefusException("Le disque du serveur est presque plein.", 507);
            }
        }

        VerifierPlace(longueur ?? 0);
        var partie = Path.Combine(dossierCourant, $".raxo-{Guid.NewGuid():n}.part");

        try
        {
            await using (
                var sortie = new FileStream(partie, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, true)
            )
            {
                var tampon = new byte[1 << 17];
                long termine = 0;
                long controle = 0;

                for (int lus; (lus = await corps.ReadAsync(tampon, annulation)) > 0; )
                {
                    await sortie.WriteAsync(tampon.AsMemory(0, lus), annulation);

                    if ((termine += lus) - controle < 256L << 20)
                    {
                        continue;
                    }

                    VerifierPlace(0);
                    controle = termine;
                }

                // Une connexion coupée ne doit pas laisser un fichier tronqué.
                if (longueur is { } attendu && attendu != termine)
                {
                    throw new RefusException("Envoi interrompu.");
                }
            }

            var destination = Libre(dossierCourant, nom);
            File.Move(partie, destination);
            _comptages.TryRemove(repertoire.Id, out _);
            return CheminRelatif(repertoire, destination);
        }
        catch (UnauthorizedAccessException)
        {
            throw new RefusException("Le serveur n'a pas le droit d'écrire dans ce dossier.");
        }
        finally
        {
            try
            {
                File.Delete(partie);
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException) { }
        }
    }

    static T SurDisque<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            throw new RefusException(
                "Le serveur n'a pas pu modifier ce fichier. Il est peut-être ouvert, ou protégé en écriture.",
                409
            );
        }
    }

    public string NewFolder(string id, string role, string? dossier, string nom)
    {
        var repertoire = ExigerEcriture(id, role);
        var dossierCourant = Resoudre(repertoire, dossier);

        if (!Directory.Exists(dossierCourant))
        {
            throw Inconnu();
        }

        var destination = Path.Combine(dossierCourant, CleanName(nom));

        if (Path.Exists(destination))
        {
            throw new RefusException("Ce nom est déjà pris.", 409);
        }

        return SurDisque(() =>
        {
            Directory.CreateDirectory(destination);
            return CheminRelatif(repertoire, destination);
        });
    }

    public string Rename(string id, string role, string chemin, string nom)
    {
        var repertoire = ExigerEcriture(id, role);

        if (string.IsNullOrEmpty(chemin))
        {
            throw Inconnu();
        }

        var depart = Resoudre(repertoire, chemin);
        var destination = Path.Combine(Path.GetDirectoryName(depart)!, CleanName(nom));

        if (Path.Exists(destination))
        {
            throw new RefusException("Ce nom est déjà pris.", 409);
        }

        SurDisque(() =>
        {
            if (Directory.Exists(depart))
            {
                Directory.Move(depart, destination);
            }
            else
            {
                File.Move(depart, destination);
            }

            return true;
        });

        _media.Move(Key(repertoire.Id, chemin), Key(repertoire.Id, CheminRelatif(repertoire, destination)));
        return CheminRelatif(repertoire, destination);
    }

    /// <summary>Suppression définitive, réservée aux administrateurs. Un dossier doit être vide.</summary>
    public void Delete(string id, string role, string chemin)
    {
        var repertoire = ExigerEcriture(id, role);

        if (!Roles.AtLeast(role, Roles.Admin))
        {
            throw new RefusException("Seul un administrateur peut supprimer un fichier.", 403);
        }

        if (string.IsNullOrEmpty(chemin))
        {
            throw Inconnu();
        }

        var entier = Resoudre(repertoire, chemin);

        if (Directory.Exists(entier) && Directory.EnumerateFileSystemEntries(entier).Any())
        {
            throw new RefusException("Ce dossier n'est pas vide.", 409);
        }

        SurDisque(() =>
        {
            if (Directory.Exists(entier))
            {
                Directory.Delete(entier);
            }
            else
            {
                File.Delete(entier);
            }

            return true;
        });

        _media.Remove(Key(repertoire.Id, chemin));
        _comptages.TryRemove(repertoire.Id, out _);
    }

    /// <summary>Oublie les comptages, après un masquage ou une suppression.</summary>
    public void Forget()
    {
        _comptages.Clear();
    }

    // ---------- administration ----------
    public List<AdministrationRepertoire> Admin()
    {
        var partages = _config.DossiersPartages;
        ToutCompter(partages);

        return partages.Select(DecrirePartage).ToList();
    }

    /// <summary>Présentation d'un élément pour le backoffice, masqué ou non.</summary>
    public ElementRepertoire Decrire(RepertoirePartage partage, FileSystemInfo element)
    {
        return DecrireElement(partage, element, element is FileInfo fichier ? fichier.Length : 0);
    }

    /// <summary>Image d'un élément pour le backoffice, masqué ou non.</summary>
    public string? ImageDe(RepertoirePartage partage, string chemin)
    {
        return Image(partage, chemin, CheminRelatif(partage, chemin));
    }

    AdministrationRepertoire DecrirePartage(RepertoirePartage repertoire)
    {
        var (fichiers, taille, _) = CompterFichiers(repertoire);

        return new AdministrationRepertoire(
            repertoire.Id,
            repertoire.Name,
            repertoire.Description,
            repertoire.Kind,
            repertoire.Look,
            repertoire.Read,
            repertoire.Write,
            _config.CheminsHote.VersHote(repertoire.Path),
            repertoire.Linked,
            Directory.Exists(repertoire.Path) ? null : "Dossier introuvable, ou illisible par le serveur.",
            fichiers,
            taille,
            repertoire.Player
        );
    }

    public RepertoirePartage Save(string? id, ModificationRepertoire demande)
    {
        var nom = (demande.Name ?? "").Trim();
        var description = (demande.Description ?? "").Trim();
        VerifierDemande(demande, nom, description);

        var ancien = id is null ? null : _config.DossiersPartages.FirstOrDefault(partage => partage.Id == id);

        if (id is not null && ancien is null)
        {
            throw new RefusException("Dossier inconnu.", 404);
        }

        // Le chemin d'un dossier ajouté ne change pas : pour un autre dossier, on crée un autre partage.
        var (chemin, lie) = ancien is null ? ChoisirDossier(demande.Path, nom) : (ancien.Path, ancien.Linked);
        var nouvelId = ancien?.Id ?? Guid.NewGuid().ToString("n")[..12];

        var nouveau = new RepertoirePartage(
            nouvelId,
            nom,
            description,
            demande.Kind,
            demande.Look,
            chemin,
            lie,
            demande.Read,
            demande.Write,
            demande.Player ?? ""
        );

        // Des droits inchangés s'enregistrent même si le disque est momentanément en lecture seule.
        if (
            lie
            && demande.Write != ""
            && demande.Write != ancien?.Write
        )
        {
            _config.CheckWritable(chemin);
        }

        // Le chemin d'un dossier de la bibliothèque reste réglé par son emplacement.
        Enregistrer(ConfigurationServeur.EstBibliotheque(nouveau.Id) ? nouveau with { Path = "" } : nouveau);

        return nouveau;
    }

    static void VerifierDemande(ModificationRepertoire demande, string nom, string description)
    {
        if (nom.Length is 0 or > 50 || description.Length > 200)
        {
            throw new RefusException("Nom (50 caractères) ou description (200 caractères) incorrect.");
        }

        if (
            !TypesRepertoire.All.Contains(demande.Kind)
            || !ApparencesRepertoire.For(demande.Kind).Contains(demande.Look)
        )
        {
            throw new RefusException("Type ou apparence inconnu.");
        }

        var emulateur = demande.Player ?? "";

        if (
            emulateur != ""
            && (demande.Kind != TypesRepertoire.Games || !IdentifiantsEmulateurs.All.Contains(emulateur))
        )
        {
            throw new RefusException("Seul un dossier de jeux peut avoir un émulateur.");
        }

        var lectureConnue = demande.Read == Roles.Guest || Roles.All.Contains(demande.Read);
        var ecritureConnue = demande.Write == "" || Roles.All.Contains(demande.Write);

        if (!lectureConnue || !ecritureConnue)
        {
            throw new RefusException("Droits incorrects.");
        }

        if (demande.Write != "" && Roles.Rank(demande.Write) < Roles.Rank(demande.Read))
        {
            throw new RefusException(
                "Les personnes qui ajoutent des fichiers doivent aussi pouvoir ouvrir le dossier."
            );
        }
    }

    (string Chemin, bool Lie) ChoisirDossier(string? existant, string nom)
    {
        if (string.IsNullOrWhiteSpace(existant))
        {
            return (NouveauStockage(nom), false);
        }

        return (_config.CheckShared(existant), true);
    }

    void Enregistrer(RepertoirePartage nouveau)
    {
        _config.Update(reglages =>
        {
            var partages = reglages.Shares.ToList();
            var rang = partages.FindIndex(partage => partage.Id == nouveau.Id);

            if (rang < 0)
            {
                partages.Add(nouveau);
            }
            else
            {
                partages[rang] = nouveau;
            }

            return reglages with
            {
                Shares = partages,
            };
        });
    }

    string NouveauStockage(string nom)
    {
        var racine = _config.Place(Emplacements.Storage);

        try
        {
            Directory.CreateDirectory(racine);
            var dossier = Libre(racine, CleanName(nom));
            Directory.CreateDirectory(dossier);
            return dossier;
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            throw new RefusException(
                "Le serveur ne peut pas créer de dossier dans l'espace de stockage. Vérifiez son emplacement."
            );
        }
    }

    /// <summary>Ne partage plus le répertoire. Ses fichiers restent sur le disque.</summary>
    public RepertoirePartage Remove(string id)
    {
        var repertoire = _config.Shares.FirstOrDefault(repertoireCourant => repertoireCourant.Id == id)
            ?? throw new RefusException("Dossier inconnu.", 404);

        _config.Update(donnees =>
            donnees with
            {
                Shares = [.. donnees.Shares.Where(repertoireCourant => repertoireCourant.Id != id)],
            }
        );

        _comptages.TryRemove(id, out _);
        return repertoire;
    }

    /// <summary>Films et jeux des répertoires qui n'ont pas encore de visuel.</summary>
    public IEnumerable<CibleVisuel> Missing()
    {
        var repertoires = _config
            .Shares.Where(repertoire => repertoire.Kind is TypesRepertoire.Videos or TypesRepertoire.Games)
            .Where(repertoire => Directory.Exists(repertoire.Path));

        foreach (var repertoire in repertoires)
        {
            foreach (var element in ElementsAIllustrer(repertoire).Take(MaxElements))
            {
                if (VisuelManquant(repertoire, element) is { } cible)
                {
                    yield return cible;
                }
            }
        }
    }

    IEnumerable<FileSystemInfo> ElementsAIllustrer(RepertoirePartage repertoire)
    {
        var dossier = new DirectoryInfo(repertoire.Path);

        if (repertoire.Kind == TypesRepertoire.Videos)
        {
            return ParcourirDossier(repertoire, dossier)
                .Where(fichier => TypesElement.Of(fichier.Name) == TypesElement.Video);
        }

        return dossier
            .EnumerateFileSystemInfos("*", Tous)
            .Where(element => !EstInvisible(repertoire, element) && TypesElement.Of(element.Name) != TypesElement.Image)
            .Where(element => _jeux?.Contenant(element.FullName) is null); // déjà cherché avec les jeux de la bibliothèque
    }

    /// <summary>Ce qu'il faut chercher pour cet élément, ou null s'il a déjà une image ou n'en a pas besoin.</summary>
    CibleVisuel? VisuelManquant(RepertoirePartage repertoire, FileSystemInfo element)
    {
        var relatif = CheminRelatif(repertoire, element.FullName);

        if (Image(repertoire, element.FullName, relatif) is not null)
        {
            return null;
        }

        var nom = NomSansExtension(element);
        var arcade = repertoire.Player == IdentifiantsEmulateurs.Mame ? _outils?.Arcade(element.Name) : null;

        // BIOS : aucune jaquette à chercher.
        if (arcade is { Playable: false })
        {
            return null;
        }

        var plateforme = repertoire.Player switch
        {
            IdentifiantsEmulateurs.Mame => "Arcade",
            IdentifiantsEmulateurs.DosBox => "MS-DOS",
            _ => repertoire.Name,
        };

        var rom = arcade is null ? null : nom;

        return new CibleVisuel(Key(repertoire.Id, relatif), arcade?.Title ?? nom, plateforme, repertoire.Kind, rom);
    }
}
