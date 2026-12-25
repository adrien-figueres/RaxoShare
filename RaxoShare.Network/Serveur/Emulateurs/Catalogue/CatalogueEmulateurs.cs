using System.Security.Cryptography;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Espace Émulateurs du backoffice : émulateurs proposés d'office ou ajoutés, téléchargés chez leur source puis rangés
/// dans le dossier des émulateurs. Le serveur n'exécute jamais ces programmes. Aucun jeu ni BIOS n'est fourni.
/// </summary>
public sealed class CatalogueEmulateurs : IDisposable
{
    const long MaxTelechargement = 600L << 20;
    const long Marge = 2L << 30;
    const int MaxSources = 100;
    const double OctetsParMo = 1024 * 1024;

    /// <summary>Ce qui se passe pour un émulateur.</summary>
    sealed class Travail
    {
        public bool EnCours;
        public string Etape = "";
        public int Pourcentage;
        public string? Erreur;
        public CancellationTokenSource? Arret;
    }

    /// <summary>Émulateur téléchargé, et la source dont il vient si elle existe toujours.</summary>
    public sealed record EmulateurRelie(EmulateurTelecharge Emulateur, SourceEmulateur? Source);

    readonly ConfigurationServeur _config;
    readonly LecteurSources _sources;
    readonly ILogger<CatalogueEmulateurs> _journal;
    readonly string _dossierTravail;

    readonly Lock _verrou = new();
    readonly Dictionary<string, Travail> _travaux = [];
    readonly Dictionary<string, string> _dernieres = [];

    /// <summary>Un seul téléchargement à la fois : les autres attendent leur tour.</summary>
    readonly SemaphoreSlim _tour = new(1);

    List<EmulateurTelecharge> _installes = [];
    string? _racineLue;
    int _version;

    public CatalogueEmulateurs(
        ConfigurationServeur config,
        string donnees,
        ILogger<CatalogueEmulateurs> journal,
        HttpMessageHandler? gestionnaire = null
    )
    {
        _config = config;
        _journal = journal;
        _sources = new LecteurSources(gestionnaire);
        _dossierTravail = Path.Combine(Path.GetFullPath(donnees), "emulateurs-telechargements");

        // Restes d'un téléchargement interrompu par un arrêt du serveur.
        EffacerTravail(_dossierTravail);
    }

    string Racine => _config.Place(Emplacements.Emulators);

    /// <summary>Change dès que la bibliothèque doit relire les émulateurs téléchargés.</summary>
    public int Version
    {
        get
        {
            lock (_verrou)
            {
                return _version;
            }
        }
    }

    // ---------- lecture ----------
    List<SourceEmulateur> Sources()
    {
        return SourcesOrigine.Toutes.Concat(_config.Current.EmulatorSources).ToList();
    }

    SourceEmulateur Trouver(string id)
    {
        return Sources().Find(source => source.Id == id) ?? throw new RefusException("Émulateur inconnu.", 404);
    }

    public string NameOf(string id)
    {
        return Trouver(id).Name;
    }

    void Relire()
    {
        var racine = Racine;
        var installes = new List<EmulateurTelecharge>();

        foreach (var (dossier, fiche) in DossierEmulateurs.Lire(racine))
        {
            if (fiche.Program != "" && File.Exists(Path.Combine(dossier, fiche.Program)))
            {
                installes.Add(
                    new EmulateurTelecharge(
                        fiche.Id,
                        fiche.Name,
                        fiche.Version,
                        fiche.Size,
                        fiche.Sha256,
                        fiche.Verified,
                        Path.GetFileName(dossier),
                        fiche.Program,
                        fiche.Date
                    )
                );
            }
        }

        lock (_verrou)
        {
            if (_racineLue != racine || !installes.SequenceEqual(_installes))
            {
                _version++;
            }

            _racineLue = racine;
            _installes = installes;
        }
    }

    /// <summary>Émulateurs téléchargés, pour le catalogue des launchers.</summary>
    public List<EmulateurRelie> Installed()
    {
        var sources = Sources();
        List<EmulateurTelecharge> installes;
        bool aLire;

        lock (_verrou)
        {
            aLire = _racineLue != Racine;
        }

        if (aLire)
        {
            Relire();
        }

        lock (_verrou)
        {
            installes = _installes;
        }

        return installes
            .Select(installe => new EmulateurRelie(installe, sources.Find(source => source.Id == installe.Id)))
            .ToList();
    }

