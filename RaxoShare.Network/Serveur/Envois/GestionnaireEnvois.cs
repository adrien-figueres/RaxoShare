using System.Text.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Envois du backoffice vers les PC. Le serveur ne pousse rien : chaque launcher vient chercher ce qui lui est destiné,
/// si bien qu'un PC éteint le reçoit à sa prochaine connexion.
/// </summary>
public sealed partial class GestionnaireEnvois
{
    const string NomFiche = "envoi.json";
    const int MaxEnvois = 200;
    const int MaxTitre = 80;
    const int MaxDescription = 500;
    const int MaxErreur = 300;

    readonly string _racine;
    readonly DepotMembres _membres;
    readonly Lock _verrou = new();
    readonly Dictionary<string, EnvoiEnregistre> _envois = [];

    public GestionnaireEnvois(string donnees, DepotMembres membres)
    {
        _racine = Path.Combine(donnees, "envois");
        _membres = membres;
        Charger();
    }

    void Charger()
    {
        if (!Directory.Exists(_racine))
        {
            return;
        }

        foreach (var dossier in Directory.EnumerateDirectories(_racine))
        {
            var fiche = Path.Combine(dossier, NomFiche);

            if (!File.Exists(fiche))
            {
                continue;
            }

            try
            {
                var envoi = JsonSerializer.Deserialize<EnvoiEnregistre>(File.ReadAllText(fiche));

                if (envoi is not null && envoi.Id == Path.GetFileName(dossier))
                {
                    // La lecture JSON ne garde pas la comparaison sans majuscules.
                    envoi.Files = new(envoi.Files, StringComparer.OrdinalIgnoreCase);
                    _envois[envoi.Id] = envoi;
                }
            }
            catch (JsonException)
            {
                // Fiche abîmée : cet envoi est ignoré, les autres restent.
            }
        }
    }

    // ---------- backoffice ----------
    public List<EnvoiAdministre> List()
    {
        var machines = _membres.Machines();

        lock (_verrou)
        {
            return _envois
                .Values.OrderByDescending(envoi => envoi.Created)
                .Select(envoi => Decrire(envoi, machines, avecFichiers: false))
                .ToList();
        }
    }

    public EnvoiAdministre Get(string id)
    {
        var machines = _membres.Machines();

        lock (_verrou)
        {
            return Decrire(Trouver(id), machines, avecFichiers: true);
        }
    }

    public string Create(ModificationEnvoi modification)
    {
        var envoi = new EnvoiEnregistre { Id = Guid.NewGuid().ToString("n"), Created = DateTimeOffset.UtcNow };

        if (!TypesEnvoi.All.Contains(modification.Kind))
        {
            throw new RefusException("Choisissez ce que vous voulez envoyer.");
        }

        envoi.Kind = modification.Kind;

        lock (_verrou)
        {
            if (_envois.Count >= MaxEnvois)
            {
                throw new RefusException($"{MaxEnvois} envois au maximum. Supprimez-en d'anciens.");
            }

            Appliquer(envoi, modification);
            _envois[envoi.Id] = envoi;
            Enregistrer(envoi);
        }

        return envoi.Id;
    }

    /// <summary>Modifie un envoi. Il redevient un brouillon : rien ne change sur les PC avant le prochain envoi.</summary>
    public void Edit(string id, ModificationEnvoi modification)
    {
        lock (_verrou)
        {
            var envoi = Trouver(id);
            Appliquer(envoi, modification);
            envoi.Published = false;
            Enregistrer(envoi);
        }
    }

    static void Appliquer(EnvoiEnregistre envoi, ModificationEnvoi modification)
    {
        var titre = (modification.Title ?? "").ReplaceLineEndings(" ").Trim();
        var description = (modification.Description ?? "").Trim();
        var destination = modification.Destination ?? DestinationsEnvoi.Documents;

        if (titre == "" || titre.Length > MaxTitre)
        {
            throw new RefusException($"Donnez un nom à cet envoi ({MaxTitre} caractères au maximum).");
        }

        if (description.Length > MaxDescription)
        {
            throw new RefusException($"Le message est trop long ({MaxDescription} caractères au maximum).");
        }

        if (!DestinationsEnvoi.All.Contains(destination))
        {
            throw new RefusException("Répertoire de destination inconnu.");
        }

        if (modification.Users is { Count: 0 })
        {
            throw new RefusException("Choisissez au moins une personne.");
        }

        if (envoi.Kind == TypesEnvoi.Settings)
        {
            VerifierReglages(modification.Settings);
            envoi.Settings = modification.Settings;
        }

        // Une fois les fichiers posés sur les PC, ils ne changent plus de répertoire.
        if (envoi.Version == 0)
        {
            envoi.Destination = destination;
        }

        envoi.Program = null;

        if (envoi.Kind == TypesEnvoi.Software && !string.IsNullOrEmpty(modification.Program))
        {
            envoi.Program = modification.Program;
        }

        envoi.Title = titre;
        envoi.Description = description;
        envoi.Replace = modification.Replace;
        envoi.Users = modification.Users?.Distinct().ToList();
    }

