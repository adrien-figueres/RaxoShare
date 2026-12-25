using System.Globalization;
using System.Xml.Linq;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Construction du catalogue : émulateurs, jeux des fiches LaunchBox s'il y en a, jeux de console trouvés dans les
/// dossiers, puis jeux PC des dossiers partagés.
/// </summary>
public sealed partial class Bibliotheque
{
    const string PlateformeWindows = "Windows";

    /// <summary>Début du numéro d'un émulateur téléchargé depuis le backoffice.</summary>
    const string PrefixeTelecharge = "raxo-";

    /// <summary>Tout ce qui est réuni pendant la construction.</summary>
    sealed class Construction
    {
        public required HashSet<string> ClesMasquees { get; init; }
        public Dictionary<string, string> Fichiers { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, ManifesteEmulateur> Emulateurs { get; } = [];
        public Dictionary<string, ManifesteEmulateur> EmulateursMasques { get; } = [];
        public Dictionary<string, string> ArgumentsEmulateurs { get; } = [];
        public List<LienEmulateur> Liens { get; } = [];
        public Dictionary<string, ManifesteJeu> Jeux { get; } = [];
        public Dictionary<string, string> Jaquettes { get; } = [];
        public Dictionary<(string Game, string Name), string> Visuels { get; } = [];
        public List<(string Dossier, string Programme)> DossiersEmulateurs { get; } = [];
        public HashSet<string> IdsMasques { get; } = [];
        public HashSet<string> JaquettesDessinees { get; } = [];
        public HashSet<string> DejaDansLaunchBox { get; } = [];
    }

    /// <summary>Émulateur associé à une console.</summary>
    sealed record LienEmulateur(
        string Emulateur,
        string Plateforme,
        string? Arguments,
        bool ParDefaut,
        bool ExtraireArchive
    );

    /// <summary>Images, vidéos et notices d'une console, par clé de titre.</summary>
    sealed record IndexVisuels(
        Dictionary<string, List<string>> Jaquettes,
        Dictionary<string, List<string>> Fonds,
        Dictionary<string, List<string>> Logos,
        Dictionary<string, List<string>> Captures,
        Dictionary<string, List<string>> Tranches,
        Dictionary<string, List<string>> Dos,
        Dictionary<string, List<string>> Videos,
        Dictionary<string, List<string>> Notices
    );

    Snapshot Build()
    {
        var construction = new Construction { ClesMasquees = config.Current.Hidden.ToHashSet() };

        LireEmulateursLaunchBox(construction);
        AjouterEmulateursTelecharges(construction);
        AjouterEmulateursReconnus(construction);

        foreach (var fichierConsole in FichesDesConsoles())
        {
            AjouterConsole(fichierConsole, construction);
        }

        AjouterRomsTrouvees(construction);
        AjouterJeuxPc(construction);

        var catalogue = Terminer(construction);

        return catalogue with
        {
            CheminsMasques = ReunirCheminsMasques(catalogue),
            DossiersEmulateurs = construction.DossiersEmulateurs,
        };
    }

    /// <summary>Un fichier utile à un jeu visible reste accessible, même si un jeu masqué s'en sert aussi.</summary>
    HashSet<string> ReunirCheminsMasques(Snapshot catalogue)
    {
        var comparateur = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        var fichiersDesJeux = catalogue.HiddenGames.Values.SelectMany(jeu => jeu.Files);
        var fichiersDesEmulateurs = catalogue.HiddenEmulators.Values.SelectMany(emulateur => emulateur.Files);

        var fichiers = fichiersDesJeux
            .Concat(fichiersDesEmulateurs)
            .Where(fichier => !catalogue.Files.ContainsKey(fichier.Path))
            .Select(fichier => FullOf(fichier.Path))
            .OfType<string>();

        var jeuxPc = dossierCourant?.Get() ?? [];

        var dossiers = jeuxPc
            .Where(jeu => jeu.Hidden || catalogue.HiddenGames.ContainsKey(jeu.Id))
            .Select(jeu => jeu.Dir);

        return fichiers.Concat(dossiers).ToHashSet(comparateur);
    }

