using System.Security.Cryptography;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Rôles, modération, backoffice et journal. Chaque méthode vérifie elle-même les droits de la personne connectée.
/// </summary>
public sealed partial class DepotMembres
{
    const int MaxJournal = 500;
    const int HeuresModerateur = 24;
    const int MaxHeures = 24 * 365;

    Compte ExigerRole(SessionCompte session, string minimum)
    {
        if (Trouver(session.UserId) is { } membre && Roles.AtLeast(membre.Role, minimum))
        {
            return membre;
        }

        throw new RefusException($"Réservé au rôle {Roles.Name(minimum)} ou plus élevé.", 403);
    }

    /// <summary>Personne n'agit sur son propre compte : il reste donc toujours au moins un fondateur.</summary>
    static bool PeutGerer(Compte acteur, Compte cible) => acteur != cible && Roles.CanActOn(acteur.Role, cible.Role);

    Compte Cible(Compte acteur, string id)
    {
        var membre = Trouver(id) ?? throw new RefusException("Compte inconnu.", 404);

        if (acteur == membre)
        {
            throw new RefusException("Vous ne pouvez pas faire cela sur votre propre compte.", 403);
        }

        if (!PeutGerer(acteur, membre))
        {
            throw new RefusException(
                $"Votre rôle ne permet pas d'agir sur ce compte ({RoleDe(membre).Name}).",
                403
            );
        }

        return membre;
    }

    void Journaliser(Compte acteur, string texte)
    {
        _comptes.Log.Insert(0, new(Maintenant, acteur.Name, texte));

        if (_comptes.Log.Count > MaxJournal)
        {
            _comptes.Log.RemoveRange(MaxJournal, _comptes.Log.Count - MaxJournal);
        }

        _comptes.Save();
    }

    // ---------- suspension ----------
    static bool EstSuspendu(Compte? membre) => membre?.SuspendedUntil > Maintenant;

    static string MessageDeSuspension(Compte membre)
    {
        // Durée plutôt qu'heure : le serveur ne connaît pas le fuseau horaire de l'utilisateur.
        if (membre.SuspendedUntil == DateTimeOffset.MaxValue)
        {
            return "Votre compte est suspendu. Contactez un administrateur du serveur.";
        }

        var heures = (int)Math.Ceiling((membre.SuspendedUntil!.Value - Maintenant).TotalHours);
        return $"Votre compte est suspendu, encore {(heures <= 48 ? $"{heures} h" : $"{(heures + 23) / 24} jours")}.";
    }

    /// <summary>Message à afficher si le compte de cette session est suspendu, sinon null.</summary>
    public string? Suspension(SessionCompte session)
    {
        lock (_verrou)
        {
            return Trouver(session.UserId) is { } membre && EstSuspendu(membre) ? MessageDeSuspension(membre) : null;
        }
    }

