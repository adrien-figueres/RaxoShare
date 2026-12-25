using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Rôles créés dans le backoffice, et apparence des rôles d'origine. Un rôle créé reprend les droits d'un rôle
/// d'origine : tous les contrôles restent donc fondés sur Compte.Role.
/// </summary>
public sealed partial class DepotMembres
{
    const int MaxRoles = 30;
    const int MaxNomRole = 30;

    /// <summary>Droits qu'un rôle créé peut reprendre. Le rang de fondateur n'en fait pas partie.</summary>
    static readonly string[] NiveauxPossibles = [Roles.Admin, Roles.Moderator, Roles.Member];

    static InfosRole RoleDOrigine(string id)
    {
        var (couleur, icone) = id switch
        {
            Roles.Founder => ("#8a5a00", "couronne"),
            Roles.Admin => ("#c9300f", "bouclier"),
            Roles.Moderator => ("#2f55b5", "etoile"),
            _ => ("#4a5560", "personne"),
        };

        return new(id, Roles.Name(id), couleur, icone, id, true, 0);
    }

    InfosRole? RoleDe(string? id)
    {
        var enregistre = _comptes.CustomRoles.FirstOrDefault(role => role.Id == id);

        if (id is not null && Roles.All.Contains(id))
        {
            var origine = RoleDOrigine(id);

            return enregistre is null
                ? origine
                : origine with { Name = enregistre.Name, Color = enregistre.Color, Icon = enregistre.Icon };
        }

        return enregistre is null
            ? null
            : new(enregistre.Id, enregistre.Name, enregistre.Color, enregistre.Icon, enregistre.Level, false, 0);
    }

    InfosRole RoleDe(Compte membre) => RoleDe(membre.CustomRole) ?? RoleDe(membre.Role) ?? RoleDOrigine(Roles.Member);

    /// <summary>Insigne à afficher, ou null pour un simple membre dont le rôle n'a pas été personnalisé.</summary>
    InsigneRole? Insigne(Compte membre)
    {
        var role = RoleDe(membre);

        if (role.Id == Roles.Member && _comptes.CustomRoles.All(enregistre => enregistre.Id != Roles.Member))
        {
            return null;
        }

        return new(role.Id, role.Name, role.Color, IconesRole.Path(role.Icon));
    }

    List<InfosRole> TousLesRoles() =>
        [
            .. Roles
                .All.Concat(_comptes.CustomRoles.Select(role => role.Id).Except(Roles.All))
                .Select(id => RoleDe(id)!)
                .OrderByDescending(role => Roles.Rank(role.Level))
                .ThenByDescending(role => role.System)
                .Select(role => role with { Members = _comptes.Users.Count(membre => RoleDe(membre).Id == role.Id) }),
        ];

    public AdministrationRoles RolesAdmin(SessionCompte session)
    {
        lock (_verrou)
        {
            ExigerRole(session, Roles.Admin);
            return new(TousLesRoles(), [.. IconesRole.All], Palette.Colors);
        }
    }

    /// <summary>Crée un rôle (id null) ou le modifie. Un rôle d'origine ne change que d'apparence.</summary>
    public ReponseCreation SaveRole(SessionCompte session, string? id, ModificationRole modification)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Founder);
            var actuel = id is null ? null : RoleDe(id) ?? throw new RefusException("Rôle inconnu.", 404);
            var nom = Exiger(modification.Name, MaxNomRole, "Donnez un nom au rôle.").ReplaceLineEndings(" ");

            if (
                TousLesRoles()
                    .Any(role => role.Id != id && role.Name.Equals(nom, StringComparison.CurrentCultureIgnoreCase))
            )
            {
                throw new RefusException("Un autre rôle porte déjà ce nom.");
            }

            if (!Palette.Colors.Contains(modification.Color))
            {
                throw new RefusException("Couleur inconnue.");
            }

            if (IconesRole.All.All(icone => icone.Id != modification.Icon))
            {
                throw new RefusException("Icône inconnue.");
            }

            var origine = actuel?.System == true;

            if (!origine && !NiveauxPossibles.Contains(modification.Level))
            {
                throw new RefusException("Choisissez les droits de ce rôle.");
            }

            if (actuel is null && _comptes.CustomRoles.Count(role => !Roles.All.Contains(role.Id)) >= MaxRoles)
            {
                throw new RefusException($"{MaxRoles} rôles au maximum.");
            }

            var enregistre = _comptes.CustomRoles.FirstOrDefault(role => role.Id == id);

            if (enregistre is null)
            {
                enregistre = new() { Id = id ?? NewId() };
                _comptes.CustomRoles.Add(enregistre);
            }

            enregistre.Name = nom;
            enregistre.Color = modification.Color;
            enregistre.Icon = modification.Icon;
            enregistre.Level = origine ? actuel!.Level : modification.Level;

            foreach (var membre in _comptes.Users.Where(membre => membre.CustomRole == enregistre.Id))
            {
                membre.Role = enregistre.Level;
            }

            Journaliser(
                acteur,
                $"a {(actuel is null ? "créé" : "modifié")} le rôle {nom} (droits : {Roles.Name(enregistre.Level)})"
            );

            return new(enregistre.Id);
        }
    }

    /// <summary>
    /// Supprime un rôle créé ; ses membres prennent le rôle d'origine qui a les mêmes droits. Pour un rôle d'origine,
    /// rétablit son apparence.
    /// </summary>
    public void DeleteRole(SessionCompte session, string id)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Founder);
            var role = RoleDe(id) ?? throw new RefusException("Rôle inconnu.", 404);

            foreach (var membre in _comptes.Users.Where(membre => membre.CustomRole == id))
            {
                membre.CustomRole = null;
            }

            _comptes.CustomRoles.RemoveAll(enregistre => enregistre.Id == id);
            Journaliser(acteur, role.System ? $"a rétabli le rôle {Roles.Name(id)}" : $"a supprimé le rôle {role.Name}");
        }
    }
}
