namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>
/// Ajoute, modifie et retire des émulateurs. La liste est relue avant chaque changement : un script ou une autre
/// personne a pu la modifier entre-temps.
/// </summary>
public sealed class GestionnaireEmulateurs(DossiersImport dossiers, DepotEmulateurs depot, FichesLaunchBox fiches)
{
    static readonly string[] Archives = [".zip", ".7z", ".rar"];
    static readonly string[] Disques = [".cue", ".iso", ".chd", ".m3u", ".gdi", ".ccd", ".mds"];

    // ---------- ajout ----------
    public NouvelEmulateur Preparer(string programme, CatalogueLaunchBox catalogue)
    {
        var connu = LecteurCatalogue.Reconnaitre(catalogue, Path.GetFileName(programme));
        var dossier = Path.GetDirectoryName(programme)!;

        var present = depot
            .Lire()
            .FirstOrDefault(emulateur => MemeChemin(dossiers.ProgrammeDe(emulateur), programme));

        var nom = present?.Nom ?? connu?.Nom ?? Path.GetFileNameWithoutExtension(programme);

        var deplacable =
            present is null
            && !DossiersImport.EstDans(dossier, dossiers.Emulateurs)
            && dossiers.EstPropreAUnEmulateur(dossier);

        return new NouvelEmulateur(programme, nom, connu, present is not null, deplacable);
    }

    public string DossierJeuxPropose(NouvelEmulateur nouveau, string console, bool deplacer)
    {
        var nomDossier = "Roms";

        // Un même émulateur pour deux consoles : un dossier de jeux pour chacune.
        if (nouveau.DejaPresent && console != "")
        {
            nomDossier = "Roms - " + string.Join('_', console.Split(Path.GetInvalidFileNameChars()));
        }

        return Path.Combine(DossierFinal(nouveau, deplacer), nomDossier);
    }

    public void Ajouter(NouvelEmulateur nouveau, SaisieEmulateur saisie, CatalogueLaunchBox catalogue)
    {
        var emulateurs = depot.Lire();
        var extensions = LireExtensions(saisie.Extensions);
        VerifierAjout(nouveau, saisie, emulateurs);

        var dossier = DossierFinal(nouveau, saisie.Deplacer);

        if (saisie.Deplacer)
        {
            if (Directory.Exists(dossier))
            {
                throw new ProblemeException($"Il existe déjà un dossier « {dossier} ».");
            }

            DeplaceurDossiers.Deplacer(Path.GetDirectoryName(nouveau.Chemin)!, dossier);
        }

        var emulateur = CreerEntree(nouveau, saisie, catalogue, extensions, dossier);
        ChangerDossierJeux(emulateur, saisie.DossierJeux);
        emulateurs.Add(emulateur);
        depot.Enregistrer(emulateurs);
    }

