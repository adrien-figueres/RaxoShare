using System.Diagnostics.CodeAnalysis;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Masque ou supprime tout ce que le serveur partage : jeux, roms, émulateurs, images, vidéos, notices et fichiers des répertoires.
/// Masquer ne touche à aucun fichier. Supprimer efface du disque, sans corbeille : un inventaire est toujours montré avant.</summary>
public sealed class GestionnaireContenu(
    ConfigurationServeur config,
    Bibliotheque bibliotheque,
    DossierJeuxPc dossierJeux,
    GestionnaireRepertoires repertoires,
    MagasinVisuels visuels,
    ILogger<GestionnaireContenu> journal
)
{
    public const string MotDeConfirmation = "SUPPRIMER";

    const string PrefixeJeu = "game:";
    const string PrefixeEmulateur = "emulator:";
    const string PrefixeRepertoire = "share:";
    const int MaxElementsAffiches = 3000;
    const int MaxElementsChoisis = 5000;
    const int MaxFichiers = 500_000;
    const int MaxFichiersMontres = 200;
    const int MaxEchecsRetenus = 100;

    static readonly TimeSpan DureeInventaire = TimeSpan.FromMinutes(10);

    static readonly StringComparer ComparateurChemins =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    static readonly EnumerationOptions ToutLeDossier = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    static readonly EnumerationOptions DossierAffiche = new()
    {
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
        IgnoreInaccessible = true,
    };

    /// <summary>Ce qui sera effacé, retenu par le serveur : la confirmation ne transporte aucun chemin.</summary>
    sealed record Inventaire(
        List<string> Cles,
        List<string> Fichiers,
        List<string> Dossiers,
        long Taille,
        DateTime Date,
        string? Probleme
    );

    /// <summary>Fichiers, dossiers et avertissements réunis pendant un inventaire.</summary>
    sealed class Recolte
    {
        public readonly HashSet<string> Fichiers = new(ComparateurChemins);
        public readonly List<string> Dossiers = [];
        public readonly List<string> Avertissements = [];
        public int FichiersPartagesGardes;
    }

    readonly Lock _verrou = new();
    readonly Dictionary<string, Inventaire> _inventaires = [];
    EtatSuppression _etat = new(false, 0, 0, 0, []);

    static RefusException ElementInconnu()
    {
        return new RefusException("Élément inconnu. Il a peut-être déjà été supprimé.", 404);
    }

    // ---------- parcours ----------
    RacineContenu DecrireRacine(string id, string dossier, RepertoirePartage? partage, DroitsDossier? droits = null)
    {
        return new RacineContenu(
            id,
            partage?.Name ?? id,
            dossier,
            ConfigurationServeur.WriteProblem(dossier),
            partage?.Id ?? "",
            partage?.Kind ?? TypesRepertoire.Files,
            partage?.Look ?? ApparencesRepertoire.Binder,
            partage?.Player ?? "",
            partage?.Write ?? "",
            droits
        );
    }

    /// <summary>
    /// Partage d'une racine, ou null pour un emplacement trop large pour être parcouru par les membres.
    /// </summary>
    RepertoirePartage? PartageDe(string racine)
    {
        var id = racine.StartsWith(PrefixeRepertoire) ? racine[PrefixeRepertoire.Length..] : racine;

        return config.DossiersPartages.FirstOrDefault(partage => partage.Id == id);
    }

    /// <summary>
    /// Racine et chemin complet d'une clé « racine:chemin ». Aucune partie ne peut remonter ni traverser un lien.
    /// </summary>
    (string Id, string Dossier, string Chemin) Localiser(string cle)
    {
        foreach (var (id, dossier) in config.ContentRoots())
        {
            if (!cle.StartsWith(id + ":", StringComparison.Ordinal))
            {
                continue;
            }

            var relatif = cle[(id.Length + 1)..];

            return (id, dossier, SuivreChemin(dossier, relatif));
        }

        throw ElementInconnu();
    }

    static string SuivreChemin(string dossier, string relatif)
    {
        if (relatif == "")
        {
            return dossier;
        }

        var chemin = dossier;

        foreach (var partie in relatif.Split('/'))
        {
            if (!EstNomSur(partie))
            {
                throw ElementInconnu();
            }

            chemin = Path.Combine(chemin, partie);

            if (!Path.Exists(chemin) || File.GetAttributes(chemin).HasFlag(FileAttributes.ReparsePoint))
            {
                throw ElementInconnu();
            }
        }

        return chemin;
    }

    static bool EstNomSur(string partie)
    {
        if (partie is "" or "." or ".." || partie.AsSpan().ContainsAny('\\', '\0'))
        {
            return false;
        }

        if (!OperatingSystem.IsWindows())
        {
            return true;
        }

        // Windows ignore les points et espaces finaux, et « : » ouvre un flux caché.
        return !partie.Contains(':')
            && !partie.EndsWith(' ')
            && !partie.EndsWith('.');
    }

    public BibliothequeContenu List()
    {
        var catalogue = bibliotheque.Get();
        var tousLesJeux = catalogue.Games.Values.Concat(catalogue.HiddenGames.Values);

        var jeuxParEmulateur = tousLesJeux
            .Where(jeu => jeu.Launch is not null)
            .GroupBy(jeu => jeu.Launch!.EmulatorId)
            .ToDictionary(groupe => groupe.Key, groupe => groupe.Count());

        JeuContenu DecrireJeu(ManifesteJeu jeu, bool masque)
        {
            var infos = jeu.Game;

            return new JeuContenu(
                PrefixeJeu + infos.Id,
                infos.Id,
                infos.Title,
                infos.Platform,
                infos.Size,
                infos.HasCover,
                masque
            );
        }

        EmulateurContenu DecrireEmulateur(ManifesteEmulateur emulateur, bool masque)
        {
            var infos = emulateur.Emulator;
            var nombreJeux = jeuxParEmulateur.GetValueOrDefault(infos.Id);

            return new EmulateurContenu(PrefixeEmulateur + infos.Id, infos.Title, infos.Size, nombreJeux, masque);
        }

        var jeux = catalogue
            .Games.Values
            .Select(jeu => DecrireJeu(jeu, false))
            .Concat(catalogue.HiddenGames.Values.Select(jeu => DecrireJeu(jeu, true)))
            .OrderBy(jeu => jeu.Platform)
            .ThenBy(jeu => jeu.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var emulateurs = catalogue
            .Emulators.Values
            .Select(emulateur => DecrireEmulateur(emulateur, false))
            .Concat(catalogue.HiddenEmulators.Values.Select(emulateur => DecrireEmulateur(emulateur, true)))
            .OrderBy(emulateur => emulateur.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var racines = config
            .ContentRoots()
            .Select(racine => DecrireRacine(racine.Id, racine.Dir, PartageDe(racine.Id)))
            .ToList();

        return new BibliothequeContenu(jeux, emulateurs, racines);
    }

    /// <summary>Refuse un élément que les droits détaillés de son partage ferment à cette personne.</summary>
    public void VerifierAcces(string cle, IdentiteDossiers identite)
    {
        if (cle.StartsWith(PrefixeJeu) || cle.StartsWith(PrefixeEmulateur))
        {
            return;
        }

        var (racine, dossier, chemin) = Localiser(cle);

        if (!EstVisible(PartageDe(racine), dossier, chemin, identite))
        {
            throw ElementInconnu();
        }
    }

    static bool EstVisible(RepertoirePartage? partage, string dossier, string chemin, IdentiteDossiers? identite)
    {
        var relatif = "";

        if (partage?.Rights is null || identite is null)
        {
            return true;
        }

        if (!ComparateurChemins.Equals(dossier, chemin))
        {
            relatif = CheminRelatif(dossier, chemin);
        }

        return GestionnaireRepertoires.EstVisibleAuBackoffice(partage, identite, relatif, Directory.Exists(chemin));
    }

    /// <summary>Contenu d'un dossier. identite : personne connectée, ou null pour tout montrer.</summary>
    public DossierContenu Open(string racine, string? relatif, IdentiteDossiers? identite = null)
    {
        var (id, dossier, chemin) = Localiser(racine + ":" + relatif);

        if (!Directory.Exists(chemin))
        {
            throw ElementInconnu();
        }

        var partage = PartageDe(id);
        DroitsDossier? droits = null;

        if (!EstVisible(partage, dossier, chemin, identite))
        {
            throw ElementInconnu();
        }

        if (partage is not null && identite is not null)
        {
            droits = repertoires.DroitsReels(partage, identite, relatif ?? "");
        }

        var dossierMasque = EstMasque(chemin);
        var jeuxDuCatalogue = LireJeuxDuCatalogue();

        ElementContenu Decrire(FileSystemInfo element)
        {
            var relatifElement = CheminRelatif(dossier, element.FullName);
            var jeu = element is DirectoryInfo ? TrouverJeu(element.FullName, jeuxDuCatalogue) : null;
            var description = partage is null ? null : repertoires.Decrire(partage, element);
            var type = element is DirectoryInfo ? TypesElement.Folder : TypesElement.Of(element.Name);

            return new ElementContenu(
                jeu is null ? $"{id}:{relatifElement}" : PrefixeJeu + jeu.Id,
                element.Name,
                relatifElement,
                type,
                element is FileInfo fichier ? fichier.Length : jeu?.Size ?? 0,
                dossierMasque || EstMasque(element.FullName),
                dossierMasque,
                description?.HasThumb ?? type == TypesElement.Image,
                description?.Stamp ?? "",
                jeu?.Title ?? description?.Title,
                jeu?.Year ?? description?.Year,
                jeu?.Id
            );
        }

        var trouves = new DirectoryInfo(chemin)
            .EnumerateFileSystemInfos("*", DossierAffiche)
            .Where(element => EstVisible(partage, dossier, element.FullName, identite))
            .Take(MaxElementsAffiches + 1)
            .ToList();

        var elements = trouves
            .Take(MaxElementsAffiches)
            .OrderBy(element => element is not DirectoryInfo)
            .ThenBy(element => element.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(Decrire)
            .ToList();

        return new DossierContenu(
            DecrireRacine(id, dossier, partage, droits),
            relatif ?? "",
            elements,
            trouves.Count > MaxElementsAffiches
        );
    }

    bool EstMasque(string chemin)
    {
        return config.IsHidden(chemin) || bibliotheque.EstMasque(chemin);
    }

    /// <summary>
    /// Numéros des jeux connus du catalogue, masqués ou non. Vide si la bibliothèque est illisible.
    /// </summary>
    HashSet<string> LireJeuxDuCatalogue()
    {
        try
        {
            var catalogue = bibliotheque.Get();

            return catalogue.Games.Keys.Concat(catalogue.HiddenGames.Keys).ToHashSet();
        }
        catch (Exception erreur)
            when (erreur is RefusException or IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return [];
        }
    }

    /// <summary>Jeu PC reconnu dans ce dossier, s'il a sa propre fiche dans la bibliothèque.</summary>
    JeuDossier? TrouverJeu(string dossier, HashSet<string> jeuxDuCatalogue)
    {
        return dossierJeux
            .Get()
            .FirstOrDefault(jeu => ComparateurChemins.Equals(jeu.Dir, dossier) && jeuxDuCatalogue.Contains(jeu.Id));
    }

    static string CheminRelatif(string dossier, string chemin)
    {
        return Path.GetRelativePath(dossier, chemin).Replace('\\', '/');
    }

    /// <summary>Image à réduire pour l'aperçu, ou null.</summary>
    public string? Picture(string cle)
    {
        var (racine, _, chemin) = Localiser(cle);

        if (PartageDe(racine) is { } partage)
        {
            return repertoires.ImageDe(partage, chemin);
        }

        var estImage = File.Exists(chemin) && TypesElement.Of(chemin) == TypesElement.Image;

        return estImage ? chemin : null;
    }

    // ---------- masquer ----------
    public async Task HideAsync(DemandeMasquage demande)
    {
        VerifierNombre(demande.Keys);

        var catalogue = bibliotheque.Get();

        foreach (var cle in demande.Keys)
        {
            VerifierMasquable(cle, catalogue);
        }

        if (demande.Hidden)
        {
            config.Update(reglages => reglages with { Hidden = [.. reglages.Hidden.Union(demande.Keys)] });
        }
        else
        {
            var clesALever = demande.Keys.Concat(MasquesDesFichiers(demande.Keys, catalogue)).ToHashSet();

            config.Update(reglages => reglages with { Hidden = [.. reglages.Hidden.Except(clesALever)] });
            await ReafficherJeuxPcAsync([.. clesALever]);
        }

        bibliotheque.Get(); // les fichiers masqués avec un jeu disparaissent tout de suite des dossiers
        repertoires.Forget();
    }

    static void VerifierNombre([NotNull] List<string>? cles)
    {
        if (cles is not { Count: > 0 and <= MaxElementsChoisis })
        {
            throw new RefusException("Choisissez au moins un élément.");
        }
    }

    void VerifierMasquable(string cle, Bibliotheque.Snapshot catalogue)
    {
        if (cle.StartsWith(PrefixeJeu))
        {
            var id = cle[PrefixeJeu.Length..];

            if (!catalogue.Games.ContainsKey(id) && !catalogue.HiddenGames.ContainsKey(id))
            {
                throw ElementInconnu();
            }

            return;
        }

        if (cle.StartsWith(PrefixeEmulateur))
        {
            var id = cle[PrefixeEmulateur.Length..];

            if (!catalogue.Emulators.ContainsKey(id) && !catalogue.HiddenEmulators.ContainsKey(id))
            {
                throw ElementInconnu();
            }

            return;
        }

        var (_, dossier, chemin) = Localiser(cle);

        if (ComparateurChemins.Equals(dossier, chemin))
        {
            throw new RefusException(
                "Un dossier partagé entier ne se masque pas : choisissez plutôt qui peut l'ouvrir, ou ne le partagez plus."
            );
        }
    }

    /// <summary>
    /// Réafficher un jeu ou un émulateur doit aussi lever le masque posé sur son fichier ou son dossier, et
    /// inversement.
    /// </summary>
    List<string> MasquesDesFichiers(List<string> cles, Bibliotheque.Snapshot catalogue)
    {
        var masques = new List<string>();

        foreach (var cle in cles)
        {
            string? fichierPrincipal = null;

            if (cle.StartsWith(PrefixeJeu))
            {
                fichierPrincipal = catalogue.HiddenGames.GetValueOrDefault(cle[PrefixeJeu.Length..])?.MainFile;
            }
            else if (cle.StartsWith(PrefixeEmulateur))
            {
                fichierPrincipal = catalogue.HiddenEmulators.GetValueOrDefault(cle[PrefixeEmulateur.Length..])?.Exe;
            }
            else
            {
                masques.AddRange(MasquesDesJeuxDans(Localiser(cle).Chemin, catalogue));
            }

            if (fichierPrincipal is not null && bibliotheque.FullOf(fichierPrincipal) is { } chemin)
            {
                masques.AddRange(config.HidingKeys(chemin));
            }
        }

        return masques;
    }

    /// <summary>Jeux et émulateurs masqués dont les fichiers sont ici.</summary>
    IEnumerable<string> MasquesDesJeuxDans(string chemin, Bibliotheque.Snapshot catalogue)
    {
        bool EstIci(List<FichierJeu> fichiers)
        {
            return fichiers.Any(fichier =>
                bibliotheque.FullOf(fichier.Path) is { } complet
                && ConfigurationServeur.Under(chemin, complet) is not null
            );
        }

        var jeux = catalogue
            .HiddenGames.Where(paire => EstIci(paire.Value.Files))
            .Select(paire => PrefixeJeu + paire.Key);

        var emulateurs = catalogue
            .HiddenEmulators.Where(paire => EstIci(paire.Value.Files))
            .Select(paire => PrefixeEmulateur + paire.Key);

        return jeux.Concat(emulateurs);
    }

    /// <summary>Un jeu PC a aussi pu être masqué en corrigeant sa fiche.</summary>
    async Task ReafficherJeuxPcAsync(List<string> cles)
    {
        var jeuxMasques = cles
            .Where(cle => cle.StartsWith(PrefixeJeu))
            .Select(cle => dossierJeux.Find(cle[PrefixeJeu.Length..]))
            .OfType<JeuDossier>()
            .Where(jeu => jeu.Hidden)
            .ToList();

        foreach (var jeu in jeuxMasques)
        {
            var correction = config.Current.GameEdits.GetValueOrDefault(jeu.Id);
            await dossierJeux.EditAsync(jeu.Id, new ModificationJeuPc(correction?.Title, correction?.Exe, false));
        }
    }

    // ---------- inventaire ----------
    public PlanSuppression Plan(DemandeSuppression demande)
    {
        VerifierNombre(demande.Keys);

        var catalogue = bibliotheque.Get();
        var jeux = catalogue.Games.Concat(catalogue.HiddenGames).ToDictionary();
        var emulateurs = catalogue.Emulators.Concat(catalogue.HiddenEmulators).ToDictionary();
        var recolte = new Recolte();

        RecolterJeux(demande, jeux, emulateurs, recolte);
        RecolterEmulateurs(demande, jeux, emulateurs, recolte);
        RecolterChemins(demande, jeux, emulateurs, recolte);

        if (recolte.FichiersPartagesGardes > 0)
        {
            recolte.Avertissements.Add(
                $"Fichiers partagés avec un autre jeu ou un émulateur, laissés en place : {recolte.FichiersPartagesGardes}."
            );
        }

        if (recolte.Fichiers.Count > MaxFichiers)
        {
            throw new RefusException("Trop de fichiers à la fois. Supprimez en plusieurs fois.");
        }

        return Retenir(demande.Keys, recolte);
    }

    PlanSuppression Retenir(List<string> cles, Recolte recolte)
    {
        var taille = recolte.Fichiers.Sum(TailleDe);
        var jeton = Guid.NewGuid().ToString("n");

        var inventaire = new Inventaire(
            [.. cles],
            [.. recolte.Fichiers],
            recolte.Dossiers,
            taille,
            DateTime.UtcNow,
            ChercherProbleme(recolte)
        );

        lock (_verrou)
        {
            var perimes = _inventaires
                .Where(paire => EstPerime(paire.Value))
                .Select(paire => paire.Key)
                .ToList();

            foreach (var perime in perimes)
            {
                _inventaires.Remove(perime);
            }

            _inventaires[jeton] = inventaire;
        }

        var exemples = recolte
            .Fichiers
            .Order(StringComparer.Ordinal)
            .Take(MaxFichiersMontres)
            .ToList();

        return new PlanSuppression(
            jeton,
            recolte.Fichiers.Count,
            taille,
            exemples,
            [.. recolte.Avertissements.Distinct()],
            inventaire.Probleme
        );
    }

    static long TailleDe(string chemin)
    {
        var fichier = new FileInfo(chemin);

        return fichier.Exists ? fichier.Length : 0;
    }

    static bool EstPerime(Inventaire inventaire)
    {
        return inventaire.Date < DateTime.UtcNow - DureeInventaire;
    }

    string? ChercherProbleme(Recolte recolte)
    {
        if (recolte.Fichiers.Count == 0 && recolte.Dossiers.Count == 0)
        {
            return "Aucun fichier à supprimer.";
        }

        return recolte
            .Fichiers
            .Concat(recolte.Dossiers)
            .Select(RacineDe)
            .Distinct()
            .Select(ConfigurationServeur.WriteProblem)
            .FirstOrDefault(probleme => probleme is not null);
    }

    void RecolterJeux(
        DemandeSuppression demande,
        Dictionary<string, ManifesteJeu> jeux,
        Dictionary<string, ManifesteEmulateur> emulateurs,
        Recolte recolte
    )
    {
        var choisis = IdsChoisis(demande.Keys, PrefixeJeu);

        if (choisis.Count == 0)
        {
            return;
        }

        // Un fichier utile à un jeu qui reste, ou à un émulateur, n'est jamais effacé avec un autre jeu.
        var fichiersUtiles = jeux
            .Where(paire => !choisis.Contains(paire.Key))
            .SelectMany(paire => paire.Value.Files)
            .Concat(emulateurs.Values.SelectMany(emulateur => emulateur.Files))
            .Select(fichier => fichier.Path)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var id in choisis)
        {
            if (!jeux.TryGetValue(id, out var jeu))
            {
                throw ElementInconnu();
            }

            if (dossierJeux.Find(id) is { } jeuPc)
            {
                RecolterDossier(VerifierDossierSupprimable(jeuPc.Dir), recolte);
            }
            else
            {
                RecolterFichiersDuJeu(jeu, fichiersUtiles, recolte);
            }

            if (demande.Media)
            {
                RecolterVisuels(jeu.Game, jeux, choisis, recolte);
            }
        }
    }

    static HashSet<string> IdsChoisis(List<string> cles, string prefixe)
    {
        return cles
            .Where(cle => cle.StartsWith(prefixe))
            .Select(cle => cle[prefixe.Length..])
            .ToHashSet();
    }

    void RecolterFichiersDuJeu(ManifesteJeu jeu, HashSet<string> fichiersUtiles, Recolte recolte)
    {
        foreach (var fichier in jeu.Files)
        {
            if (fichiersUtiles.Contains(fichier.Path))
            {
                recolte.FichiersPartagesGardes++;
                continue;
            }

            if (bibliotheque.FullOf(fichier.Path) is { } chemin)
            {
                recolte.Fichiers.Add(chemin);
            }
        }
    }

    void RecolterVisuels(InfosJeu jeu, Dictionary<string, ManifesteJeu> jeux, HashSet<string> choisis, Recolte recolte)
    {
        var cleTitre = Bibliotheque.MediaKey(jeu.Title);

        var memeTitreConserve = jeux.Values.Any(autre =>
            !choisis.Contains(autre.Game.Id)
            && autre.Game.Platform == jeu.Platform
            && Bibliotheque.MediaKey(autre.Game.Title) == cleTitre
        );

        if (memeTitreConserve)
        {
            recolte.Avertissements.Add(
                $"Les images de « {jeu.Title} » servent aussi à un autre jeu du même nom : elles restent."
            );

            return;
        }

        recolte.Fichiers.UnionWith(bibliotheque.MediaOf(jeu.Platform, jeu.Title));
    }

    void RecolterEmulateurs(
        DemandeSuppression demande,
        Dictionary<string, ManifesteJeu> jeux,
        Dictionary<string, ManifesteEmulateur> emulateurs,
        Recolte recolte
    )
    {
        var jeuxChoisis = IdsChoisis(demande.Keys, PrefixeJeu);

        foreach (var id in IdsChoisis(demande.Keys, PrefixeEmulateur))
        {
            if (!emulateurs.TryGetValue(id, out var emulateur))
            {
                throw ElementInconnu();
            }

            var chemins = emulateur.Files.Select(fichier => bibliotheque.FullOf(fichier.Path)).OfType<string>();

            recolte.Fichiers.UnionWith(chemins);

            var nombreJeux = jeux.Values.Count(jeu =>
                jeu.Launch?.EmulatorId == id && !jeuxChoisis.Contains(jeu.Game.Id)
            );

            if (nombreJeux > 0)
            {
                recolte.Avertissements.Add(
                    $"Jeux qui utilisent {emulateur.Emulator.Title} : {nombreJeux}. Ils ne pourront plus se lancer sur un nouveau PC ; leurs roms restent en place."
                );
            }
        }
    }

    void RecolterChemins(
        DemandeSuppression demande,
        Dictionary<string, ManifesteJeu> jeux,
        Dictionary<string, ManifesteEmulateur> emulateurs,
        Recolte recolte
    )
    {
        var clesChemins = demande
            .Keys
            .Where(cle => !cle.StartsWith(PrefixeJeu) && !cle.StartsWith(PrefixeEmulateur))
            .Distinct()
            .ToList();

        if (clesChemins.Count == 0)
        {
            return;
        }

        foreach (var cle in clesChemins)
        {
            var (_, dossier, chemin) = Localiser(cle);

            if (ComparateurChemins.Equals(dossier, chemin))
            {
                throw new RefusException(
                    "Un dossier partagé entier ne se supprime pas : supprimez ce qu'il contient, ou ne le partagez plus."
                );
            }

            if (Directory.Exists(chemin))
            {
                RecolterDossier(VerifierDossierSupprimable(chemin), recolte);
            }
            else
            {
                recolte.Fichiers.Add(chemin);
            }
        }

        AvertirDesDependances(demande.Keys, jeux, emulateurs, recolte);
    }

    /// <summary>Fichiers choisis un par un : dit quels jeux ou émulateurs en dépendent.</summary>
    void AvertirDesDependances(
        List<string> cles,
        Dictionary<string, ManifesteJeu> jeux,
        Dictionary<string, ManifesteEmulateur> emulateurs,
        Recolte recolte
    )
    {
        const int maxTitres = 8;

        bool Depend(List<FichierJeu> fichiers)
        {
            return fichiers.Any(fichier =>
                bibliotheque.FullOf(fichier.Path) is { } chemin && recolte.Fichiers.Contains(chemin)
            );
        }

        var titresJeux = jeux
            .Values.Where(jeu => !cles.Contains(PrefixeJeu + jeu.Game.Id) && Depend(jeu.Files))
            .Select(jeu => jeu.Game.Title);

        var titresEmulateurs = emulateurs
            .Values.Where(emulateur =>
                !cles.Contains(PrefixeEmulateur + emulateur.Emulator.Id) && Depend(emulateur.Files)
            )
            .Select(emulateur => emulateur.Emulator.Title);

        var titres = titresJeux.Concat(titresEmulateurs).ToList();

        if (titres.Count == 0)
        {
            return;
        }

        var suite = titres.Count > maxTitres ? $" et {titres.Count - maxTitres} autres" : "";
        recolte.Avertissements.Add($"Ces fichiers servent à : {string.Join(", ", titres.Take(maxTitres))}{suite}.");
    }

    string RacineDe(string chemin)
    {
        var racine = config
            .ContentRoots()
            .Select(contenu => contenu.Dir)
            .Where(dossier => ConfigurationServeur.Under(dossier, chemin) is { } relatif && relatif != ".")
            .MaxBy(dossier => dossier.Length);

        return racine ?? throw ElementInconnu();
    }

    /// <summary>Refuse un dossier qui contient un emplacement du serveur, ses données ou ses sauvegardes.</summary>
    string VerifierDossierSupprimable(string dossier)
    {
        RacineDe(dossier);

        if (config.Protected().Any(protege => ConfigurationServeur.Under(dossier, protege) is not null))
        {
            throw new RefusException(
                "Ce dossier contient un emplacement utilisé par le serveur. Supprimez plutôt ce qu'il y a dedans."
            );
        }

        return dossier;
    }

    /// <summary>Tout le contenu d'un dossier. Un lien n'est ni suivi, ni effacé.</summary>
    static void RecolterDossier(string dossier, Recolte recolte)
    {
        recolte.Dossiers.Add(dossier);

        try
        {
            foreach (var element in new DirectoryInfo(dossier).EnumerateFileSystemInfos("*", ToutLeDossier))
            {
                if (element.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    recolte.Avertissements.Add(
                        $"« {element.Name} » est un lien vers un autre endroit : il reste, et sa cible aussi."
                    );
                }
                else if (element is DirectoryInfo)
                {
                    RecolterDossier(element.FullName, recolte);
                }
                else if (recolte.Fichiers.Count <= MaxFichiers)
                {
                    recolte.Fichiers.Add(element.FullName);
                }
            }
        }
        catch (UnauthorizedAccessException)
        {
            recolte.Avertissements.Add($"« {Path.GetFileName(dossier)} » n'est pas lisible par le serveur.");
        }
    }

    // ---------- suppression ----------
    public EtatSuppression Status
    {
        get
        {
            lock (_verrou)
            {
                return _etat;
            }
        }
    }

    /// <summary>Lance la suppression d'un inventaire confirmé. Renvoie le nombre de fichiers et leur taille.</summary>
    public (int Fichiers, long Taille, Task Fin) Delete(ConfirmationSuppression confirmation)
    {
        if (confirmation.Confirm?.Trim() != MotDeConfirmation)
        {
            throw new RefusException($"Écrivez {MotDeConfirmation} pour confirmer.");
        }

        Inventaire? inventaire;

        lock (_verrou)
        {
            if (_etat.Running)
            {
                throw new RefusException("Une suppression est déjà en cours.", 409);
            }

            if (!_inventaires.Remove(confirmation.Token ?? "", out inventaire) || EstPerime(inventaire))
            {
                throw new RefusException("Cet inventaire a expiré. Recommencez.", 409);
            }

            if (inventaire.Probleme is not null)
            {
                throw new RefusException(inventaire.Probleme, 409);
            }

            _etat = new EtatSuppression(true, 0, inventaire.Fichiers.Count, 0, []);
        }

        return (inventaire.Fichiers.Count, inventaire.Taille, Task.Run(() => EffacerAsync(inventaire)));
    }

    async Task EffacerAsync(Inventaire inventaire)
    {
        var echecs = new List<string>();

        try
        {
            EffacerFichiers(inventaire, echecs);
            EffacerDossiersVides(inventaire);

            if (echecs.Count == 0)
            {
                OublierReglages(inventaire.Cles);
            }

            journal.LogInformation(
                "Suppression : {Total} fichiers, {Echecs} échecs",
                inventaire.Fichiers.Count,
                echecs.Count
            );
        }
        catch (Exception erreur)
        {
            journal.LogError(erreur, "Suppression interrompue");
            echecs.Add("Suppression interrompue par une erreur.");
        }

        bibliotheque.Forget();
        repertoires.Forget();

        try
        {
            await dossierJeux.Rescan();
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            journal.LogWarning("Dossiers de jeux non relus : {Message}", erreur.Message);
        }

        lock (_verrou)
        {
            _etat = _etat with { Running = false, Failed = echecs };
        }
    }

    void EffacerFichiers(Inventaire inventaire, List<string> echecs)
    {
        const int pasDeProgression = 50;

        var dossiersVerifies = new Dictionary<string, bool>(ComparateurChemins);
        var traites = 0;
        var octetsLiberes = 0L;

        foreach (var chemin in inventaire.Fichiers)
        {
            try
            {
                octetsLiberes += EffacerFichier(chemin, dossiersVerifies);
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException or RefusException)
            {
                if (echecs.Count < MaxEchecsRetenus)
                {
                    echecs.Add(chemin);
                }
            }

            traites++;

            if (traites % pasDeProgression == 0 || traites == inventaire.Fichiers.Count)
            {
                lock (_verrou)
                {
                    _etat = new EtatSuppression(true, traites, inventaire.Fichiers.Count, octetsLiberes, [.. echecs]);
                }
            }
        }
    }

    /// <summary>Efface un fichier et renvoie sa taille.</summary>
    long EffacerFichier(string chemin, Dictionary<string, bool> dossiersVerifies)
    {
        var fichier = new FileInfo(chemin);

        if (!fichier.Exists)
        {
            return 0;
        }

        // Un dossier remplacé par un lien depuis l'inventaire mènerait ailleurs : chaque dossier est recontrôlé.
        var emplacementSur =
            !fichier.Attributes.HasFlag(FileAttributes.ReparsePoint)
            && EstSansLien(fichier.DirectoryName!, RacineDe(chemin), dossiersVerifies);

        if (!emplacementSur)
        {
            throw new IOException("L'emplacement du fichier a changé depuis l'inventaire.");
        }

        var taille = fichier.Length;

        if (fichier.IsReadOnly)
        {
            fichier.IsReadOnly = false;
        }

        fichier.Delete();

        return taille;
    }

    static bool EstSansLien(string dossier, string racine, Dictionary<string, bool> dossiersVerifies)
    {
        if (ComparateurChemins.Equals(dossier, racine))
        {
            return true;
        }

        if (dossiersVerifies.TryGetValue(dossier, out var dejaVerifie))
        {
            return dejaVerifie;
        }

        var parent = Path.GetDirectoryName(dossier);

        var sansLien =
            parent is not null
            && ConfigurationServeur.Under(racine, dossier) is not null
            && Directory.Exists(dossier)
            && !File.GetAttributes(dossier).HasFlag(FileAttributes.ReparsePoint)
            && EstSansLien(parent, racine, dossiersVerifies);

        dossiersVerifies[dossier] = sansLien;

        return sansLien;
    }

    /// <summary>
    /// Retire les dossiers choisis, du plus profond au moins profond, puis les dossiers de roms devenus vides.
    /// </summary>
    static void EffacerDossiersVides(Inventaire inventaire)
    {
        foreach (var dossier in inventaire.Dossiers.OrderByDescending(dossier => dossier.Length))
        {
            EffacerSiVide(dossier);
        }

        var parents = inventaire
            .Fichiers
            .Select(fichier => Path.GetDirectoryName(fichier)!)
            .Distinct(ComparateurChemins)
            .OrderByDescending(dossier => dossier.Length);

        foreach (var parent in parents)
        {
            var dossier = parent;

            while (
                dossier is not null
                && EstDansRoms(dossier)
                && EffacerSiVide(dossier)
            )
            {
                dossier = Path.GetDirectoryName(dossier);
            }
        }
    }

    /// <summary>Vrai pour un sous-dossier d'un dossier « Roms », jamais pour « Roms » lui-même.</summary>
    static bool EstDansRoms(string dossier)
    {
        var parent = Path.GetDirectoryName(dossier);

        while (parent is not null)
        {
            if (Path.GetFileName(parent).Equals("Roms", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            parent = Path.GetDirectoryName(parent);
        }

        return false;
    }

    static bool EffacerSiVide(string dossier)
    {
        try
        {
            if (!Directory.Exists(dossier) || Directory.EnumerateFileSystemEntries(dossier).Any())
            {
                return false;
            }

            Directory.Delete(dossier);

            return true;
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Oublie les visuels, masques et corrections de ce qui vient d'être supprimé.</summary>
    void OublierReglages(List<string> cles)
    {
        foreach (var cle in cles)
        {
            visuels.Remove(CleDuVisuel(cle));
        }

        var corrections = config
            .Current.GameEdits.Where(correction => !cles.Contains(PrefixeJeu + correction.Key))
            .ToDictionary();

        config.Update(reglages =>
            reglages with
            {
                Hidden = [.. reglages.Hidden.Except(cles)],
                GameEdits = corrections,
            }
        );
    }

    /// <summary>
    /// Les visuels d'un dossier partagé sont rangés sous « share:id/chemin », quelle que soit la clé du contenu.
    /// </summary>
    static string CleDuVisuel(string cle)
    {
        if (cle.StartsWith(PrefixeJeu) || cle.StartsWith(PrefixeEmulateur))
        {
            return cle;
        }

        var sansPrefixe = cle.StartsWith(PrefixeRepertoire) ? cle[PrefixeRepertoire.Length..] : cle;
        var separateur = sansPrefixe.IndexOf(':');

        if (separateur < 0)
        {
            return cle;
        }

        return GestionnaireRepertoires.Key(sansPrefixe[..separateur], sansPrefixe[(separateur + 1)..]);
    }
}
