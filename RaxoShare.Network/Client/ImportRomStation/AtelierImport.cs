using System.Text.Json;
using System.Xml;

namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>
/// Point d'entrée de la section « Import RomStation ». Un seul travail à la fois ; il continue si l'on change de page,
/// et la page relit Occupe, Etat et Avancement.
/// </summary>
public sealed class AtelierImport
{
    readonly DepotEmulateurs _depot;
    readonly FichesLaunchBox _fiches;
    readonly GestionnaireEmulateurs _gestionnaire;
    readonly LecteurCatalogue _lecteurCatalogue;
    readonly RangeurJeux _rangeur;
    readonly MiseAJourLaunchBox _miseAJour;
    readonly TelechargementsRomStation _telechargements;

    readonly SurveillanceRomStation _surveillance;

    public DossiersImport Dossiers { get; }
    public bool Occupe { get; private set; }

    /// <summary>Étape en cours, ou résultat du dernier travail.</summary>
    public string Etat { get; private set; } = "";

    /// <summary>Pourcentage de la copie en cours ; null si la durée est inconnue.</summary>
    public int? Avancement { get; private set; }

    /// <summary>Augmente au début et à la fin de chaque travail.</summary>
    public int Version { get; private set; }

    /// <summary>Vrai si LaunchBox et RaxoShare ne montrent pas encore les derniers changements.</summary>
    public bool ImportNecessaire { get; private set; }

    public AtelierImport(DossiersImport dossiers)
    {
        Dossiers = dossiers;
        _depot = new DepotEmulateurs(dossiers);
        _fiches = new FichesLaunchBox(dossiers);
        _gestionnaire = new GestionnaireEmulateurs(dossiers, _depot, _fiches);
        _lecteurCatalogue = new LecteurCatalogue(dossiers);
        _rangeur = new RangeurJeux(dossiers);
        _miseAJour = new MiseAJourLaunchBox(dossiers);
        _telechargements = new TelechargementsRomStation(dossiers);
        _surveillance = new SurveillanceRomStation(dossiers);
        Dossiers.RomStation = _surveillance.Lire().RomStation ?? Dossiers.RomStation;
    }

    /// <summary>Null si ce PC n'a pas les scripts d'import : la section n'est alors pas affichée.</summary>
    public static AtelierImport? Trouver()
    {
        var dossiers = DossiersImport.Trouver();

        if (dossiers is null)
        {
            return null;
        }

        return new AtelierImport(dossiers);
    }

    // ---------- lecture ----------
    public List<Emulateur> Emulateurs()
    {
        return _depot.Lire();
    }

    public int NombreJeux(Emulateur emulateur)
    {
        return _fiches.NombreJeux(emulateur);
    }

    public List<JeuEnAttente> JeuxEnAttente()
    {
        return _telechargements.Lister();
    }

    /// <summary>Change quand la page doit être relue, même si le changement vient de la surveillance automatique.</summary>
    public string Empreinte()
    {
        var fiches = Path.Combine(Dossiers.LaunchBox, "Data", "Emulators.xml");
        var liste = File.GetLastWriteTimeUtc(Dossiers.FichierEmulateurs).Ticks;
        var import = File.GetLastWriteTimeUtc(fiches).Ticks;

        return $"{Version}|{liste}|{import}|{_telechargements.Empreinte()}|{_surveillance.Empreinte()}";
    }

    // ---------- import automatique ----------
    public ReglagesSurveillance ReglagesAutomatiques()
    {
        return _surveillance.Lire();
    }

    public DernierImport? DernierImport()
    {
        return _surveillance.DernierImport();
    }

    public bool SurveillanceEnMarche()
    {
        return _surveillance.EstEnMarche();
    }

    public async Task ReglerAutomatiqueAsync(ReglagesSurveillance reglages)
    {
        _surveillance.Enregistrer(reglages);
        Dossiers.RomStation = reglages.RomStation ?? Dossiers.RomStation;

        if (reglages.Actif)
        {
            await _surveillance.DemarrerAsync();
        }
    }

    // ---------- émulateurs ----------
    public Task<CatalogueLaunchBox> CatalogueAsync()
    {
        return _lecteurCatalogue.LireAsync();
    }

    public NouvelEmulateur Preparer(string programme, CatalogueLaunchBox catalogue)
    {
        return _gestionnaire.Preparer(programme, catalogue);
    }

    public string DossierJeuxPropose(NouvelEmulateur nouveau, string console, bool deplacer)
    {
        return _gestionnaire.DossierJeuxPropose(nouveau, console, deplacer);
    }

