using System.Text.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Accès aux fichiers du serveur : emplacements des images, export pour la sauvegarde, restauration.</summary>
public sealed partial class DepotMembres
{
    string DossierCaptures => Config.Place(Emplacements.Captures);
    string DossierPhotos => Config.Place(Emplacements.Photos);

    static IEnumerable<string> NomsDesCaptures(BaseComptes comptes) =>
        comptes
            .Users
            .SelectMany(membre => membre.Captures)
            .Select(capture => capture.Media)
            .Where(nom => MediaName().IsMatch(nom));

    static IEnumerable<string> NomsDesPhotos(BaseComptes comptes) =>
        comptes
            .Users
            .SelectMany(membre => new[] { membre.Avatar, membre.Banner })
            .OfType<string>()
            .Where(nom => MediaName().IsMatch(nom));

    /// <summary>Vérifie que la session a au moins ce rôle.</summary>
    public void Require(SessionCompte session, string role)
    {
        lock (_verrou)
        {
            ExigerRole(session, role);
        }
    }

    /// <summary>Ajoute une action d'administration au journal.</summary>
    public void Note(SessionCompte session, string texte)
    {
        lock (_verrou)
        {
            Journaliser(ExigerRole(session, Roles.Admin), texte);
        }
    }

    /// <summary>
    /// Ajoute au journal ce qu'un membre a fait grâce à ses droits sur un dossier, même sans être administrateur.
    /// </summary>
    public void NoterDossier(SessionCompte session, string texte)
    {
        lock (_verrou)
        {
            if (Trouver(session.UserId) is { } membre)
            {
                Journaliser(membre, texte);
            }
        }
    }

    /// <summary>Personne connectée, telle que la voient les droits des dossiers partagés.</summary>
    public IdentiteDossiers IdentiteDe(SessionCompte session)
    {
        lock (_verrou)
        {
            if (Trouver(session.UserId) is not { } membre)
            {
                return IdentiteDossiers.DuRole(Roles.Guest);
            }

            return new IdentiteDossiers(membre.Id, membre.Role, RoleDe(membre).Id);
        }
    }

    /// <summary>Vérifie que chaque règle vise un rôle ou un compte qui existe.</summary>
    public void VerifierBeneficiaires(List<RegleDroits> regles)
    {
        lock (_verrou)
        {
            foreach (var regle in regles)
            {
                var existe = false;

                if (regle.Kind == TypesBeneficiaire.Account)
                {
                    existe = Trouver(regle.Id) is not null;
                }
                else if (regle.Kind == TypesBeneficiaire.Role)
                {
                    existe = regle.Id == Roles.Guest || RoleDe(regle.Id) is not null;
                }

                if (!existe)
                {
                    throw new RefusException("Un compte ou un rôle n'existe plus. Rouvrez les droits de ce dossier.");
                }
            }
        }
    }

    /// <summary>
    /// Change un emplacement ; path vide pour revenir à celui d'origine. Les images déjà enregistrées suivent.
    /// </summary>
    public void SetPlace(SessionCompte session, string id, string? chemin)
    {
        lock (_verrou)
        {
            var membre = ExigerRole(session, Roles.Founder);

            if (!Emplacements.All.Contains(id))
            {
                throw new RefusException("Emplacement inconnu.", 404);
            }

            chemin = string.IsNullOrWhiteSpace(chemin) ? null : Config.Check(id, chemin);
            var ancien = Config.Place(id);
            var destination = chemin ?? Config.Default(id);
            List<string> deplaces = [];

            if (id is Emplacements.Captures or Emplacements.Photos && !MemeChemin(ancien, destination))
            {
                deplaces =
                [
                    .. (id == Emplacements.Captures ? NomsDesCaptures(_comptes) : NomsDesPhotos(_comptes)).Where(nom =>
                        File.Exists(Path.Combine(ancien, nom))
                    ),
                ];

                // Copie d'abord, suppression ensuite : une copie interrompue ne perd rien.
                try
                {
                    Directory.CreateDirectory(destination);

                    foreach (var nom in deplaces)
                    {
                        File.Copy(Path.Combine(ancien, nom), Path.Combine(destination, nom), true);
                    }
                }
                catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
                {
                    throw new RefusException("Copie des images impossible : " + erreur.Message);
                }
            }

            Config.SetPlace(id, chemin);

            foreach (var nomCourant in deplaces)
            {
                try
                {
                    File.Delete(Path.Combine(ancien, nomCourant));
                }
                catch (IOException)
                {
                    // image en cours de lecture : l'ancienne copie reste
                }
            }

            Journaliser(membre, $"a changé un emplacement ({id}) : {Config.CheminsHote.VersHote(destination)}");
        }
    }