    /// <summary>État complet. Programmes : chemins des émulateurs que la bibliothèque connaît déjà.</summary>
    public EspaceEmulateurs List(List<string> programmes)
    {
        var racine = Racine;
        var etats = new List<EtatEmulateur>();

        Relire();

        lock (_verrou)
        {
            foreach (var source in Sources())
            {
                var travail = _travaux.GetValueOrDefault(source.Id) ?? new Travail();

                etats.Add(
                    new EtatEmulateur(
                        source,
                        _installes.Find(installe => installe.Id == source.Id),
                        _dernieres.GetValueOrDefault(source.Id),
                        travail.EnCours,
                        travail.Etape,
                        travail.Pourcentage,
                        travail.Erreur,
                        ChercherExistant(source, programmes)
                    )
                );
            }
        }

        return new EspaceEmulateurs(_config.CheminsHote.VersHote(racine), ChercherProbleme(racine), etats);
    }

    string? ChercherExistant(SourceEmulateur source, List<string> programmes)
    {
        if (source.Program == "")
        {
            return null;
        }

        foreach (var programme in programmes)
        {
            var parties = programme.Split('/');
            var telecharge = parties.Length > 1 && _installes.Exists(installe => installe.Folder == parties[1]);

            if (!telecharge && OuvreurPaquet.CorrespondAuModele(source.Program, parties[^1]))
            {
                return programme;
            }
        }

        return null;
    }

    static string? ChercherProbleme(string racine)
    {
        if (racine == "" || !Directory.Exists(racine))
        {
            return "Le dossier des émulateurs est introuvable. Choisissez-le dans la page des dossiers partagés.";
        }

        if (ConfigurationServeur.WriteProblem(racine) is null)
        {
            return null;
        }

        if (OperatingSystem.IsWindows())
        {
            return "Le serveur n'a pas le droit d'écrire dans le dossier des émulateurs. Donnez le droit « Modifier » au compte SERVICE LOCAL (clic droit, Propriétés, Sécurité).";
        }

        return "Le serveur n'a pas le droit d'écrire dans le dossier des émulateurs. Vérifiez les volumes du conteneur et RAXO_ACCES.";
    }

    // ---------- sources ajoutées ----------
    public SourceEmulateur AddSource(DemandeSourceEmulateur demande)
    {
        var source = ControleSources.Verifier("perso-" + Guid.NewGuid().ToString("n")[..8], demande);

        if (_config.Current.EmulatorSources.Count >= MaxSources)
        {
            throw new RefusException($"{MaxSources} sources au plus.");
        }

        VerifierNomLibre(source);
        _config.Update(reglages => reglages with { EmulatorSources = [.. reglages.EmulatorSources, source] });

        return source;
    }

    public SourceEmulateur EditSource(string id, DemandeSourceEmulateur demande)
    {
        var source = ControleSources.Verifier(id, demande);

        lock (_verrou)
        {
            VerifierModifiable(id);
            VerifierNomLibre(source);

            _config.Update(reglages =>
                reglages with
                {
                    EmulatorSources = [.. reglages.EmulatorSources.Select(connue => Remplacer(connue, source))],
                }
            );

            // Les consoles ou les options de lancement ont pu changer.
            _dernieres.Remove(id);
            _version++;
        }

        return source;
    }

    static SourceEmulateur Remplacer(SourceEmulateur connue, SourceEmulateur nouvelle)
    {
        if (connue.Id == nouvelle.Id)
        {
            return nouvelle;
        }

        return connue;
    }

    public SourceEmulateur RemoveSource(string id)
    {
        SourceEmulateur source;

        Relire();

        lock (_verrou)
        {
            source = VerifierModifiable(id);

            if (_installes.Exists(installe => installe.Id == id))
            {
                throw new RefusException("Retirez d'abord cet émulateur du serveur.", 409);
            }

            _config.Update(reglages =>
                reglages with
                {
                    EmulatorSources = [.. reglages.EmulatorSources.Where(connue => connue.Id != id)],
                }
            );

            _travaux.Remove(id);
            _dernieres.Remove(id);
        }

        return source;
    }

    SourceEmulateur VerifierModifiable(string id)
    {
        var source = Trouver(id);

        if (!source.Custom)
        {
            throw new RefusException("Cette source est proposée d'origine : elle ne se modifie pas.");
        }

        if (_travaux.GetValueOrDefault(id)?.EnCours == true)
        {
            throw new RefusException("Un téléchargement est en cours.", 409);
        }

        return source;
    }