    public void Suspend(SessionCompte session, string id, int? heures)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Moderator);
            var membre = Cible(acteur, id);

            if (heures is < 1 or > MaxHeures)
            {
                throw new RefusException("Durée de suspension incorrecte.");
            }

            var jusqua = heures is { } heuresCourantes ? Maintenant.AddHours(heuresCourantes) : DateTimeOffset.MaxValue;

            if (!Roles.AtLeast(acteur.Role, Roles.Admin))
            {
                if (heures is null or > HeuresModerateur)
                {
                    throw new RefusException(
                        $"Un modérateur peut suspendre un compte {HeuresModerateur} h au maximum.",
                        403
                    );
                }

                if (membre.SuspendedUntil > jusqua)
                {
                    throw new RefusException("Ce compte est déjà suspendu plus longtemps.", 409);
                }
            }

            membre.SuspendedUntil = jusqua;

            // Les navigateurs sont déconnectés ; les machines restent associées au compte et reprendront à la fin.
            foreach (
                var sessionCourante in _comptes
                    .Sessions.Where(sessionVoulue => sessionVoulue.UserId == id && sessionVoulue.DeviceId is null)
                    .ToList()
            )
            {
                Deposer(sessionCourante);
            }

            foreach (var appareil in _comptes.Devices.Where(appareilCourant => appareilCourant.UserId == id))
            {
                Reveiller(appareil.Id);
            }

            string duree;

            if (heures is null)
            {
                duree = "sans date de fin";
            }
            else if (heures <= 48)
            {
                duree = $"{heures} h";
            }
            else
            {
                duree = $"{heures / 24} jours";
            }

            Journaliser(acteur, $"a suspendu {membre.Name} ({duree})");
        }
    }

    public void Unsuspend(SessionCompte session, string id)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Admin);
            var membre = Cible(acteur, id);

            if (!EstSuspendu(membre))
            {
                return;
            }

            membre.SuspendedUntil = null;
            Journaliser(acteur, $"a levé la suspension de {membre.Name}");
        }
    }

    // ---------- modération ----------
    public void ModerateCapture(SessionCompte session, string id, string media)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Moderator);
            var membre = Cible(acteur, id);
            RetirerCapture(membre, media);
            Journaliser(acteur, $"a retiré une capture de {membre.Name}");
        }
    }

    public void ModerateProfile(SessionCompte session, string id, string partie)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Moderator);
            var membre = Cible(acteur, id);
            var avant = membre.Name;
            string quoi;

            switch (partie)
            {
                case PartiesProfil.Name:
                    membre.Name = $"Membre {RandomNumberGenerator.GetInt32(1000, 10000)}";
                    quoi = $"le nom (remplacé par {membre.Name})";
                    break;
                case PartiesProfil.Avatar:
                    SupprimerMedia(membre.Avatar);
                    membre.Avatar = null;
                    quoi = "la photo";
                    break;
                case PartiesProfil.Banner:
                    SupprimerMedia(membre.Banner);
                    membre.Banner = null;
                    quoi = "la bannière";
                    break;
                case PartiesProfil.Bio:
                    membre.Bio = "";
                    quoi = "la présentation";
                    break;
                case PartiesProfil.Showcases:
                    membre.Showcases = [];
                    quoi = "les vitrines";
                    break;
                default:
                    throw new RefusException("Élément inconnu.", 404);
            }

            Journaliser(acteur, $"a retiré {quoi} de {avant}");
        }
    }

    // ---------- backoffice ----------
    public InfosAdministration Admin(SessionCompte session)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Admin);

            return new(
                _comptes.Invite,
                _comptes.AllowGuests,
                _comptes.GuestsCanInstall,
                acteur.Role == Roles.Founder,
                [.. Roles.All.Where(role => Roles.CanActOn(acteur.Role, role))],
                [
                    .. _comptes
                        .Users
                        .OrderByDescending(membre => Roles.Rank(membre.Role))
                        .ThenBy(membre => membre.Name)
                        .Select(membre => new CompteAdministre(
                            membre.Id,
                            membre.Login,
                            membre.Name,
                            membre.Color,
                            membre.Avatar,
                            membre.Role,
                            membre.Created,
                            membre.Visible && MembreEnLigne(membre),
                            _comptes.Devices.Count(appareil => appareil.UserId == membre.Id),
                            membre.Captures.Count,
                            EstSuspendu(membre) ? membre.SuspendedUntil : null,
                            PeutGerer(acteur, membre),
                            Insigne(membre),
                            RoleDe(membre).Id
                        )),
                ],
                TousLesRoles()
            );
        }
    }

    public List<EntreeJournal> AdminLog(SessionCompte session)
    {
        lock (_verrou)
        {
            ExigerRole(session, Roles.Admin);
            return [.. _comptes.Log];
        }
    }

    public void SetAdmin(SessionCompte session, ReglagesAdministration reglages)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Founder);
            _comptes.AllowGuests = reglages.AllowGuests;
            _comptes.GuestsCanInstall = reglages.GuestsCanInstall;

            string accueilInvites;

            if (!reglages.AllowGuests)
            {
                accueilInvites = "refusés";
            }
            else if (reglages.GuestsCanInstall)
            {
                accueilInvites = "acceptés, avec installation";
            }
            else
            {
                accueilInvites = "acceptés, sans installation";
            }

            Journaliser(acteur, $"a réglé les invités : {accueilInvites}");
        }
    }

    public void RenewInvite(SessionCompte session)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Admin);
            _comptes.Invite = NouveauCode();
            Journaliser(acteur, "a changé le code d'invitation");
        }
    }

    public void SetRole(SessionCompte session, string id, string role)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Admin);
            var membre = Cible(acteur, id);

            var voulu = RoleDe(role) ?? throw new RefusException("Rôle inconnu.");

            if (!Roles.CanActOn(acteur.Role, voulu.Level))
            {
                throw new RefusException(
                    $"Votre rôle ne permet pas de donner le rôle {voulu.Name}.",
                    403
                );
            }

            var ancien = RoleDe(membre);

            if (ancien.Id == voulu.Id)
            {
                return;
            }

            membre.Role = voulu.Level;
            membre.CustomRole = voulu.System ? null : voulu.Id;
            Journaliser(acteur, $"a changé le rôle de {membre.Name} : {ancien.Name} → {voulu.Name}");
        }
    }

    public void RemoveUser(SessionCompte session, string id)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Admin);
            var membre = Cible(acteur, id);

            foreach (
                var sessionCourante in _comptes.Sessions.Where(sessionVoulue => sessionVoulue.UserId == id).ToList()
            )
            {
                Deposer(sessionCourante);
            }

            foreach (
                var media in membre
                    .Captures
                    .Select(capture => capture.Media)
                    .Append(membre.Avatar)
                    .Append(membre.Banner)
            )
            {
                SupprimerMedia(media);
            }

            _comptes.Users.Remove(membre);
            OublierUtilisateur(id);
            Journaliser(acteur, $"a supprimé le compte de {membre.Name} ({membre.Login})");
        }
    }
}