    static bool MemeChemin(string premier, string second) =>
        string.Equals(
            Path.GetFullPath(premier),
            Path.GetFullPath(second),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal
        );

    // ---------- comptes gérés par un administrateur ----------
    public void AddUser(SessionCompte session, DemandeNouveauCompte demande)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Admin);

            if (RoleDe(demande.Role) is not { } role || !Roles.CanActOn(acteur.Role, role.Level))
            {
                throw new RefusException("Votre rôle ne permet pas de créer ce compte.", 403);
            }

            var membre = Creer(demande.User, demande.Name, demande.Password, role.Level);
            membre.CustomRole = role.System ? null : role.Id;
            Journaliser(acteur, $"a créé le compte de {membre.Name} ({role.Name})");
        }
    }

    /// <summary>Remplace un mot de passe oublié ; les navigateurs et machines de ce compte sont déconnectés.</summary>
    public void ResetPassword(SessionCompte session, string id, string motDePasse)
    {
        lock (_verrou)
        {
            var acteur = ExigerRole(session, Roles.Admin);
            var membre = Cible(acteur, id);
            DefinirMotDePasse(membre, motDePasse);

            foreach (
                var sessionCourante in _comptes.Sessions.Where(sessionVoulue => sessionVoulue.UserId == id).ToList()
            )
            {
                Deposer(sessionCourante);
            }

            Journaliser(acteur, $"a remplacé le mot de passe de {membre.Name}");
        }
    }

    // ---------- sauvegarde ----------
    public (byte[] Accounts, byte[] Community, List<string> Images) Export()
    {
        lock (_verrou)
        {
            return (
                JsonSerializer.SerializeToUtf8Bytes(_comptes),
                JsonSerializer.SerializeToUtf8Bytes(_communaute),
                [
                    .. NomsDesCaptures(_comptes)
                        .Concat(NomsDesPhotos(_comptes))
                        .Distinct()
                        .Select(MediaPath)
                        .OfType<string>(),
                ]
            );
        }
    }

    /// <summary>Remplace toutes les données par celles d'une sauvegarde. open lit une image de la sauvegarde.</summary>
    public void Import(byte[] comptes, byte[]? communaute, Func<string, byte[]?> ouvrir)
    {
        BaseComptes? comptesCourants;
        DonneesCommunaute? communauteCourante;

        try
        {
            comptesCourants = JsonSerializer.Deserialize<BaseComptes>(comptes);

            if (communaute is null)
            {
                communauteCourante = DonneesCommunaute.Default();
            }
            else
            {
                communauteCourante = JsonSerializer.Deserialize<DonneesCommunaute>(communaute);
            }
        }
        catch (JsonException)
        {
            throw new RefusException("Cette sauvegarde est illisible.");
        }

        if (
            comptesCourants is null
            || communauteCourante is null
            || !comptesCourants.Users.Any(membre => membre.Role == Roles.Founder)
        )
        {
            throw new RefusException("Cette sauvegarde ne contient aucun compte administrateur.");
        }

        lock (_verrou)
        {
            void Extraire(IEnumerable<string> noms, string dossier)
            {
                foreach (var nom in noms)
                {
                    if (!File.Exists(Path.Combine(dossier, nom)) && ouvrir(nom) is { } donnees)
                    {
                        File.WriteAllBytes(Path.Combine(dossier, nom), donnees);
                    }
                }
            }

            Extraire(NomsDesCaptures(comptesCourants), DossierCaptures);
            Extraire(NomsDesPhotos(comptesCourants), DossierPhotos);

            foreach (var appareil in _comptes.Devices)
            {
                Reveiller(appareil.Id);
            }

            comptesCourants.Attach(_comptes.File);
            _comptes = comptesCourants;
            _communaute = communauteCourante;
            _comptes.Save();
            EnregistrerCommunaute();
        }
    }
}
