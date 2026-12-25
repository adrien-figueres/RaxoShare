using System.Security.Cryptography;
using System.Text;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Comptes, invités, sessions et machines. Les mots de passe et jetons ne sont gardés que sous forme d'empreintes.
/// </summary>
public sealed partial class DepotMembres
{
    const int Iterations = 210_000;

    static readonly TimeSpan DelaiEnLigne = TimeSpan.FromSeconds(45);
    static readonly TimeSpan DureeSessionWeb = TimeSpan.FromDays(30);
    static readonly TimeSpan DureeSessionInvite = TimeSpan.FromDays(1);
    static readonly TimeSpan DureeAppareilInvite = TimeSpan.FromDays(90);

    readonly Lock _verrou = new();
    readonly string _fichierCommunaute;
    BaseComptes _comptes;
    public ConfigurationServeur Config { get; }
    readonly Dictionary<string, TaskCompletionSource> _reveil = [];

    /// <summary>Code affiché dans les journaux du serveur, exigé pour créer le compte du fondateur.</summary>
    public string SetupCode { get; } = NouveauCode();

    public DepotMembres(string dossierDonnees, ConfigurationServeur? config = null)
    {
        Directory.CreateDirectory(dossierDonnees);
        Config = config ?? new(dossierDonnees);

        // Un disque débranché ne doit pas empêcher le serveur de démarrer : le backoffice le signale.
        foreach (var dossier in new[] { DossierCaptures, DossierPhotos, Config.Place(Emplacements.Backups) })
        {
            try
            {
                Directory.CreateDirectory(dossier);
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException) { }
        }

        _fichierCommunaute = Path.Combine(dossierDonnees, "communaute.json");
        _communaute = LireCommunaute(_fichierCommunaute);
        _comptes = BaseComptes.Load(Path.Combine(dossierDonnees, "raxoshare.json"));

        if (_comptes.Invite == "")
        {
            _comptes.Invite = NouveauCode();
            _comptes.Save();
        }
    }

    static string NouveauCode() => Convert.ToHexString(RandomNumberGenerator.GetBytes(5));

    static DateTimeOffset Maintenant => DateTimeOffset.UtcNow;

    static string Couper(string? texte, int maximum) =>
        (texte ?? "").Trim() is var coupe && coupe.Length > maximum ? coupe[..maximum] : (texte ?? "").Trim();

    static byte[] Deriver(string motDePasse, byte[] sel) =>
        Rfc2898DeriveBytes.Pbkdf2(motDePasse, sel, Iterations, HashAlgorithmName.SHA512, 32);