    static void VerifierReglages(ReglagesEnvoi? reglages)
    {
        if (reglages is null || reglages.IsEmpty())
        {
            throw new RefusException("Choisissez au moins un réglage.");
        }

        if (reglages.Theme is not null && !ThemesDisponibles.All.Contains(reglages.Theme))
        {
            throw new RefusException("Thème inconnu.");
        }
    }

    /// <summary>Distribue l'envoi, ou sa nouvelle version, à tous les PC visés.</summary>
    public EnvoiAdministre Send(string id)
    {
        var machines = _membres.Machines();
        EnvoiAdministre resultat;

        lock (_verrou)
        {
            var envoi = Trouver(id);
            VerifierComplet(envoi);

            envoi.Version++;
            envoi.Published = true;
            envoi.Sent = DateTimeOffset.UtcNow;
            Enregistrer(envoi);
            EffacerContenusInutiles(envoi);
            resultat = Decrire(envoi, machines, avecFichiers: false);
        }

        _membres.AnnounceDeployments(resultat.Devices.Select(suivi => suivi.DeviceId));
        return resultat;
    }

    void VerifierComplet(EnvoiEnregistre envoi)
    {
        if (_receptions.GetValueOrDefault(envoi.Id) > 0)
        {
            throw new RefusException("Des fichiers sont encore en cours d'envoi au serveur.", 409);
        }

        if (envoi.Kind == TypesEnvoi.Settings)
        {
            VerifierReglages(envoi.Settings);
            return;
        }

        if (envoi.Files.Count == 0)
        {
            throw new RefusException("Ajoutez d'abord des fichiers.");
        }

        if (envoi.Program is not null && (!envoi.Files.ContainsKey(envoi.Program) || !EstProgramme(envoi.Program)))
        {
            throw new RefusException("Le programme à lancer ne fait pas partie des fichiers. Choisissez-en un autre.");
        }
    }

    /// <summary>Arrête la distribution. Les PC déjà servis gardent ce qu'ils ont reçu.</summary>
    public void Pause(string id)
    {
        lock (_verrou)
        {
            var envoi = Trouver(id);
            envoi.Published = false;
            Enregistrer(envoi);
        }
    }