    // ---------- émulateurs ----------
    void LireEmulateursLaunchBox(Construction construction)
    {
        var fichier = Path.Combine(Donnees, "Emulators.xml");

        if (!File.Exists(fichier))
        {
            return;
        }

        var fiches = XDocument.Load(fichier).Root!;

        foreach (var fiche in fiches.Elements("Emulator"))
        {
            AjouterEmulateur(fiche, construction);
        }

        construction.Liens.AddRange(fiches.Elements("EmulatorPlatform").Select(LireLien));
    }

    void AjouterEmulateur(XElement fiche, Construction construction)
    {
        var id = Texte(fiche, "ID")?.ToLowerInvariant();
        var programme = TrouverFichier(Texte(fiche, "ApplicationPath"));

        if (id is null || programme is null)
        {
            return;
        }

        PublierEmulateur(id, Texte(fiche, "Title") ?? id, programme, Texte(fiche, "CommandLine") ?? "", construction);
    }

    /// <summary>
    /// Émulateurs téléchargés depuis le backoffice. Leurs liens passent après ceux de LaunchBox : ils ne servent qu'aux
    /// consoles qui n'ont pas déjà un émulateur.
    /// </summary>
    void AjouterEmulateursTelecharges(Construction construction)
    {
        var programmesConnus = construction
            .Emulateurs.Values
            .Concat(construction.EmulateursMasques.Values)
            .Select(emulateur => emulateur.Exe)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var (telecharge, source) in telecharges?.Installed() ?? [])
        {
            var id = PrefixeTelecharge + telecharge.Id;
            var programme = Trouver($"{NomEmulateurs}/{telecharge.Folder}/{telecharge.Program}");

            // Déjà déclaré dans LaunchBox : sa fiche l'emporte.
            if (programme is null || programmesConnus.Contains(CheminRelatif(programme.FullName)!))
            {
                continue;
            }

            PublierEmulateur(id, telecharge.Name, programme, source?.Arguments ?? "", construction);

            if (source?.Arguments is null)
            {
                continue;
            }

            foreach (var plateforme in source.Platforms)
            {
                construction.Liens.Add(new LienEmulateur(id, plateforme, source.Arguments, true, false));
            }
        }
    }

    void PublierEmulateur(
        string id,
        string titre,
        FileInfo programme,
        string arguments,
        Construction construction
    )
    {
        var masque = construction.ClesMasquees.Contains("emulator:" + id) || config.IsHidden(programme.FullName);

        var dossierEmulateur = programme.Directory!.FullName;
        construction.DossiersEmulateurs.Add((dossierEmulateur, programme.Name));

        bool EstPersonnel(FileSystemInfo element) =>
            FichiersPersonnels.Contains(programme.Name, Path.GetRelativePath(dossierEmulateur, element.FullName));

        var fichiers = ParcourirDossier(programme.Directory!, dossier =>
                dossier.Name.Equals("Roms", StringComparison.OrdinalIgnoreCase) || EstPersonnel(dossier)
            )
            .Where(fichier => !EstPersonnel(fichier))
            .Where(fichier => masque || !config.IsHidden(fichier.FullName))
            .ToList();

        var chemin = CheminRelatif(programme.FullName)!;
        var taille = fichiers.Sum(fichier => fichier.Length);
        var infos = new InfosEmulateur(id, titre, taille, chemin);
        var manifeste = new ManifesteEmulateur(infos, chemin, [.. fichiers.Select(Entree)]);

        if (masque)
        {
            construction.EmulateursMasques[id] = manifeste;
            return;
        }

        PublierFichiers(fichiers, construction);
        construction.Emulateurs[id] = manifeste;
        construction.ArgumentsEmulateurs[id] = arguments;
    }

    static LienEmulateur LireLien(XElement fiche)
    {
        return new LienEmulateur(
            Texte(fiche, "Emulator")?.ToLowerInvariant() ?? "",
            Texte(fiche, "Platform") ?? "",
            Texte(fiche, "CommandLine"),
            Texte(fiche, "Default") == "true",
            Texte(fiche, "AutoExtract") == "true"
        );
    }

    /// <summary>
    /// Fichier désigné par LaunchBox. Null pour un raccourci (steam://, xbox://) ou un fichier hors des dossiers
    /// partagés.
    /// </summary>
    FileInfo? TrouverFichier(string? cheminLaunchBox)
    {
        if (cheminLaunchBox is null || Normaliser(cheminLaunchBox) is not { } relatif)
        {
            return null;
        }

        return Trouver(relatif);
    }