    public bool ChangeDossierNonVide(Emulateur emulateur, string dossierJeux)
    {
        return _gestionnaire.ChangeDossierNonVide(emulateur, dossierJeux);
    }

    // ---------- travaux ----------
    public async Task<List<JeuDetecte>> DetecterAsync(IEnumerable<string> fichiers)
    {
        List<JeuDetecte> jeux = [];

        await TravaillerAsync(
            "Reconnaissance des jeux…",
            async () =>
            {
                jeux = await _rangeur.DetecterAsync(fichiers);
                return "";
            }
        );

        return jeux;
    }

    /// <summary>origine : le téléchargement RomStation d'où viennent ces jeux, ou null.</summary>
    public Task RangerAsync(List<JeuDetecte> jeux, bool garderOriginaux, JeuEnAttente? origine)
    {
        return TravaillerAsync(
            "Rangement des jeux…",
            async () =>
            {
                var bilan = await _rangeur.RangerAsync(
                    jeux,
                    garderOriginaux,
                    pourcentage => Avancement = pourcentage,
                    AfficherEtape
                );

                if (origine is not null)
                {
                    _telechargements.Nettoyer(origine);
                }

                ImportNecessaire |= bilan.Ranges > 0;

                return Resumer(bilan);
            }
        );
    }

    static string Resumer(BilanRangement bilan)
    {
        var message = $"{bilan.Ranges} jeu(x) rangé(s).";

        if (bilan.Ranges > 0)
        {
            message += " Lancez l'import pour les voir dans LaunchBox et RaxoShare.";
        }

        if (bilan.Problemes.Count > 0)
        {
            message += "\nNon rangés :\n" + string.Join('\n', bilan.Problemes);
        }

        return message;
    }

    public Task ImporterAsync()
    {
        return TravaillerAsync(
            "Import en cours…",
            async () =>
            {
                var bilan = await _miseAJour.LancerAsync(FichesLaunchBox.EstOuvert(), AfficherEtape);
                ImportNecessaire = false;

                return bilan;
            }
        );
    }

    /// <summary>Ces changements peuvent déplacer de gros dossiers : ils ne bloquent pas la fenêtre.</summary>
    public async Task AjouterAsync(NouvelEmulateur nouveau, SaisieEmulateur saisie, CatalogueLaunchBox catalogue)
    {
        await ChangerAsync(() => _gestionnaire.Ajouter(nouveau, saisie, catalogue));
        ImportNecessaire = true;
        Etat = $"{saisie.Nom} est ajouté. Déposez ses jeux ici, puis lancez l'import.";
    }

    public async Task ModifierAsync(Emulateur emulateur, SaisieEmulateur saisie, bool deplacerJeux)
    {
        await ChangerAsync(() => _gestionnaire.Modifier(emulateur, saisie, deplacerJeux));
        Etat = $"{emulateur.Nom} est modifié.";
    }

    public void Retirer(Emulateur emulateur)
    {
        VerifierLibre();
        _gestionnaire.Retirer(emulateur);
        Etat = $"{emulateur.Nom} est retiré de la liste.";
        Version++;
    }

    /// <summary>Les problèmes remontent à la page : la saisie y est gardée pour être corrigée.</summary>
    async Task ChangerAsync(Action changement)
    {
        VerifierLibre();
        Commencer("Enregistrement…");

        try
        {
            await Task.Run(changement);
        }
        finally
        {
            Etat = "";
            Terminer();
        }
    }

    /// <summary>travail renvoie le message final ; une erreur prévisible devient ce message.</summary>
    async Task TravaillerAsync(string annonce, Func<Task<string>> travail)
    {
        VerifierLibre();
        Commencer(annonce);

        try
        {
            Etat = await travail();
        }
        catch (Exception erreur)
            when (erreur
                    is ProblemeException
                        or IOException
                        or UnauthorizedAccessException
                        or JsonException
                        or XmlException
            )
        {
            Etat = erreur.Message;
        }
        finally
        {
            Terminer();
        }
    }

    void VerifierLibre()
    {
        if (Occupe)
        {
            throw new ProblemeException("Un travail est déjà en cours : attendez sa fin.");
        }
    }

    void Commencer(string annonce)
    {
        Occupe = true;
        Etat = annonce;
        Avancement = null;
        Version++;
    }

    void Terminer()
    {
        Occupe = false;
        Avancement = null;
        Version++;
    }

    void AfficherEtape(string etape)
    {
        if (etape.Trim() != "")
        {
            Etat = etape.Trim();
            Avancement = null;
        }
    }
}