    public string Remove(string id)
    {
        lock (_verrou)
        {
            var envoi = Trouver(id);
            _envois.Remove(id);
            _ecritures.Remove(id);

            try
            {
                // La fiche d'abord : si un fichier résiste, l'envoi ne revient pas au prochain démarrage.
                File.Delete(Path.Combine(DossierDe(id), NomFiche));
                Directory.Delete(DossierDe(id), true);
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
            {
                // Un PC télécharge encore un fichier : le dossier restant est sans effet.
            }

            return envoi.Title;
        }
    }

    // ---------- launchers ----------
    /// <summary>Envois destinés à ce PC, avec le dernier état qu'il a annoncé.</summary>
    public List<EnvoiRecu> For(SessionCompte session)
    {
        var recus = new List<EnvoiRecu>();

        lock (_verrou)
        {
            foreach (var envoi in _envois.Values.OrderBy(envoiCourant => envoiCourant.Sent))
            {
                if (!EstDestine(envoi, session))
                {
                    continue;
                }

                recus.Add(
                    new(
                        envoi.Id,
                        envoi.Version,
                        envoi.Title,
                        envoi.Description,
                        envoi.Kind,
                        envoi.Destination,
                        envoi.Program,
                        envoi.Replace,
                        envoi.Settings,
                        envoi.Files.Values.ToList(),
                        EtatPour(envoi, session.DeviceId!)
                    )
                );
            }
        }

        return recus;
    }

    static bool EstDestine(EnvoiEnregistre envoi, SessionCompte session)
    {
        return envoi.Published
            && session.DeviceId is not null
            && session.UserId is not null
            && envoi.Targets(session.UserId);
    }

    /// <summary>Contenu d'un fichier, ou null si ce PC n'y a pas droit.</summary>
    public string? FindContent(SessionCompte session, string id, string empreinte)
    {
        lock (_verrou)
        {
            var envoi = _envois.GetValueOrDefault(id);

            if (envoi is null || !EstDestine(envoi, session))
            {
                return null;
            }

            // L'empreinte demandée est comparée à la liste : elle ne sert jamais de chemin libre.
            if (!envoi.Files.Values.Any(fichier => fichier.Sha256 == empreinte))
            {
                return null;
            }

            return CheminContenu(id, empreinte);
        }
    }

    public void Report(SessionCompte session, string id, CompteRenduEnvoi compteRendu)
    {
        var erreur = compteRendu.Error;

        if (!EtatsEnvoi.Reported.Contains(compteRendu.State))
        {
            throw new RefusException("État inconnu.");
        }

        if (erreur?.Length > MaxErreur)
        {
            erreur = erreur[..MaxErreur];
        }

        lock (_verrou)
        {
            var envoi = _envois.GetValueOrDefault(id);

            // Remplacé ou retiré pendant que le PC travaillait : sa réponse ne concerne plus rien.
            if (envoi is null || !EstDestine(envoi, session) || envoi.Version != compteRendu.Version)
            {
                return;
            }

            envoi.Answers[session.DeviceId!] = new(
                compteRendu.Version,
                compteRendu.State,
                erreur,
                DateTimeOffset.UtcNow
            );

            Enregistrer(envoi);
        }
    }

    // ---------- outils ----------
    EnvoiEnregistre Trouver(string id)
    {
        return _envois.GetValueOrDefault(id) ?? throw new RefusException("Envoi inconnu.", 404);
    }

    static string EtatPour(EnvoiEnregistre envoi, string idAppareil)
    {
        var reponse = envoi.Answers.GetValueOrDefault(idAppareil);

        if (reponse is null || reponse.Version != envoi.Version)
        {
            return EtatsEnvoi.Pending;
        }

        return reponse.State;
    }

    static bool EstProgramme(string chemin)
    {
        return chemin.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    static EnvoiAdministre Decrire(EnvoiEnregistre envoi, List<MachineConnue> machines, bool avecFichiers)
    {
        var suivis = new List<SuiviEnvoi>();
        var fichiers = new List<FichierEnvoi>();

        if (envoi.Version > 0)
        {
            foreach (var machine in machines)
            {
                if (envoi.Targets(machine.UserId))
                {
                    suivis.Add(Suivre(envoi, machine));
                }
            }
        }

        if (avecFichiers)
        {
            fichiers.AddRange(envoi.Files.Values.OrderBy(fichier => fichier.Path));
        }

        return new(
            envoi.Id,
            envoi.Title,
            envoi.Description,
            envoi.Kind,
            envoi.Destination,
            envoi.Program,
            envoi.Replace,
            envoi.Settings,
            envoi.Users,
            envoi.Published,
            envoi.Version,
            envoi.Sent,
            envoi.Files.Count,
            envoi.Files.Values.Sum(fichier => fichier.Size),
            envoi.Files.Keys.Where(EstProgramme).Order().ToList(),
            fichiers,
            suivis
        );
    }

    static SuiviEnvoi Suivre(EnvoiEnregistre envoi, MachineConnue machine)
    {
        var etat = EtatPour(envoi, machine.Id);
        string? erreur = null;
        DateTimeOffset? date = null;

        if (etat != EtatsEnvoi.Pending)
        {
            erreur = envoi.Answers[machine.Id].Error;
            date = envoi.Answers[machine.Id].Date;
        }

        return new(machine.Id, machine.Name, machine.UserName, machine.Online, machine.LastSeen, etat, erreur, date);
    }

    string DossierDe(string id)
    {
        return Path.Combine(_racine, id);
    }

    void Enregistrer(EnvoiEnregistre envoi)
    {
        var fiche = Path.Combine(DossierDe(envoi.Id), NomFiche);

        Directory.CreateDirectory(DossierDe(envoi.Id));
        File.WriteAllText(fiche + ".tmp", JsonSerializer.Serialize(envoi));
        File.Move(fiche + ".tmp", fiche, true);
        _ecritures[envoi.Id] = DateTime.UtcNow;
    }
}