    void PublierFichiers(IEnumerable<FileInfo> fichiers, Construction construction)
    {
        foreach (var fichier in fichiers)
        {
            construction.Fichiers[CheminRelatif(fichier.FullName)!] = fichier.FullName;
        }
    }

    // ---------- jeux des fiches LaunchBox ----------
    void AjouterConsole(string fichierConsole, Construction construction)
    {
        IndexVisuels? index = null;

        foreach (var fiche in XDocument.Load(fichierConsole).Root!.Elements("Game"))
        {
            var id = Texte(fiche, "ID")?.ToLowerInvariant();
            var fichierPrincipal = TrouverFichier(Texte(fiche, "ApplicationPath"));

            if (id is null || fichierPrincipal is null)
            {
                continue;
            }

            var plateforme = Texte(fiche, "Platform") ?? Path.GetFileNameWithoutExtension(fichierConsole);
            index ??= IndexerVisuels(plateforme);
            AjouterJeu(
                LireFiche(id, fiche, fichierPrincipal, plateforme),
                fichierPrincipal,
                FichiersDuJeu(fichierPrincipal),
                index,
                construction
            );
        }
    }

    static FicheJeu LireFiche(string id, XElement fiche, FileInfo fichierPrincipal, string plateforme)
    {
        return new FicheJeu(
            id,
            Texte(fiche, "Title") ?? fichierPrincipal.Name,
            plateforme,
            Texte(fiche, "Emulator")?.ToLowerInvariant(),
            Texte(fiche, "CommandLine"),
            Texte(fiche, "ReleaseDate"),
            Texte(fiche, "Developer"),
            Texte(fiche, "Genre"),
            Texte(fiche, "Notes"),
            LireDate(Texte(fiche, "DateAdded"))
        );
    }

    IndexVisuels IndexerVisuels(string plateforme)
    {
        return new IndexVisuels(
            IndexDesVisuels(plateforme, TypesJaquette),
            IndexDesVisuels(plateforme, TypesFond),
            IndexDesVisuels(plateforme, TypesLogo),
            IndexDesVisuels(plateforme, TypesCapture),
            IndexDesVisuels(plateforme, TypesTranche),
            IndexDesVisuels(plateforme, TypesDos),
            IndexDesVisuels(plateforme, [""], Emplacements.Videos, ExtensionsVideo),
            IndexDesVisuels(plateforme, [""], Emplacements.Manuals, ExtensionsManuel)
        );
    }

    void AjouterJeu(
        FicheJeu fiche,
        FileInfo fichierPrincipal,
        List<FileInfo> fichiersTrouves,
        IndexVisuels index,
        Construction construction
    )
    {
        var id = fiche.Id;
        var plateforme = fiche.Plateforme;
        var titre = fiche.Titre;
        var masque = construction.ClesMasquees.Contains("game:" + id) || config.IsHidden(fichierPrincipal.FullName);

        var lancement = ChoisirLancement(fiche, construction);

        if (Path.GetFileName(lancement?.Exe) is "mame.exe")
        {
            fichiersTrouves.AddRange(FichiersNecessairesMame(fichierPrincipal));
        }

        var fichiers = fichiersTrouves
            .Where(fichier => masque || !config.IsHidden(fichier.FullName))
            .ToList();

        if (masque)
        {
            construction.IdsMasques.Add(id);
        }
        else
        {
            PublierFichiers(fichiers, construction);
        }

        var cle = MediaKey(titre);
        var visuelsTelecharges = media?.Get(MagasinVisuels.GameKey(id));

        // Visuels téléchargés : seulement pour ce que LaunchBox n'a pas.
        var jaquette = Premier(index.Jaquettes, cle) ?? media?.PathOf(visuelsTelecharges?.Cover);
        var fond = Premier(index.Fonds, cle) ?? media?.PathOf(visuelsTelecharges?.Background);
        var logo = Premier(index.Logos, cle) ?? media?.PathOf(visuelsTelecharges?.Logo);

        if (jaquette is not null)
        {
            construction.Jaquettes[id] = jaquette;
        }

        // Les autres fonds complètent les captures.
        var autresFonds = index.Fonds.GetValueOrDefault(cle, []).Skip(1);

        var captures = index
            .Captures
            .GetValueOrDefault(cle, [])
            .Concat(autresFonds)
            .Take(MaxCaptures)
            .ToList();

        if (captures.Count == 0)
        {
            captures = CapturesTelechargees(visuelsTelecharges);
        }

        AjouterCaptures(id, captures, construction);

        var dateSortie = fiche.DateSortie;
        var annee = dateSortie is { Length: >= 4 } ? dateSortie[..4] : visuelsTelecharges?.Year;

        var infos = new InfosJeu(
            id,
            titre,
            plateforme,
            annee,
            fiche.Developpeur,
            fiche.Genre,
            fiche.Notes ?? visuelsTelecharges?.Notes,
            fichiers.Sum(fichier => fichier.Length),
            lancement?.EmulatorId,
            jaquette is not null,
            fiche.DateAjout,
            HasBackdrop: AjouterVisuel(id, ImagesJeu.Background, fond, construction),
            HasLogo: AjouterVisuel(id, ImagesJeu.Logo, logo, construction),
            Shots: captures.Count,
            HasSpine: AjouterVisuel(id, ImagesJeu.Spine, Premier(index.Tranches, cle), construction),
            HasBack: AjouterVisuel(id, ImagesJeu.Back, Premier(index.Dos, cle), construction),
            HasVideo: AjouterVisuel(id, ImagesJeu.Video, Premier(index.Videos, cle), construction),
            HasManual: AjouterVisuel(id, ImagesJeu.Manual, Premier(index.Notices, cle), construction)
        );

        construction.Jeux[id] = new ManifesteJeu(
            infos,
            CheminRelatif(fichierPrincipal.FullName)!,
            [.. fichiers.Select(Entree)],
            lancement
        );
    }

