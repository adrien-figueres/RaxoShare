using System.Collections.Concurrent;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Règles et limites des dossiers partagés. Les droits de RaxoShare sont indépendants de ceux du système : le serveur ne
/// modifie jamais les droits Windows ou Linux d'un dossier. Une action demande l'accord des deux : la règle RaxoShare de
/// la personne, puis les droits du compte qui fait tourner le serveur.
/// </summary>
public sealed partial class GestionnaireRepertoires
{
    const int MaxRegles = 500;
    const int MaxDossiersRegles = 1000;
    const int MaxExtensions = 200;
    const long VitesseMinimale = 16 * 1024;

    static readonly TimeSpan DureeControleDisque = TimeSpan.FromMinutes(1);

    /// <summary>Ce que le système empêche dans chaque partage, ou null, avec la date du contrôle.</summary>
    readonly ConcurrentDictionary<string, (DateTime Date, string? Probleme)> _controlesDisque = [];

    /// <summary>Vérifie que le serveur peut écrire dans le dossier, sans recommencer à chaque affichage.</summary>
    string? ProblemeDisque(RepertoirePartage partage)
    {
        var trouve = _controlesDisque.TryGetValue(partage.Path, out var controle);

        if (trouve && DateTime.UtcNow - controle.Date < DureeControleDisque)
        {
            return controle.Probleme;
        }

        var probleme = ConfigurationServeur.WriteProblem(partage.Path);
        _controlesDisque[partage.Path] = (DateTime.UtcNow, probleme);

        return probleme;
    }

    /// <summary>Problème à montrer dans le backoffice, pour un dossier où quelqu'un est censé pouvoir écrire.</summary>
    string? ProblemeAffiche(RepertoirePartage partage)
    {
        var quelquUnEcrit = partage.Write != "" || partage.Rights is not null;

        if (
            !quelquUnEcrit
            || ConfigurationServeur.EstBibliotheque(partage.Id)
            || !Directory.Exists(partage.Path)
        )
        {
            return null;
        }

        return ProblemeDisque(partage);
    }

    /// <summary>
    /// Droits à montrer à cette personne : ceux de RaxoShare, sans les écritures que le système refuserait de toute
    /// façon.
    /// </summary>
    public DroitsDossier DroitsReels(RepertoirePartage partage, IdentiteDossiers identite, string dossier)
    {
        var droits = CalculDroits.Pour(partage, identite, dossier);

        if (droits.PeutChanger() && ProblemeDisque(partage) is not null)
        {
            return droits.SansChangement();
        }

        return droits;
    }

    /// <summary>Vrai si cette personne peut ouvrir ce sous-dossier.</summary>
    static bool PeutOuvrir(RepertoirePartage partage, IdentiteDossiers identite, DirectoryInfo dossier)
    {
        return CalculDroits.Pour(partage, identite, CheminDossier(partage, dossier.FullName)).ReadFolders;
    }

    /// <summary>
    /// Vrai si l'élément se voit dans le backoffice. Les règles détaillées s'y appliquent aussi : un administrateur
    /// écarté d'un dossier ne le parcourt pas par ce chemin.
    /// </summary>
    public static bool EstVisibleAuBackoffice(
        RepertoirePartage partage,
        IdentiteDossiers identite,
        string relatif,
        bool estDossier
    )
    {
        if (partage.Rights is null)
        {
            return true;
        }

        if (estDossier)
        {
            return CalculDroits.Pour(partage, identite, relatif).ReadFolders;
        }

        return CalculDroits.Pour(partage, identite, CalculDroits.Parent(relatif)).ReadFiles;
    }

    /// <summary>
    /// Personnes qui voient les mêmes dossiers : le rôle suffit, sauf pour celles qu'une règle nomme.
    /// </summary>
    public string CleDeVue(IdentiteDossiers identite)
    {
        var cle = identite.Role;

        foreach (var regle in ToutesLesRegles())
        {
            if (regle.Kind == TypesBeneficiaire.Account && regle.Id == identite.Compte)
            {
                return "compte:" + identite.Compte;
            }

            if (regle.Kind == TypesBeneficiaire.Role && regle.Id == identite.RoleId)
            {
                cle = identite.Role + ":" + identite.RoleId;
            }
        }

        return cle;
    }