    void VerifierNomLibre(SourceEmulateur nouvelle)
    {
        var pris = Sources()
            .Exists(source =>
                source.Id != nouvelle.Id && source.Name.Equals(nouvelle.Name, StringComparison.CurrentCultureIgnoreCase)
            );

        if (pris)
        {
            throw new RefusException($"« {nouvelle.Name} » est déjà dans la liste.", 409);
        }
    }

    // ---------- versions ----------
    /// <summary>Numéro de la dernière version. Vide pour un lien direct dont le nom ne le dit pas.</summary>
    public async Task<string> CheckAsync(string id, CancellationToken annulation)
    {
        var version = await _sources.LatestAsync(Trouver(id), annulation);

        lock (_verrou)
        {
            _dernieres[id] = version.Version;
        }

        return version.Version;
    }

    // ---------- installation ----------
    /// <summary>Lance le téléchargement. La tâche renvoyée se termine avec lui, même en cas d'échec.</summary>
    public Task Install(string id)
    {
        var source = Trouver(id);
        var probleme = ChercherProbleme(Racine);
        var travail = new Travail { EnCours = true, Etape = "En attente", Arret = new CancellationTokenSource() };

        if (probleme is not null)
        {
            throw new RefusException(probleme, 409);
        }

        lock (_verrou)
        {
            if (_travaux.GetValueOrDefault(id)?.EnCours == true)
            {
                throw new RefusException("Un téléchargement est déjà en cours.", 409);
            }

            _travaux[id] = travail;
        }

        return Task.Run(() => SuivreInstallationAsync(source, travail));
    }

    async Task SuivreInstallationAsync(SourceEmulateur source, Travail travail)
    {
        string? erreur = null;

        try
        {
            await _tour.WaitAsync(travail.Arret!.Token);

            try
            {
                await InstallerAsync(source, travail, travail.Arret.Token);
            }
            finally
            {
                _tour.Release();
            }
        }
        catch (OperationCanceledException)
        {
            erreur = "Téléchargement interrompu.";
        }
        catch (RefusException refus)
        {
            erreur = refus.Message;
        }
        catch (Exception echec) when (echec is IOException or UnauthorizedAccessException)
        {
            erreur = "Un fichier n'a pas pu être écrit : il est peut-être ouvert, ou protégé. Réessayez dans un instant.";
            _journal.LogWarning(echec, "Installation de {Emulateur}", source.Name);
        }
        catch (Exception echec)
        {
            erreur = "L'installation a échoué. Le détail est dans le journal du serveur.";
            _journal.LogError(echec, "Installation de {Emulateur}", source.Name);
        }

        lock (_verrou)
        {
            travail.EnCours = false;
            travail.Etape = "";
            travail.Erreur = erreur;
        }
    }

    void Noter(Travail travail, string etape, int pourcentage = 0)
    {
        lock (_verrou)
        {
            travail.Etape = etape;
            travail.Pourcentage = pourcentage;
        }
    }

    async Task InstallerAsync(SourceEmulateur source, Travail travail, CancellationToken annulation)
    {
        var dossierTravail = Path.Combine(_dossierTravail, source.Id);
        var paquet = Path.Combine(dossierTravail, "paquet");
        var extraits = Path.Combine(dossierTravail, "contenu");
        var racine = Racine;
        VersionDisponible version;
        string sha;
        List<string> fichiers;
        FicheEmulateur fiche;

        Noter(travail, "Recherche de la dernière version");
        version = await _sources.LatestAsync(source, annulation);

        lock (_verrou)
        {
            _dernieres[source.Id] = version.Version;
        }

        if (version.Taille > MaxTelechargement)
        {
            throw new RefusException("Ce paquet est anormalement gros : téléchargement refusé.");
        }

        VerifierPlace(_dossierTravail, version.Taille);

        try
        {
            Directory.CreateDirectory(extraits);
            sha = await TelechargerAsync(source, version, paquet, travail, annulation);

            Noter(travail, "Ouverture du paquet");
            fichiers = OuvreurPaquet.Extraire(paquet, extraits, annulation);
            VerifierPlace(racine, fichiers.Sum(chemin => new FileInfo(Path.Combine(extraits, chemin)).Length));

            fiche = new FicheEmulateur
            {
                Id = source.Id,
                Name = source.Name,
                Program = OuvreurPaquet.TrouverProgramme(extraits, fichiers, source.Program),
                Version = version.Version,
                Size = fichiers.Sum(chemin => new FileInfo(Path.Combine(extraits, chemin)).Length),
                Sha256 = sha,
                Verified = version.Sha != "",
                Date = DateTimeOffset.UtcNow,
                Files = fichiers,
            };

            annulation.ThrowIfCancellationRequested();
            Noter(travail, "Rangement dans le dossier des émulateurs");
            DossierEmulateurs.Poser(extraits, DossierDe(racine, source), fiche);
            _journal.LogInformation("{Emulateur} {Version} téléchargé", source.Name, version.Version);
        }
        finally
        {
            EffacerTravail(dossierTravail);
            Relire();
        }
    }