    static string? Premier(Dictionary<string, List<string>> index, string cle)
    {
        return index.GetValueOrDefault(cle)?[0];
    }

    static DateTimeOffset? LireDate(string? texte)
    {
        var lisible = DateTimeOffset.TryParse(texte, CultureInfo.InvariantCulture, out var date);

        return lisible ? date : null;
    }

    /// <summary>Range un visuel s'il existe, et dit s'il existe.</summary>
    static bool AjouterVisuel(string id, string nom, string? chemin, Construction construction)
    {
        if (chemin is null)
        {
            return false;
        }

        construction.Visuels[(id, nom)] = chemin;

        return true;
    }

    static void AjouterCaptures(string id, List<string> captures, Construction construction)
    {
        for (var i = 0; i < captures.Count; i++)
        {
            construction.Visuels[(id, ImagesJeu.Shot(i))] = captures[i];
        }
    }

    List<string> CapturesTelechargees(FicheVisuels? visuelsTelecharges)
    {
        if (media is null || visuelsTelecharges is null)
        {
            return [];
        }

        return visuelsTelecharges
            .Shots
            .Select(media.PathOf)
            .OfType<string>()
            .Take(MaxCaptures)
            .ToList();
    }

    static ParametresLancement? ChoisirLancement(FicheJeu fiche, Construction construction)
    {
        var id = fiche.Emulateur;
        var plateforme = fiche.Plateforme;

        if (id is null || !construction.Emulateurs.ContainsKey(id))
        {
            id = construction
                .Liens.FirstOrDefault(lien =>
                    lien.Plateforme == plateforme
                    && lien.ParDefaut
                    && construction.Emulateurs.ContainsKey(lien.Emulateur)
                )
                ?.Emulateur;
        }

        if (id is null || !construction.Emulateurs.TryGetValue(id, out var emulateur))
        {
            return null;
        }

        var lienChoisi = construction.Liens.FirstOrDefault(lien =>
            lien.Emulateur == id && lien.Plateforme == plateforme
        );

        var arguments = fiche.Arguments ?? lienChoisi?.Arguments ?? construction.ArgumentsEmulateurs[id];

        var extraire = fiche.ExtraireArchive || lienChoisi?.ExtraireArchive == true;

        return new ParametresLancement(id, emulateur.Exe, arguments, extraire);
    }