    static string HacherJeton(string jeton) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(jeton)));

    static bool SontIdentiques(string premier, string second) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(premier), Encoding.UTF8.GetBytes(second));

    static bool MemeCode(string? saisies, string code) =>
        SontIdentiques((saisies ?? "").Trim().ToUpperInvariant(), code);

    // ---------- comptes ----------
    public bool NeedsSetup
    {
        get
        {
            lock (_verrou)
            {
                return _comptes.Users.Count == 0;
            }
        }
    }

    public bool AllowGuests
    {
        get
        {
            lock (_verrou)
            {
                return _comptes.AllowGuests && _comptes.Users.Count > 0;
            }
        }
    }

    Compte? Trouver(string? id) => id is null ? null : _comptes.Users.FirstOrDefault(membre => membre.Id == id);

    static void DefinirMotDePasse(Compte membre, string? motDePasse)
    {
        if ((motDePasse?.Length ?? 0) < 10)
        {
            throw new RefusException("Le mot de passe doit contenir au moins 10 caractères.");
        }

        var sel = RandomNumberGenerator.GetBytes(16);
        var empreinte = Deriver(motDePasse!, sel);
        membre.Salt = Convert.ToBase64String(sel);
        membre.Hash = Convert.ToBase64String(empreinte);
    }

    Compte Creer(string? connexion, string? nom, string? motDePasse, string role)
    {
        connexion = Couper(connexion, 30);

        if (connexion == "")
        {
            throw new RefusException("Indiquez un identifiant.");
        }

        if (_comptes.Users.Any(membre => membre.Login.Equals(connexion, StringComparison.OrdinalIgnoreCase)))
        {
            throw new RefusException("Cet identifiant est déjà pris.");
        }

        var membreCourant = new Compte
        {
            Login = connexion,
            Name = Couper(nom, 30) is { Length: > 0 } nomCourant ? nomCourant : connexion,
            Role = role,
            Color = Palette.Colors[_comptes.Users.Count % Palette.Colors.Length],
        };

        DefinirMotDePasse(membreCourant, motDePasse);
        _comptes.Users.Add(membreCourant);
        return membreCourant;
    }

    public void Setup(DemandeInstallation demande)
    {
        lock (_verrou)
        {
            if (_comptes.Users.Count > 0)
            {
                throw new RefusException("Le compte existe déjà.");
            }

            if (!MemeCode(demande.Code, SetupCode))
            {
                throw new RefusException("Code d'installation incorrect.");
            }

            Creer(demande.User, null, demande.Password, Roles.Founder);
            _comptes.Save();
        }
    }

    public ReponseConnexion Register(DemandeInscription demande)
    {
        lock (_verrou)
        {
            if (_comptes.Users.Count == 0 || !MemeCode(demande.Invite, _comptes.Invite))
            {
                throw new RefusException("Code d'invitation incorrect.");
            }

            return Ouvrir(Creer(demande.User, demande.Name, demande.Password, Roles.Member), demande.DeviceName);
        }
    }

    static bool Verifier(Compte? membre, string? motDePasse)
    {
        // Calcul fait même si l'identifiant est inconnu, pour ne pas le révéler par le temps de réponse.
        var empreinte = Convert.ToBase64String(
            Deriver(motDePasse ?? "", membre is null ? new byte[16] : Convert.FromBase64String(membre.Salt))
        );

        return membre is not null && SontIdentiques(empreinte, membre.Hash);
    }

    public ReponseConnexion? Login(DemandeConnexion demande)
    {
        Compte? membre;

        lock (_verrou)
        {
            membre = _comptes.Users.FirstOrDefault(membreCourant =>
                membreCourant.Login.Equals(demande.User?.Trim(), StringComparison.OrdinalIgnoreCase)
            );
        }

        if (!Verifier(membre, demande.Password))
        {
            return null;
        }

        lock (_verrou)
        {
            if (EstSuspendu(membre))
            {
                throw new RefusException(MessageDeSuspension(membre!), 403);
            }

            return Ouvrir(membre, demande.DeviceName);
        }
    }

    public ReponseConnexion Guest(DemandeInvite demande)
    {
        lock (_verrou)
        {
            if (!_comptes.AllowGuests || _comptes.Users.Count == 0)
            {
                throw new RefusException("Les invités ne sont pas acceptés sur ce serveur.", 403);
            }

            return Ouvrir(null, demande.DeviceName);
        }
    }

    ReponseConnexion Ouvrir(Compte? utilisateur, string? nomAppareil)
    {
        var jeton = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var nom = Couper(nomAppareil, 40);
        Appareil? appareil;

        if (nom == "")
        {
            appareil = null;
        }
        else
        {
            appareil = new Appareil
            {
                Id = Guid.NewGuid().ToString("n"),
                Name = nom,
                UserId = utilisateur?.Id,
                LastSeen = Maintenant,
            };
        }

        if (appareil is not null)
        {
            _comptes.Devices.Add(appareil);
        }

        foreach (var ancien in _comptes.Sessions.Where(session => session.Expires < Maintenant).ToList())
        {
            Deposer(ancien);
        }

        DateTimeOffset? expiration;

        if (appareil is not null)
        {
            if (utilisateur is null)
            {
                expiration = Maintenant + DureeAppareilInvite;
            }
            else
            {
                expiration = null;
            }
        }
        else
        {
            expiration = Maintenant + (utilisateur is null ? DureeSessionInvite : DureeSessionWeb);
        }

        _comptes.Sessions.Add(
            new()
            {
                Hash = HacherJeton(jeton),
                DeviceId = appareil?.Id,
                UserId = utilisateur?.Id,
                LastSeen = Maintenant,
                GuestName = utilisateur is null ? $"Invité {RandomNumberGenerator.GetInt32(1000, 10000)}" : null,
                Expires = expiration,
            }
        );

        _comptes.Save();
        return new(jeton, appareil?.Id);
    }

    void Deposer(SessionCompte session)
    {
        _comptes.Sessions.Remove(session);

        if (session.DeviceId is null)
        {
            return;
        }

        _comptes.Devices.RemoveAll(appareil => appareil.Id == session.DeviceId);
        Reveiller(session.DeviceId);
    }

    public SessionCompte? Authenticate(string? jeton)
    {
        if (string.IsNullOrEmpty(jeton))
        {
            return null;
        }

        var empreinte = HacherJeton(jeton);

        lock (_verrou)
        {
            var session = _comptes.Sessions.FirstOrDefault(sessionCourante =>
                sessionCourante.Hash == empreinte
                && (sessionCourante.Expires is null || sessionCourante.Expires > Maintenant)
            );

            if (
                session is null
                || (session.UserId is null && !_comptes.AllowGuests)
            )
            {
                return null;
            }

            if (!EstSuspendu(Trouver(session.UserId)))
            {
                session.LastSeen = Maintenant;
            }

            return session;
        }
    }

    public void Logout(SessionCompte session)
    {
        lock (_verrou)
        {
            Deposer(session);
            _comptes.Save();
        }
    }

    /// <summary>Change l'identifiant de connexion. Les appareils déjà connectés le restent.</summary>
    public void ChangeLogin(SessionCompte session, DemandeIdentifiant demande)
    {
        Compte membre;

        lock (_verrou)
        {
            membre = Trouver(session.UserId) ?? throw new RefusException("Réservé aux comptes.", 403);
        }

        if (!Verifier(membre, demande.Password))
        {
            throw new RefusException("Mot de passe incorrect.");
        }

        lock (_verrou)
        {
            var connexion = Couper(demande.Login, 30);

            if (connexion == "")
            {
                throw new RefusException("Indiquez un identifiant.");
            }

            if (
                _comptes.Users.Any(membreCourant =>
                    membreCourant != membre && membreCourant.Login.Equals(connexion, StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                throw new RefusException("Cet identifiant est déjà pris.");
            }

            membre.Login = connexion;
            _comptes.Save();
        }
    }

    public void ChangePassword(SessionCompte session, DemandeMotDePasse demande)
    {
        Compte membre;

        lock (_verrou)
        {
            membre = Trouver(session.UserId) ?? throw new RefusException("Réservé aux comptes.", 403);
        }

        if (!Verifier(membre, demande.Current))
        {
            throw new RefusException("Mot de passe actuel incorrect.");
        }

        lock (_verrou)
        {
            DefinirMotDePasse(membre, demande.New);

            // Les autres navigateurs sont déconnectés ; les machines restent connectées et se révoquent une par une.
            _comptes.Sessions.RemoveAll(sessionCourante =>
                sessionCourante.UserId == membre.Id
                && sessionCourante.DeviceId is null
                && sessionCourante.Hash != session.Hash
            );

            _comptes.Save();
        }
    }

    // ---------- droits ----------
    public bool CanInstall(SessionCompte session)
    {
        lock (_verrou)
        {
            return session.UserId is not null || _comptes.GuestsCanInstall;
        }
    }

    public ProfilConnecte Me(SessionCompte session)
    {
        lock (_verrou)
        {
            if (Trouver(session.UserId) is { } membre)
            {
                int nonLus;

                if (Config.Current.Messages)
                {
                    nonLus = _communaute.Messages.Count(message => message.To == membre.Id && !message.Read);
                }
                else
                {
                    nonLus = 0;
                }

                return new(
                    membre.Id,
                    membre.Name,
                    false,
                    membre.Role,
                    true,
                    membre.Color,
                    membre.Avatar,
                    nonLus,
                    EstModerateur(membre) ? _communaute.Reports.Count : 0,
                    Config.Current.Forums,
                    Config.Current.Messages,
                    membre.Theme ?? ThemesDisponibles.Default,
                    Insigne(membre)
                );
            }

            return new(
                null,
                session.GuestName!,
                true,
                Roles.Guest,
                _comptes.GuestsCanInstall,
                Palette.Colors[^1],
                null,
                Forums: Config.Current.Forums
            );
        }
    }

    // ---------- machines ----------
    static bool EstEnLigne(Appareil appareil) => appareil.LastSeen > Maintenant - DelaiEnLigne;

    static bool Possede(SessionCompte session, Appareil appareil) =>
        session.UserId is null ? appareil.Id == session.DeviceId : appareil.UserId == session.UserId;

    Appareil AppareilDe(SessionCompte session, string id) =>
        _comptes.Devices.FirstOrDefault(appareil => appareil.Id == id && Possede(session, appareil))
        ?? throw new RefusException("Machine inconnue.", 404);

    public List<InfosAppareil> Devices(SessionCompte session)
    {
        lock (_verrou)
        {
            return
            [
                .. _comptes
                    .Devices.Where(appareil => Possede(session, appareil))
                    .Select(appareil => new InfosAppareil(
                        appareil.Id,
                        appareil.Name,
                        EstEnLigne(appareil),
                        appareil.LastSeen,
                        appareil.Id == session.DeviceId,
                        appareil.Pending.Count,
                        appareil.State
                    )),
            ];
        }
    }

    public void RemoveDevice(SessionCompte session, string id)
    {
        lock (_verrou)
        {
            var appareil = AppareilDe(session, id);
            _comptes.Devices.Remove(appareil);
            _comptes.Sessions.RemoveAll(sessionCourante => sessionCourante.DeviceId == id);
            _comptes.Save();
            Reveiller(id);
        }
    }

    public void Send(SessionCompte session, string idAppareil, DemandeCommande demande)
    {
        lock (_verrou)
        {
            var appareil = AppareilDe(session, idAppareil);

            if (demande.Kind == TypesCommande.Launch && !EstEnLigne(appareil))
            {
                throw new RefusException("Cette machine est hors ligne : impossible d'y lancer un jeu.", 409);
            }

            if (!appareil.Pending.Any(commande => commande.Kind == demande.Kind && commande.GameId == demande.GameId))
            {
                appareil.Pending.Add(new(Guid.NewGuid().ToString("n"), demande.Kind, demande.GameId, Maintenant));
            }

            _comptes.Save();
            Reveiller(idAppareil);
        }
    }

    void Reveiller(string id)
    {
        if (_reveil.Remove(id, out var signal))
        {
            signal.TrySetResult();
        }
    }

    /// <summary>Attend une commande (long polling). Elle reste en attente tant qu'elle n'est pas acquittée.</summary>
    public async Task<List<CommandeAppareil>> WaitCommands(
        string idAppareil,
        TimeSpan delai,
        CancellationToken annulation
    )
    {
        Task attente;

        lock (_verrou)
        {
            if (EnAttente(idAppareil) is { Count: > 0 } maintenant)
            {
                return maintenant;
            }

            if (!_reveil.TryGetValue(idAppareil, out var signal))
            {
                _reveil[idAppareil] = signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            attente = signal.Task;
        }

        await Task.WhenAny(attente, Task.Delay(delai, annulation));

        lock (_verrou)
        {
            return EnAttente(idAppareil);
        }
    }

    List<CommandeAppareil> EnAttente(string id)
    {
        if (_comptes.Devices.FirstOrDefault(appareil => appareil.Id == id) is not { } appareilCourant)
        {
            return [];
        }

        appareilCourant.LastSeen = Maintenant;

        // Un lancement ne doit pas se déclencher longtemps après le clic.
        appareilCourant.Pending.RemoveAll(commande =>
            commande.Kind == TypesCommande.Launch && commande.Created < Maintenant.AddMinutes(-1)
        );

        return [.. appareilCourant.Pending];
    }

    public void Ack(string idAppareil, List<string>? identifiants)
    {
        if (identifiants is null)
        {
            return;
        }

        lock (_verrou)
        {
            _comptes
                .Devices.FirstOrDefault(appareil => appareil.Id == idAppareil)
                ?.Pending.RemoveAll(commande => identifiants.Contains(commande.Id));

            _comptes.Save();
        }
    }

    public void Report(string idAppareil, EtatAppareil etat)
    {
        // Listes absentes : l'état est refusé, sinon il ferait échouer les suivants.
        if (etat.Installed is null || etat.Jobs is null)
        {
            throw new RefusException("État incomplet.");
        }

        lock (_verrou)
        {
            if (_comptes.Devices.FirstOrDefault(appareil => appareil.Id == idAppareil) is not { } appareilCourant)
            {
                return;
            }

            appareilCourant.LastSeen = Maintenant;
            var change =
                appareilCourant.State is null || !appareilCourant.State.Installed.SequenceEqual(etat.Installed);
            appareilCourant.State = etat;

            if (change)
            {
                _comptes.Save();
            }
        }
    }
}
