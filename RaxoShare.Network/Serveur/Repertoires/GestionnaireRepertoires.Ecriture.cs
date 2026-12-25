using System.Diagnostics;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Envoi, création, renommage et suppression dans les dossiers partagés.</summary>
public sealed partial class GestionnaireRepertoires
{
    const int TailleTampon = 1 << 17;
    const long PasDeControle = 256L << 20;

    static RefusException Interdit(string action)
    {
        return new RefusException($"Vous n'avez pas le droit {action} dans ce dossier.", 403);
    }

    static RefusException RefusDuSysteme()
    {
        return new RefusException(
            "Le système du serveur refuse cette action : le compte de RaxoShare n'a pas le droit d'écrire ici, même si vos droits RaxoShare le permettent.",
            409
        );
    }

    static T SurDisque<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (UnauthorizedAccessException)
        {
            throw RefusDuSysteme();
        }
        catch (IOException)
        {
            throw new RefusException(
                "Le serveur n'a pas pu modifier ce fichier. Il est peut-être ouvert, ou protégé en écriture.",
                409
            );
        }
    }

    /// <summary>
    /// Dossier où ajouter quelque chose, avec les droits de cette personne. Le chemin est introuvable si elle ne peut
    /// pas l'ouvrir.
    /// </summary>
    (string Chemin, DroitsDossier Droits) OuvrirPourEcrire(
        RepertoirePartage repertoire,
        IdentiteDossiers identite,
        string? dossier
    )
    {
        var chemin = Resoudre(repertoire, identite, dossier);

        if (!Directory.Exists(chemin))
        {
            throw Inconnu();
        }

        return (chemin, CalculDroits.Pour(repertoire, identite, dossier ?? ""));
    }

    static void VerifierExtension(RepertoirePartage repertoire, string nom)
    {
        var refusees = repertoire.Limits?.Blocked ?? [];

        if (refusees.Exists(extension => nom.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
        {
            throw new RefusException($"Ce dossier n'accepte pas les fichiers {Path.GetExtension(nom)}.");
        }
    }

    static void VerifierTaille(RepertoirePartage repertoire, long octets)
    {
        var maximum = repertoire.Limits?.MaxFile ?? 0;

        if (maximum > 0 && octets > maximum)
        {
            throw new RefusException(
                $"Ce fichier est trop gros : ce dossier accepte {SuiviEnvois.EnClair(maximum)} par fichier.",
                413
            );
        }
    }

    static void VerifierPlace(string dossier, long besoin)
    {
        if (ServiceSauvegardes.Free(dossier) < besoin + Marge)
        {
            throw new RefusException("Le disque du serveur est presque plein.", 507);
        }
    }

    /// <summary>
    /// Reçoit un fichier. Un fichier du même nom est gardé, et le nouveau numéroté, sauf si remplacer est vrai.
    /// </summary>
    public async Task<string> UploadAsync(
        string id,
        IdentiteDossiers identite,
        string? dossier,
        string nom,
        Stream corps,
        long? longueur,
        bool remplacer,
        CancellationToken annulation
    )
    {
        var repertoire = Find(id, identite);
        var (dossierCourant, droits) = OuvrirPourEcrire(repertoire, identite, dossier);
        var ancien = "";

        nom = CleanName(nom);

        if (remplacer)
        {
            ancien = FichierARemplacer(repertoire, dossierCourant, nom);
        }

        if (ancien == "" && !droits.CreateFiles)
        {
            throw Interdit("d'ajouter des fichiers");
        }

        if (ancien != "" && !droits.EditFiles)
        {
            throw Interdit("de remplacer des fichiers");
        }

        VerifierExtension(repertoire, nom);
        VerifierTaille(repertoire, longueur ?? 0);
        VerifierPlace(dossierCourant, longueur ?? 0);

        var partie = Path.Combine(dossierCourant, $".raxo-{Guid.NewGuid():n}.part");

        try
        {
            await RecevoirAsync(repertoire, identite, partie, corps, longueur, annulation);

            var destination = ancien;

            if (destination == "")
            {
                destination = Libre(dossierCourant, nom);
            }

            File.Move(partie, destination, ancien != "");
            _comptages.TryRemove(repertoire.Id, out _);

            if (ancien != "")
            {
                _suivi.Oublier(repertoire.Id);
            }

            return CheminRelatif(repertoire, destination);
        }
        catch (UnauthorizedAccessException)
        {
            throw RefusDuSysteme();
        }
        finally
        {
            try
            {
                File.Delete(partie);
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
            {
                // Le fichier provisoire reste caché aux membres.
            }
        }
    }

    /// <summary>Fichier qui porte déjà ce nom, ou une chaîne vide.</summary>
    string FichierARemplacer(RepertoirePartage repertoire, string dossier, string nom)
    {
        var chemin = Path.Combine(dossier, nom);

        if (!Path.Exists(chemin))
        {
            return "";
        }

        var fichier = new FileInfo(chemin);

        // Un dossier, un lien ou un fichier masqué ne se remplace pas.
        if (
            !fichier.Exists
            || (fichier.Attributes & Tous.AttributesToSkip) != 0
            || EstInvisible(repertoire, fichier)
            || EstNomCourt(dossier, nom)
        )
        {
            throw new RefusException("Ce nom est déjà pris.", 409);
        }

        return chemin;
    }

    /// <summary>
    /// Écrit le fichier reçu, en comptant chaque morceau dans les limites avant de l'écrire. Les octets sont rendus si
    /// l'envoi échoue.
    /// </summary>
    async Task RecevoirAsync(
        RepertoirePartage repertoire,
        IdentiteDossiers identite,
        string partie,
        Stream corps,
        long? longueur,
        CancellationToken annulation
    )
    {
        var tampon = new byte[TailleTampon];
        var vitesse = repertoire.Limits?.Speed ?? 0;
        var chronometre = Stopwatch.StartNew();
        var reussi = false;
        long reserve = 0;
        long termine = 0;
        long controle = 0;

        try
        {
            // Une taille annoncée est réservée tout de suite : un envoi trop gros est refusé avant de commencer.
            if (longueur is > 0)
            {
                _suivi.Reserver(repertoire, identite, longueur.Value);
                reserve = longueur.Value;
            }

            await using (
                var sortie = new FileStream(partie, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, true)
            )
            {
                while (true)
                {
                    var lus = await corps.ReadAsync(tampon, annulation);

                    if (lus == 0)
                    {
                        break;
                    }

                    termine += lus;
                    VerifierTaille(repertoire, termine);

                    if (termine > reserve)
                    {
                        _suivi.Reserver(repertoire, identite, termine - reserve);
                        reserve = termine;
                    }

                    await sortie.WriteAsync(tampon.AsMemory(0, lus), annulation);

                    if (termine - controle >= PasDeControle)
                    {
                        VerifierPlace(Path.GetDirectoryName(partie)!, 0);
                        controle = termine;
                    }

                    if (vitesse > 0)
                    {
                        await RalentirAsync(chronometre, termine, vitesse, annulation);
                    }
                }
            }

            // Une connexion coupée ne doit pas laisser un fichier tronqué.
            if (longueur is not null && longueur.Value != termine)
            {
                throw new RefusException("Envoi interrompu.");
            }

            reussi = true;
        }
        finally
        {
            _suivi.Terminer(repertoire, identite, reserve, reussi);
        }
    }

    /// <summary>Attend si l'envoi est en avance sur la vitesse permise.</summary>
    static async Task RalentirAsync(
        Stopwatch chronometre,
        long termine,
        long vitesse,
        CancellationToken annulation
    )
    {
        var prevu = TimeSpan.FromSeconds((double)termine / vitesse);
        var avance = prevu - chronometre.Elapsed;

        if (avance > TimeSpan.Zero)
        {
            await Task.Delay(avance, annulation);
        }
    }

    public string NewFolder(string id, IdentiteDossiers identite, string? dossier, string nom)
    {
        var repertoire = Find(id, identite);
        var (dossierCourant, droits) = OuvrirPourEcrire(repertoire, identite, dossier);

        if (!droits.CreateFolders)
        {
            throw Interdit("de créer des dossiers");
        }

        var destination = Path.Combine(dossierCourant, CleanName(nom));

        if (Path.Exists(destination))
        {
            throw new RefusException("Ce nom est déjà pris.", 409);
        }

        return SurDisque(() =>
        {
            Directory.CreateDirectory(destination);
            return CheminRelatif(repertoire, destination);
        });
    }

    /// <summary>
    /// Droits sur un élément : ceux du dossier qui le contient et, pour un dossier, les siens aussi. Personne ne renomme
    /// ni ne supprime ainsi un sous-dossier où il a moins de droits.
    /// </summary>
    static bool PeutAgir(
        RepertoirePartage repertoire,
        IdentiteDossiers identite,
        string chemin,
        bool estDossier,
        Func<DroitsDossier, bool> droitDossier,
        Func<DroitsDossier, bool> droitFichier
    )
    {
        var contenant = CalculDroits.Pour(repertoire, identite, CalculDroits.Parent(chemin));

        if (!estDossier)
        {
            return droitFichier(contenant);
        }

        return droitDossier(contenant) && droitDossier(CalculDroits.Pour(repertoire, identite, chemin));
    }

    public string Rename(string id, IdentiteDossiers identite, string chemin, string nom)
    {
        var repertoire = Find(id, identite);

        if (string.IsNullOrEmpty(chemin))
        {
            throw Inconnu();
        }

        var depart = Resoudre(repertoire, identite, chemin);
        var estDossier = Directory.Exists(depart);

        if (
            !PeutAgir(
                repertoire,
                identite,
                chemin,
                estDossier,
                droits => droits.EditFolders,
                droits => droits.EditFiles
            )
        )
        {
            throw Interdit("de renommer cet élément");
        }

        var destination = Path.Combine(Path.GetDirectoryName(depart)!, CleanName(nom));
        var nouveau = CheminRelatif(repertoire, destination);

        if (Path.Exists(destination))
        {
            throw new RefusException("Ce nom est déjà pris.", 409);
        }

        if (estDossier)
        {
            RenommerDossier(repertoire, depart, destination, chemin, nouveau);
        }
        else
        {
            VerifierExtension(repertoire, Path.GetFileName(destination));

            SurDisque(() =>
            {
                File.Move(depart, destination);
                return true;
            });
        }

        _media.Move(Key(repertoire.Id, chemin), Key(repertoire.Id, nouveau));
        return nouveau;
    }

    /// <summary>
    /// Les règles du dossier le suivent. Elles sont posées sur le nouveau nom avant de renommer : à aucun moment un
    /// dossier réservé ne reprend les droits, plus larges, de celui qui le contient.
    /// </summary>
    void RenommerDossier(
        RepertoirePartage repertoire,
        string depart,
        string destination,
        string ancien,
        string nouveau
    )
    {
        var aRetirer = nouveau;

        CopierRegles(repertoire.Id, ancien, nouveau);

        try
        {
            SurDisque(() =>
            {
                Directory.Move(depart, destination);
                return true;
            });

            aRetirer = ancien;
        }
        finally
        {
            RetirerRegles(repertoire.Id, aRetirer);
        }
    }

    /// <summary>Suppression définitive. Un dossier doit être vide.</summary>
    public void Delete(string id, IdentiteDossiers identite, string chemin)
    {
        var repertoire = Find(id, identite);

        if (string.IsNullOrEmpty(chemin))
        {
            throw Inconnu();
        }

        var entier = Resoudre(repertoire, identite, chemin);
        var estDossier = Directory.Exists(entier);

        if (
            !PeutAgir(
                repertoire,
                identite,
                chemin,
                estDossier,
                droits => droits.DeleteFolders,
                droits => droits.DeleteFiles
            )
        )
        {
            throw Interdit("de supprimer cet élément");
        }

        SurDisque(() =>
        {
            if (!estDossier)
            {
                File.Delete(entier);
                return true;
            }

            if (Directory.EnumerateFileSystemEntries(entier).Any())
            {
                throw new RefusException("Ce dossier n'est pas vide.", 409);
            }

            Directory.Delete(entier);
            return true;
        });

        if (estDossier)
        {
            RetirerRegles(repertoire.Id, chemin);
        }

        _media.Remove(Key(repertoire.Id, chemin));
        _comptages.TryRemove(repertoire.Id, out _);
        _suivi.Oublier(repertoire.Id);
    }
}