    static void VerifierAjout(NouvelEmulateur nouveau, SaisieEmulateur saisie, List<Emulateur> emulateurs)
    {
        if (saisie.Nom == "" || saisie.Console == "")
        {
            throw new ProblemeException("Indiquez le nom et la console.");
        }

        // LaunchBox nomme un fichier d'après la console.
        if (saisie.Console.IndexOfAny([.. Path.GetInvalidFileNameChars(), '\'']) >= 0)
        {
            throw new ProblemeException("Choisissez une console de la liste.");
        }

        var memeNom = emulateurs
            .Where(emulateur => emulateur.Nom.Equals(saisie.Nom, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (memeNom.Any(emulateur => emulateur.Consoles.Contains(saisie.Console, StringComparer.OrdinalIgnoreCase)))
        {
            throw new ProblemeException($"{saisie.Nom} est déjà dans la liste pour cette console.");
        }

        if (memeNom.Count > 0 && !nouveau.DejaPresent)
        {
            throw new ProblemeException("Un autre émulateur porte déjà ce nom : choisissez-en un autre.");
        }
    }

    Emulateur CreerEntree(
        NouvelEmulateur nouveau,
        SaisieEmulateur saisie,
        CatalogueLaunchBox catalogue,
        List<string> extensions,
        string dossier
    )
    {
        var emulateur = new Emulateur
        {
            Nom = saisie.Nom,
            Dossier = dossier,
            Programme = Path.GetFileName(nouveau.Chemin),
            Options = saisie.Options,
            Consoles = [saisie.Console],
            Extensions = extensions.Except(Archives).ToList(),
            Detection = "Simple",
            Archives = "Extract",
            ReglagesLaunchBox = ReglagesDe(nouveau.Connu),
        };

        if (DossiersImport.EstDans(dossier, dossiers.Emulateurs))
        {
            emulateur.Dossier = Path.GetRelativePath(dossiers.Emulateurs, dossier);
        }

        if (extensions.Intersect(Archives).Any())
        {
            emulateur.Archives = "Native";
        }

        if (extensions.Intersect(Disques).Any())
        {
            emulateur.Detection = "Disc";
        }

        // Un jeu d'arcade est une archive que l'émulateur lit lui-même, sous le nom de son ensemble MAME.
        if (catalogue.Consoles.Any(console => console.Nom == saisie.Console && console.Arcade))
        {
            emulateur.Extensions = [".zip", ".7z"];
            emulateur.Archives = "Native";
            emulateur.Detection = "Mame";
        }

        return emulateur;
    }

    static Dictionary<string, string>? ReglagesDe(EmulateurConnu? connu)
    {
        var reglages = new Dictionary<string, string>();

        if (connu is { NomSeul: true })
        {
            reglages["FileNameWithoutExtensionAndPath"] = "true";
        }

        if (connu is { SansGuillemets: true })
        {
            reglages["NoQuotes"] = "true";
        }

        if (connu is { SansEspace: true })
        {
            reglages["NoSpace"] = "true";
        }

        if (reglages.Count == 0)
        {
            return null;
        }

        return reglages;
    }

    string DossierFinal(NouvelEmulateur nouveau, bool deplacer)
    {
        var dossier = Path.GetDirectoryName(nouveau.Chemin)!;

        if (deplacer)
        {
            return Path.Combine(dossiers.Emulateurs, Path.GetFileName(dossier));
        }

        return dossier;
    }

    // ---------- modification ----------
    public bool ChangeDossierNonVide(Emulateur emulateur, string dossierJeux)
    {
        var actuel = dossiers.JeuxDe(emulateur);

        return !MemeChemin(actuel, dossierJeux) && !DeplaceurDossiers.EstVide(actuel);
    }

    public void Modifier(Emulateur emulateur, SaisieEmulateur saisie, bool deplacerJeux)
    {
        var extensions = LireExtensions(saisie.Extensions);
        var emulateurs = depot.Lire();
        var actuel = Retrouver(emulateurs, emulateur);
        var optionsChangees = actuel.Options != saisie.Options;

        if ((optionsChangees || deplacerJeux) && FichesLaunchBox.EstOuvert())
        {
            throw new ProblemeException("Fermez LaunchBox avant d'enregistrer ce changement.");
        }

        if (deplacerJeux)
        {
            DeplacerJeux(actuel, saisie.DossierJeux);
        }

        if (optionsChangees)
        {
            fiches.ChangerOptions(actuel, saisie.Options);
        }

        actuel.Options = saisie.Options;
        actuel.Extensions = extensions;
        ChangerDossierJeux(actuel, saisie.DossierJeux);
        depot.Enregistrer(emulateurs);
    }

    void DeplacerJeux(Emulateur emulateur, string nouveau)
    {
        var ancien = dossiers.JeuxDe(emulateur);

        if (DossiersImport.EstDans(nouveau, ancien) || DossiersImport.EstDans(ancien, nouveau))
        {
            throw new ProblemeException("Les deux dossiers sont l'un dans l'autre : choisissez un dossier séparé.");
        }

        if (!DeplaceurDossiers.EstVide(nouveau))
        {
            throw new ProblemeException("Le nouveau dossier n'est pas vide : choisissez un dossier vide.");
        }

        DeplaceurDossiers.Deplacer(ancien, nouveau);
        fiches.DeplacerChemins(emulateur, ancien, nouveau);
    }

    void ChangerDossierJeux(Emulateur emulateur, string dossierJeux)
    {
        emulateur.DossierJeux = null;

        if (!MemeChemin(dossierJeux, dossiers.JeuxHabituelsDe(emulateur)))
        {
            emulateur.DossierJeux = Path.TrimEndingDirectorySeparator(dossierJeux);
        }

        Directory.CreateDirectory(dossierJeux);
    }

    // ---------- retrait ----------
    /// <summary>Retire l'émulateur de la liste, sans toucher à ses fichiers ni à LaunchBox.</summary>
    public void Retirer(Emulateur emulateur)
    {
        var emulateurs = depot.Lire();
        emulateurs.Remove(Retrouver(emulateurs, emulateur));
        depot.Enregistrer(emulateurs);
    }

    // ---------- commun ----------
    static Emulateur Retrouver(List<Emulateur> emulateurs, Emulateur cherche)
    {
        var trouve = emulateurs.FirstOrDefault(emulateur =>
            emulateur.Nom == cherche.Nom && emulateur.Consoles.SequenceEqual(cherche.Consoles)
        );

        return trouve ?? throw new ProblemeException($"{cherche.Nom} n'est plus dans la liste.");
    }

    static List<string> LireExtensions(string texte)
    {
        var extensions = texte
            .ToLowerInvariant()
            .Split([' ', ',', ';', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Select(mot => "." + mot.TrimStart('*', '.'))
            .Distinct()
            .ToList();

        if (extensions.Count == 0)
        {
            throw new ProblemeException("Indiquez les types de fichiers des jeux, par exemple : .iso .cue");
        }

        return extensions;
    }

    static bool MemeChemin(string premier, string second)
    {
        return Path.TrimEndingDirectorySeparator(premier)
            .Equals(Path.TrimEndingDirectorySeparator(second), StringComparison.OrdinalIgnoreCase);
    }
}