    // ---------- jeux PC ----------
    /// <summary>
    /// Jeux PC trouvés dans les dossiers ouverts à tous. Une fiche LaunchBox du même jeu passe toujours avant.
    /// </summary>
    void AjouterJeuxPc(Construction construction)
    {
        if (dossierCourant?.Get() is not { Count: > 0 } jeuxTrouves)
        {
            return;
        }

        var fichiersLaunchBox = construction.Jeux.Values.Select(jeu => jeu.MainFile).ToList();

        var programmesEmulateurs = construction
            .Emulateurs.Values
            .Concat(construction.EmulateursMasques.Values)
            .Select(emulateur => emulateur.Exe)
            .ToList();

        var index = IndexerVisuelsPc();

        foreach (var jeu in jeuxTrouves.Where(jeu => jeu.OuvertATous))
        {
            var dossier = CheminRelatif(jeu.Dir) + "/";

            bool EstDansLeDossier(string chemin)
            {
                return chemin.StartsWith(dossier, StringComparison.OrdinalIgnoreCase);
            }

            if (fichiersLaunchBox.Any(EstDansLeDossier))
            {
                construction.DejaDansLaunchBox.Add(jeu.Id);
                continue;
            }

            // Un émulateur rangé dans le même dossier n'est pas un jeu.
            if (programmesEmulateurs.Any(EstDansLeDossier))
            {
                continue;
            }

            AjouterJeuPc(jeu, index, construction);
        }
    }

    IndexVisuels IndexerVisuelsPc()
    {
        // Ni logo ni capture à la place d'une jaquette : une jaquette dessinée est plus jolie.
        var typesJaquettes = TypesJaquette[..4];
        var index = IndexerVisuels(PlateformeWindows);

        return new IndexVisuels(
            ParTitreComparable(IndexDesVisuels(PlateformeWindows, typesJaquettes)),
            ParTitreComparable(index.Fonds),
            ParTitreComparable(index.Logos),
            ParTitreComparable(index.Captures),
            ParTitreComparable(index.Tranches),
            ParTitreComparable(index.Dos),
            ParTitreComparable(index.Videos),
            ParTitreComparable(index.Notices)
        );
    }

    /// <summary>
    /// Les images LaunchBox sont rangées par titre : la comparaison accepte « The », « &amp; » et les accents.
    /// </summary>
    static Dictionary<string, List<string>> ParTitreComparable(Dictionary<string, List<string>> index)
    {
        var comparable = new Dictionary<string, List<string>>();

        foreach (var (titre, images) in index)
        {
            comparable.TryAdd(ServiceVisuels.TitleKey(titre), images);
        }

        return comparable;
    }

    void AjouterJeuPc(JeuDossier jeu, IndexVisuels index, Construction construction)
    {
        var programme = Path.Combine(jeu.Dir, jeu.Exe.Replace('/', Path.DirectorySeparatorChar));

        if (CheminRelatif(programme) is not { } fichierPrincipal)
        {
            return;
        }

        var masque =
            jeu.Hidden
            || construction.ClesMasquees.Contains("game:" + jeu.Id)
            || config.IsHidden(programme);

        if (masque)
        {
            construction.IdsMasques.Add(jeu.Id);
        }

        var cle = ServiceVisuels.TitleKey(jeu.Title);
        var visuelsTelecharges = media?.Get(MagasinVisuels.GameKey(jeu.Id));
        var jaquette = ChoisirJaquettePc(jeu, visuelsTelecharges, Premier(index.Jaquettes, cle), construction);
        var fond = media?.PathOf(visuelsTelecharges?.Background) ?? Premier(index.Fonds, cle);
        var logo = media?.PathOf(visuelsTelecharges?.Logo) ?? Premier(index.Logos, cle);

        var captures = index
            .Captures
            .GetValueOrDefault(cle, [])
            .Concat(CapturesTelechargees(visuelsTelecharges))
            .Take(MaxCaptures)
            .ToList();

        AjouterCaptures(jeu.Id, captures, construction);

        DateTimeOffset? dateAjout =
            jeu.Files.Count > 0 ? new DateTimeOffset(Directory.GetCreationTimeUtc(jeu.Dir)) : null;

        var infos = new InfosJeu(
            jeu.Id,
            jeu.Title,
            PlateformeWindows,
            visuelsTelecharges?.Year ?? jeu.Year,
            jeu.Maker,
            Genre: null,
            visuelsTelecharges?.Notes,
            jeu.Size,
            EmulatorId: null,
            jaquette is not null,
            dateAjout,
            HasBackdrop: AjouterVisuel(jeu.Id, ImagesJeu.Background, fond, construction),
            HasLogo: AjouterVisuel(jeu.Id, ImagesJeu.Logo, logo, construction),
            Shots: captures.Count,
            HasSpine: AjouterVisuel(jeu.Id, ImagesJeu.Spine, Premier(index.Tranches, cle), construction),
            HasBack: AjouterVisuel(jeu.Id, ImagesJeu.Back, Premier(index.Dos, cle), construction),
            HasVideo: AjouterVisuel(jeu.Id, ImagesJeu.Video, Premier(index.Videos, cle), construction),
            HasManual: AjouterVisuel(jeu.Id, ImagesJeu.Manual, Premier(index.Notices, cle), construction),
            Flat: config.Current.FlatGames
        );

        var fichiers = ListerFichiersPc(jeu, masque, construction);

        construction.Jeux[jeu.Id] = new ManifesteJeu(
            infos,
            fichierPrincipal,
            fichiers,
            new ParametresLancement("", fichierPrincipal, "", false)
        );
    }