    /// <summary>Dossier déjà réservé à cet émulateur, ou un nouveau.</summary>
    static string DossierDe(string racine, SourceEmulateur source)
    {
        foreach (var (dossier, fiche) in DossierEmulateurs.Lire(racine))
        {
            if (fiche.Id == source.Id)
            {
                return dossier;
            }
        }

        return DossierEmulateurs.ChoisirDossier(racine, source.Id, source.Name);
    }

    static void VerifierPlace(string dossier, long taille)
    {
        if (ServiceSauvegardes.Free(dossier) < taille + Marge)
        {
            throw new RefusException("Le disque du serveur est presque plein.", 507);
        }
    }

    /// <summary>Télécharge le paquet, le compare à l'empreinte publiée s'il y en a une, et renvoie la sienne.</summary>
    async Task<string> TelechargerAsync(
        SourceEmulateur source,
        VersionDisponible version,
        string destination,
        Travail travail,
        CancellationToken annulation
    )
    {
        var etape = $"Téléchargement de {source.Name} {version.Version}".TrimEnd();
        string calculee;
        long recu;

        using var empreinte = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        await using (var sortie = File.Create(destination))
        {
            await _sources.ReadAsync(
                version,
                MaxTelechargement,
                async (octets, termine) =>
                {
                    await sortie.WriteAsync(octets, annulation);
                    empreinte.AppendData(octets.Span);
                    NoterAvancement(travail, etape, termine, version.Taille);
                },
                annulation
            );

            recu = sortie.Length;
        }

        calculee = Convert.ToHexStringLower(empreinte.GetHashAndReset());

        if (version.Taille > 0 && recu != version.Taille)
        {
            throw new RefusException("Le téléchargement est incomplet. Réessayez.");
        }

        if (version.Sha != "" && calculee != version.Sha)
        {
            throw new RefusException(
                $"L'empreinte de {version.NomFichier} ne correspond pas : le fichier a été rejeté."
            );
        }

        return calculee;
    }

    void NoterAvancement(Travail travail, string etape, long termine, long taille)
    {
        if (taille > 0)
        {
            Noter(travail, etape, (int)(termine * 100 / taille));
        }
        else
        {
            Noter(travail, $"{etape} ({termine / OctetsParMo:0} Mo)");
        }
    }

    static void EffacerTravail(string dossier)
    {
        try
        {
            if (Directory.Exists(dossier))
            {
                Directory.Delete(dossier, true);
            }
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            // Nouvel essai au prochain démarrage.
        }
    }

    public void Cancel(string id)
    {
        Trouver(id);

        lock (_verrou)
        {
            _travaux.GetValueOrDefault(id)?.Arret?.Cancel();
        }
    }

    /// <summary>Vrai s'il ne reste rien ; faux si des fichiers de l'utilisateur gardent leur dossier.</summary>
    public async Task<bool> RemoveAsync(string id, CancellationToken annulation)
    {
        Trouver(id);

        lock (_verrou)
        {
            if (_travaux.GetValueOrDefault(id)?.EnCours == true)
            {
                throw new RefusException("Un téléchargement est en cours.", 409);
            }
        }

        await _tour.WaitAsync(annulation);

        try
        {
            foreach (var (dossier, fiche) in DossierEmulateurs.Lire(Racine))
            {
                if (fiche.Id == id)
                {
                    return DossierEmulateurs.Retirer(dossier, fiche);
                }
            }

            return true;
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            throw new RefusException(
                "Un fichier de cet émulateur n'a pas pu être effacé : il est peut-être ouvert, ou protégé.",
                409
            );
        }
        finally
        {
            _tour.Release();
            Relire();
        }
    }

    public void Dispose()
    {
        lock (_verrou)
        {
            foreach (var travail in _travaux.Values)
            {
                travail.Arret?.Cancel();
            }
        }

        _sources.Dispose();
    }
}