    IEnumerable<RegleDroits> ToutesLesRegles()
    {
        foreach (var partage in _config.Current.Shares)
        {
            foreach (var regles in partage.Rights ?? [])
            {
                foreach (var regle in regles.Rules)
                {
                    yield return regle;
                }
            }
        }
    }

    // ---------- règles ----------
    RepertoirePartage PartageAjoute(string id)
    {
        if (ConfigurationServeur.EstBibliotheque(id))
        {
            throw new RefusException(
                "Les dossiers de RaxoShare servent à tout le launcher : leurs droits se règlent avec « Modifier »."
            );
        }

        return _config.Shares.FirstOrDefault(partage => partage.Id == id)
            ?? throw new RefusException("Dossier inconnu.", 404);
    }

    /// <summary>Règles d'un dossier, pour l'éditeur de droits du backoffice.</summary>
    public DroitsRepertoire LireDroits(string id, string? chemin)
    {
        var partage = PartageAjoute(id);
        var dossier = chemin ?? "";
        var propres = CalculDroits.ReglesDe(partage, dossier);
        var suivies = CalculDroits.ReglesSuivies(partage, dossier);
        var regles = suivies?.Rules ?? CalculDroits.ReglesDepuisReglages(partage);
        string? probleme = null;

        if (propres is null)
        {
            ExigerDossier(partage, dossier);
        }

        if (Directory.Exists(partage.Path))
        {
            probleme = ProblemeDisque(partage);
        }

        var sousDossiers = (partage.Rights ?? [])
            .Select(reglesDossier => reglesDossier.Path)
            .Where(path => path != "")
            .OrderBy(path => path, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return new DroitsRepertoire(
            dossier,
            propres is not null,
            suivies is not null,
            suivies?.Path ?? "",
            regles,
            sousDossiers,
            probleme
        );
    }

    void ExigerDossier(RepertoirePartage partage, string dossier)
    {
        if (!Directory.Exists(SuivreChemin(partage, dossier)))
        {
            throw Inconnu();
        }
    }

    /// <summary>Remplace les règles d'un dossier. Null : il suit de nouveau celui qui le contient.</summary>
    public RepertoirePartage EnregistrerDroits(string id, string? chemin, List<RegleDroits>? regles)
    {
        var partage = PartageAjoute(id);
        var dossier = CalculDroits.ReglesDe(partage, chemin ?? "")?.Path ?? chemin ?? "";

        if (regles is null)
        {
            // Le dossier a pu disparaître du disque : ses règles doivent pouvoir partir quand même.
            ModifierRegles(id, liste => liste.RemoveAll(existantes => existantes.Path == dossier));
        }
        else
        {
            ExigerDossier(partage, dossier);
            VerifierRegles(regles);

            ModifierRegles(id, liste =>
            {
                liste.RemoveAll(existantes => existantes.Path == dossier);

                if (liste.Count >= MaxDossiersRegles)
                {
                    throw new RefusException($"{MaxDossiersRegles} dossiers avec leurs propres droits au maximum.");
                }

                liste.Add(new ReglesDossier(dossier, regles));
            });
        }

        Forget();
        return partage;
    }

    /// <summary>Règles complètes et cohérentes ; l'existence des comptes et des rôles est contrôlée à part.</summary>
    public static void VerifierRegles(List<RegleDroits> regles)
    {
        var vues = new HashSet<string>();

        if (regles.Count > MaxRegles)
        {
            throw new RefusException($"{MaxRegles} règles au maximum pour un dossier.");
        }

        foreach (var regle in regles)
        {
            if (regle is null || regle.Kind is null || regle.Id is null || regle.Rights is null)
            {
                throw new RefusException("Droits incomplets.");
            }

            if (!vues.Add(regle.Kind + ":" + regle.Id))
            {
                throw new RefusException("Un compte ou un rôle figure deux fois.");
            }

            if (regle.Kind == TypesBeneficiaire.Role && regle.Id == Roles.Founder)
            {
                throw new RefusException("Un fondateur garde toujours tous les droits.");
            }

            if (regle.Kind == TypesBeneficiaire.Role && regle.Id == Roles.Guest && regle.Rights.PeutChanger())
            {
                throw new RefusException("Les invités peuvent seulement lire : ils n'ont pas de compte.");
            }

            if (!regle.Rights.ReadFolders && regle.Rights != DroitsDossier.Aucun)
            {
                throw new RefusException("Pour agir dans un dossier, il faut d'abord pouvoir l'ouvrir.");
            }
        }
    }

    void ModifierRegles(string id, Action<List<ReglesDossier>> changement)
    {
        _config.Update(reglages =>
        {
            var partages = reglages.Shares.ToList();
            var rang = partages.FindIndex(partage => partage.Id == id);

            if (rang < 0)
            {
                throw new RefusException("Dossier inconnu.", 404);
            }

            var partage = partages[rang];
            var regles = (partage.Rights ?? []).ToList();
            var lecture = partage.Read;
            var ecriture = partage.Write;

            changement(regles);
            var principales = regles.Find(existantes => existantes.Path == "");

            if (principales is not null)
            {
                (lecture, ecriture) = CalculDroits.Resumer(principales.Rules);
            }

            List<ReglesDossier>? aGarder = null;

            if (regles.Count > 0)
            {
                aGarder = regles;
            }

            partages[rang] = partage with
            {
                Read = lecture,
                Write = ecriture,
                Rights = aGarder,
            };

            return reglages with
            {
                Shares = partages,
            };
        });
    }

    bool ADesReglesSous(string id, string dossier)
    {
        var partage = _config.Current.Shares.Find(existant => existant.Id == id);
        var regles = partage?.Rights ?? [];

        return regles.Exists(existantes =>
            existantes.Path != "" && CalculDroits.Contient(dossier, existantes.Path)
        );
    }

    /// <summary>Copie les règles d'un dossier et de ses sous-dossiers vers un autre chemin.</summary>
    void CopierRegles(string id, string depuis, string vers)
    {
        if (!ADesReglesSous(id, depuis))
        {
            return;
        }

        ModifierRegles(id, liste =>
        {
            var copies = new List<ReglesDossier>();

            foreach (var regles in liste)
            {
                if (regles.Path != "" && CalculDroits.Contient(depuis, regles.Path))
                {
                    copies.Add(regles with { Path = vers + regles.Path[depuis.Length..] });
                }
            }

            liste.RemoveAll(regles => copies.Exists(copie => copie.Path == regles.Path));
            liste.AddRange(copies);
        });
    }

    /// <summary>Retire les règles d'un dossier et de ses sous-dossiers.</summary>
    void RetirerRegles(string id, string dossier)
    {
        if (!ADesReglesSous(id, dossier))
        {
            return;
        }

        ModifierRegles(id, liste =>
            liste.RemoveAll(regles => regles.Path != "" && CalculDroits.Contient(dossier, regles.Path))
        );
    }

    // ---------- limites ----------
    public RepertoirePartage EnregistrerLimites(string id, LimitesDossier demande)
    {
        var partage = PartageAjoute(id);
        var refusees = new List<string>();

        if (demande.MaxFile < 0 || demande.Quota < 0 || demande.Daily < 0 || demande.Speed < 0)
        {
            throw new RefusException("Une limite ne peut pas être négative.");
        }

        if (demande.Speed > 0 && demande.Speed < VitesseMinimale)
        {
            throw new RefusException($"La vitesse doit être d'au moins {SuiviEnvois.EnClair(VitesseMinimale)} par seconde.");
        }

        foreach (var saisie in demande.Blocked ?? [])
        {
            var extension = "." + (saisie ?? "").Trim().TrimStart('*').TrimStart('.').ToLowerInvariant();

            if (extension.Length is < 2 or > 20 || extension.Skip(1).Any(lettre => !char.IsLetterOrDigit(lettre)))
            {
                throw new RefusException("Écrivez les extensions simplement, par exemple : exe, bat, iso.");
            }

            if (!refusees.Contains(extension))
            {
                refusees.Add(extension);
            }
        }

        if (refusees.Count > MaxExtensions)
        {
            throw new RefusException($"{MaxExtensions} extensions au maximum.");
        }

        var limites = demande with
        {
            Blocked = refusees,
        };

        _config.Update(reglages =>
            reglages with
            {
                Shares = reglages
                    .Shares
                    .Select(existant => AvecLimites(existant, id, limites))
                    .ToList(),
            }
        );

        _suivi.Oublier(id);
        return partage;
    }

    static RepertoirePartage AvecLimites(RepertoirePartage partage, string id, LimitesDossier limites)
    {
        if (partage.Id != id)
        {
            return partage;
        }

        return partage with
        {
            Limits = limites,
        };
    }
}