    /// <summary>
    /// Le visuel choisi à la main, puis l'image rangée avec le jeu, puis LaunchBox, et enfin la jaquette dessinée.
    /// </summary>
    string? ChoisirJaquettePc(
        JeuDossier jeu,
        FicheVisuels? visuelsTelecharges,
        string? jaquetteLaunchBox,
        Construction construction
    )
    {
        var imageDuDossier = jeu.LocalCover is not null && !config.IsHidden(jeu.LocalCover) ? jeu.LocalCover : null;

        var jaquette = media?.PathOf(visuelsTelecharges?.Cover) ?? imageDuDossier ?? jaquetteLaunchBox;

        if (jaquette is null && jeu.DrawnCover is not null)
        {
            jaquette = jeu.DrawnCover;
            construction.JaquettesDessinees.Add(jeu.Id);
        }

        if (jaquette is not null)
        {
            construction.Jaquettes[jeu.Id] = jaquette;
        }

        return jaquette;
    }

    List<FichierJeu> ListerFichiersPc(JeuDossier jeu, bool masque, Construction construction)
    {
        var fichiers = jeu
            .Files
            .Where(fichier => masque || !config.IsHidden(fichier.FullName))
            .Where(fichier => CheminRelatif(fichier.FullName) is not null)
            .ToList();

        if (!masque)
        {
            PublierFichiers(fichiers, construction);
        }

        return [.. fichiers.Select(Entree)];
    }

    // ---------- fin ----------
    static Snapshot Terminer(Construction construction)
    {
        var (jeuxMasques, jaquettesMasquees) = RetirerJeuxMasques(construction);

        var jeux = construction
            .Jeux.Values
            .Select(jeu => jeu.Game)
            .OrderBy(jeu => jeu.Platform)
            .ThenBy(jeu => jeu.Title)
            .ToList();

        var emulateurs = construction
            .Emulateurs.Values
            .Select(emulateur => emulateur.Emulator)
            .OrderBy(emulateur => emulateur.Title)
            .ToList();

        return new Snapshot(
            new Catalogue(jeux, emulateurs),
            construction.Jeux,
            construction.Emulateurs,
            construction.Fichiers,
            construction.Jaquettes,
            construction.Visuels
        )
        {
            Drawn = construction.JaquettesDessinees,
            Known = construction.DejaDansLaunchBox,
            HiddenGames = jeuxMasques,
            HiddenEmulators = construction.EmulateursMasques,
            HiddenCovers = jaquettesMasquees,
        };
    }

    /// <summary>Les jeux masqués quittent le catalogue ; le backoffice les retrouve à part.</summary>
    static (Dictionary<string, ManifesteJeu> Jeux, Dictionary<string, string> Jaquettes) RetirerJeuxMasques(
        Construction construction
    )
    {
        var jeux = new Dictionary<string, ManifesteJeu>();
        var jaquettes = new Dictionary<string, string>();

        foreach (var id in construction.IdsMasques)
        {
            if (construction.Jeux.Remove(id, out var jeu))
            {
                jeux[id] = jeu;
            }

            if (construction.Jaquettes.Remove(id, out var jaquette))
            {
                jaquettes[id] = jaquette;
            }
        }

        var visuelsMasques = construction
            .Visuels.Keys.Where(visuel => construction.IdsMasques.Contains(visuel.Game))
            .ToList();

        foreach (var visuel in visuelsMasques)
        {
            construction.Visuels.Remove(visuel);
        }

        return (jeux, jaquettes);
    }
}
