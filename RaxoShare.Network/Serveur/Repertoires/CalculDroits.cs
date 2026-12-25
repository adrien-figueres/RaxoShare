using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Droits d'une personne dans un dossier partagé. Un dossier suit ses propres règles, sinon celles du dossier le plus
/// proche qui le contient. Dans une règle, le compte passe avant son rôle créé, qui passe avant le rôle d'origine ; sans
/// aucune ligne, l'accès est refusé. Un fondateur a toujours tous les droits d'un dossier qui a des règles.
/// </summary>
public static class CalculDroits
{
    /// <summary>Du plus bas au plus haut, sans le fondateur, qui n'a pas besoin de règle.</summary>
    static readonly string[] RolesRegles = [Roles.Guest, Roles.Member, Roles.Moderator, Roles.Admin];

    /// <summary>
    /// Règles posées sur ce dossier précis, ou null. La casse est ignorée : Windows ouvre « Privé » et « PRIVÉ » de la
    /// même façon, et une règle ne doit pas se contourner ainsi.
    /// </summary>
    public static ReglesDossier? ReglesDe(RepertoirePartage partage, string dossier)
    {
        ReglesDossier? exactes;

        if (partage.Rights is null)
        {
            return null;
        }

        exactes = partage.Rights.Find(regles => regles.Path == dossier);

        if (exactes is not null)
        {
            return exactes;
        }

        return partage.Rights.Find(regles => regles.Path.Equals(dossier, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Règles suivies par ce dossier : les siennes, ou celles du plus proche dossier qui le contient.</summary>
    public static ReglesDossier? ReglesSuivies(RepertoirePartage partage, string dossier)
    {
        var courant = dossier;

        while (true)
        {
            var regles = ReglesDe(partage, courant);

            if (regles is not null || courant == "")
            {
                return regles;
            }

            courant = Parent(courant);
        }
    }

    public static string Parent(string chemin)
    {
        var separateur = chemin.LastIndexOf('/');

        if (separateur < 0)
        {
            return "";
        }

        return chemin[..separateur];
    }

    /// <summary>Droits dans ce dossier. Aucun si l'un des dossiers qui le contiennent est fermé.</summary>
    public static DroitsDossier Pour(RepertoirePartage partage, IdentiteDossiers identite, string dossier)
    {
        var droits = DroitsSimples(partage, identite);
        var regles = ReglesDe(partage, "");
        var courant = "";

        if (regles is not null)
        {
            droits = Appliquer(regles.Rules, identite);
        }

        if (partage.Rights is null || dossier == "")
        {
            return droits;
        }

        foreach (var partie in dossier.Split('/'))
        {
            if (!droits.ReadFolders)
            {
                return DroitsDossier.Aucun;
            }

            if (courant == "")
            {
                courant = partie;
            }
            else
            {
                courant = courant + "/" + partie;
            }

            regles = ReglesDe(partage, courant);

            if (regles is not null)
            {
                droits = Appliquer(regles.Rules, identite);
            }
        }

        return droits;
    }

    /// <summary>Droits tirés des seuls réglages « Qui peut ouvrir » et « Qui peut ajouter des fichiers ».</summary>
    static DroitsDossier DroitsSimples(RepertoirePartage partage, IdentiteDossiers identite)
    {
        if (!Roles.AtLeast(identite.Role, partage.Read))
        {
            return DroitsDossier.Aucun;
        }

        if (partage.Write == "" || !Roles.AtLeast(identite.Role, partage.Write))
        {
            return DroitsDossier.Lecture;
        }

        if (Roles.AtLeast(identite.Role, Roles.Admin))
        {
            return DroitsDossier.Complets;
        }

        return DroitsDossier.Modification;
    }

    static DroitsDossier Appliquer(List<RegleDroits> regles, IdentiteDossiers identite)
    {
        RegleDroits? regle = null;

        if (identite.Role == Roles.Founder)
        {
            return DroitsDossier.Complets;
        }

        if (identite.Compte is not null)
        {
            regle = Trouver(regles, TypesBeneficiaire.Account, identite.Compte);
        }

        regle ??= Trouver(regles, TypesBeneficiaire.Role, identite.RoleId);
        regle ??= Trouver(regles, TypesBeneficiaire.Role, identite.Role);

        if (regle is null || !regle.Rights.ReadFolders)
        {
            return DroitsDossier.Aucun;
        }

        return regle.Rights;
    }

    static RegleDroits? Trouver(List<RegleDroits> regles, string type, string id)
    {
        return regles.Find(regle => regle.Kind == type && regle.Id == id);
    }

    /// <summary>
    /// Règles qui reprennent les réglages simples d'un partage : point de départ quand on passe aux droits détaillés.
    /// </summary>
    public static List<RegleDroits> ReglesDepuisReglages(RepertoirePartage partage)
    {
        var regles = new List<RegleDroits>();

        foreach (var role in RolesRegles)
        {
            var droits = DroitsSimples(partage, IdentiteDossiers.DuRole(role));

            regles.Add(new RegleDroits(TypesBeneficiaire.Role, role, droits));
        }

        return regles;
    }

    /// <summary>Vrai si absolument tout le monde peut lire ce dossier.</summary>
    public static bool EstOuvertATous(List<RegleDroits> regles)
    {
        foreach (var role in RolesRegles)
        {
            if (!PeutLire(Appliquer(regles, IdentiteDossiers.DuRole(role))))
            {
                return false;
            }
        }

        return regles.TrueForAll(regle => PeutLire(regle.Rights));
    }

    static bool PeutLire(DroitsDossier droits)
    {
        return droits.ReadFolders && droits.ReadFiles;
    }

    /// <summary>
    /// Résumé prudent des règles, sous la forme des réglages simples : un rôle n'y figure que si tous ceux au-dessus de
    /// lui ont le même droit.
    /// </summary>
    public static (string Lecture, string Ecriture) Resumer(List<RegleDroits> regles)
    {
        var lecture = Roles.Founder;
        var ecriture = Roles.Founder;
        var lectureContinue = true;
        var ecritureContinue = true;

        foreach (var role in RolesRegles.Reverse())
        {
            var droits = Appliquer(regles, IdentiteDossiers.DuRole(role));

            lectureContinue = lectureContinue && PeutLire(droits);
            ecritureContinue = ecritureContinue && lectureContinue && droits.CreateFiles;

            if (lectureContinue)
            {
                lecture = role;
            }

            if (ecritureContinue)
            {
                ecriture = role;
            }
        }

        // Ouvert à tous veut dire sans exception : ses jeux rejoindraient sinon la bibliothèque commune.
        if (lecture == Roles.Guest && !EstOuvertATous(regles))
        {
            lecture = Roles.Member;
        }

        return (lecture, ecriture);
    }

    /// <summary>Vrai si ce chemin est dans un sous-dossier qui a ses propres règles.</summary>
    public static bool EstSousReglesPropres(RepertoirePartage partage, string chemin)
    {
        if (partage.Rights is null)
        {
            return false;
        }

        return partage.Rights.Exists(regles => regles.Path != "" && Contient(regles.Path, chemin));
    }

    /// <summary>Vrai si ce chemin est ce dossier, ou s'il est dedans.</summary>
    public static bool Contient(string dossier, string chemin)
    {
        return chemin.Equals(dossier, StringComparison.OrdinalIgnoreCase)
            || chemin.StartsWith(dossier + "/", StringComparison.OrdinalIgnoreCase);
    }
}
