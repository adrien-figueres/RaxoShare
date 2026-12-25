using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Gestion directe des données depuis le backoffice : comptes, machines, temps de jeu, journal.</summary>
public sealed partial class DepotMembres
{
    const long MaxSecondes = 100_000L * 3600;

    /// <summary>Compte que la personne connectée peut modifier : le sien, ou un compte de rang inférieur.</summary>
    Compte CompteModifiable(Compte acteur, string id) => acteur.Id == id ? acteur : Cible(acteur, id);

    AppareilConnu Decrire(Compte acteur, Appareil appareil)
    {
        var proprietaire = Trouver(appareil.UserId);

        return new(
            appareil.Id,
            appareil.Name,
            proprietaire?.Id,
            proprietaire?.Name,
            EstEnLigne(appareil),
            appareil.LastSeen,
            proprietaire is null || proprietaire == acteur || PeutGerer(acteur, proprietaire)
        );
    }

    public ContenuBase Database(SessionCompte session)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Admin);

            return new(
                _comptes.Users.Count,
                TousLesRoles().Count,
                _comptes.Sessions.Count(courante => courante.Expires is null || courante.Expires > Maintenant),
                _comptes.Users.Sum(membre => membre.Captures.Count),
                _comptes.Users.Sum(membre => membre.Sessions.Count),
                _communaute.Forums.Count,
                _communaute.Topics.Count,
                _communaute.Topics.Sum(sujet => sujet.Posts.Count),
                _communaute.Messages.Count,
                _communaute.Reports.Count,
                _comptes.Log.Count,
                [
                    .. _comptes
                        .Devices.OrderByDescending(appareil => appareil.LastSeen)
                        .Select(appareil => Decrire(acteur, appareil)),
                ]
            );
        }
    }

    /// <summary>Vide une partie de la base : « messages » ou « log ».</summary>
    public void ClearDatabase(SessionCompte session, string partie)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Founder);

            switch (partie)
            {
                case "messages":
                    _communaute.Messages.Clear();
                    EnregistrerCommunaute();
                    Journaliser(acteur, "a supprimé tous les messages privés");
                    break;
                case "log":
                    _comptes.Log.Clear();
                    Journaliser(acteur, "a vidé le journal");
                    break;
                default:
                    throw new RefusException("Élément inconnu.", 404);
            }
        }
    }

    /// <summary>Déconnecte une machine : il faudra s'y identifier de nouveau.</summary>
    public void DisconnectDevice(SessionCompte session, string id)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Admin);
            var appareil = _comptes.Devices.FirstOrDefault(appareilCourant => appareilCourant.Id == id)
                ?? throw new RefusException("Machine inconnue.", 404);

            if (!Decrire(acteur, appareil).CanRemove)
            {
                throw new RefusException("Votre rôle ne permet pas d'agir sur cette machine.", 403);
            }

            _comptes.Devices.Remove(appareil);
            _comptes.Sessions.RemoveAll(sessionCourante => sessionCourante.DeviceId == id);
            Reveiller(id);

            Journaliser(
                acteur,
                $"a déconnecté la machine {appareil.Name} ({Trouver(appareil.UserId)?.Name ?? "invité"})"
            );
        }
    }

    public FicheCompte Account(SessionCompte session, string id)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Admin);
            var membre = CompteModifiable(acteur, id);
            var cache = !membre.ShowActivity && membre != acteur && acteur.Role != Roles.Founder;

            return new(
                membre.Id,
                membre.Login,
                membre.Name,
                membre.Bio,
                membre.Color,
                membre.Visible,
                membre.ShowActivity,
                membre == acteur,
                [
                    .. _comptes
                        .Devices.Where(appareil => appareil.UserId == id)
                        .Select(appareil => Decrire(acteur, appareil)),
                ],
                cache ? [] : [.. membre.Games.Values.OrderByDescending(jeuJoue => jeuJoue.Seconds)],
                cache
            );
        }
    }

    public void EditAccount(SessionCompte session, string id, ModificationCompte modification)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Admin);
            var membre = CompteModifiable(acteur, id);
            var connexion = Exiger(modification.Login, 30, "Indiquez un identifiant.");
            var nom = Exiger(modification.Name, 30, "Indiquez un nom.");

            if (membre == acteur && connexion != membre.Login)
            {
                throw new RefusException(
                    "Votre identifiant se change dans la page Serveur, avec votre mot de passe.",
                    403
                );
            }

            if (
                _comptes.Users.Any(autre =>
                    autre != membre && autre.Login.Equals(connexion, StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                throw new RefusException("Cet identifiant est déjà pris.");
            }

            if (!Palette.Colors.Contains(modification.Color))
            {
                throw new RefusException("Couleur inconnue.");
            }

            var avant = membre.Name;
            membre.Login = connexion;
            membre.Name = nom;
            membre.Bio = Couper(modification.Bio, 500);
            membre.Color = modification.Color;
            membre.Visible = modification.Visible;
            membre.ShowActivity = modification.ShowActivity;
            Journaliser(acteur, $"a modifié le compte de {avant}{(avant == nom ? "" : $", renommé {nom}")}");
        }
    }

    /// <summary>Corrige le temps de jeu d'un compte ; 0 retire le jeu et ses parties.</summary>
    public void SetPlayTime(SessionCompte session, string id, string idJeu, long secondes)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Admin);
            var membre = CompteModifiable(acteur, id);

            if (!membre.Games.TryGetValue(idJeu, out var jeuJoue))
            {
                throw new RefusException("Ce jeu n'est pas dans l'historique du compte.", 404);
            }

            if (!membre.ShowActivity && membre != acteur && acteur.Role != Roles.Founder)
            {
                throw new RefusException("Ce membre cache son activité : seul un fondateur peut la modifier.", 403);
            }

            if (secondes is < 0 or > MaxSecondes)
            {
                throw new RefusException("Temps de jeu incorrect.");
            }

            if (secondes == 0)
            {
                membre.Games.Remove(idJeu);
                membre.Sessions.RemoveAll(partie => partie.GameId == idJeu);
                Journaliser(acteur, $"a retiré {jeuJoue.Title} de l'historique de {membre.Name}");
            }
            else
            {
                membre.Games[idJeu] = jeuJoue with { Seconds = secondes };
                Journaliser(acteur, $"a corrigé le temps de jeu de {membre.Name} sur {jeuJoue.Title}");
            }
        }
    }
}
