using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Hosting.WindowsServices;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Backoffice : état du serveur, emplacements, réseau, sauvegardes, communauté et comptes.
/// Lecture pour les administrateurs ; les réglages du serveur sont réservés aux fondateurs.</summary>
public static class RoutesAdministration
{
    public sealed record Running(int Port, bool Tls12, string Fingerprint);

    static readonly DateTimeOffset Demarrage = DateTimeOffset.UtcNow;
    static bool Service => OperatingSystem.IsWindows() && WindowsServiceHelpers.IsWindowsService();
    public static bool Container => Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true";

    public static void Map(
        RouteGroupBuilder api,
        IServiceProvider services,
        Running enCours,
        Func<HttpContext, SessionCompte> sessionDe
    )
    {
        var depot = services.GetRequiredService<DepotMembres>();
        var config = services.GetRequiredService<ConfigurationServeur>();
        var bibliotheque = services.GetRequiredService<Bibliotheque>();
        var sauvegardes = services.GetRequiredService<ServiceSauvegardes>();
        var misesAJour = services.GetRequiredService<ServiceMisesAJour>();

        var admin = api.MapGroup("/admin");

        void Fondateur(HttpContext contexte) => depot.Require(sessionDe(contexte), Roles.Founder);

        admin.MapGet("/status", (HttpContext contexte) =>
        {
            var administration = depot.Admin(sessionDe(contexte));
            Catalogue? catalogue = null;
            string? probleme = null;

            try
            {
                catalogue = bibliotheque.Get().Catalog;
            }
            catch (Exception erreur)
                when (erreur is RefusException or IOException or UnauthorizedAccessException or System.Xml.XmlException)
            {
                probleme = erreur.Message;
            }

            var voulu = config.WantedNetwork;
            var miseAJour = misesAJour.Status;

            string hebergement;

            if (Service)
            {
                hebergement = "Service Windows";
            }
            else if (Container)
            {
                hebergement = "Docker";
            }
            else
            {
                hebergement = "Programme";
            }

            long tailleTotale;

            if (catalogue is null)
            {
                tailleTotale = 0;
            }
            else
            {
                tailleTotale =
                    catalogue.Games.Sum(jeu => jeu.Size) + catalogue.Emulators.Sum(emulateur => emulateur.Size);
            }

            return new EtatServeur(
                ApplicationServeur.Version,
                Demarrage,
                hebergement,
                enCours.Port,
                enCours.Tls12,
                !Container,
                voulu != config.Network,
                enCours.Fingerprint,
                [
                    .. (config.Current.Domain.Name is { Length: > 0 } propre ? new[] { propre } : [])
                        .Concat(Container ? [] : PageConnexion.Names())
                        .Select(nom => $"https://{nom}:{enCours.Port}"),
                ],
                catalogue?.Games.Count ?? 0,
                catalogue?.Emulators.Count ?? 0,
                tailleTotale,
                probleme,
                administration.Users.Count,
                administration.Users.Count(membre => membre.Online),
                Disques(config),
                sauvegardes.Status,
                depot.Reports(sessionDe(contexte)).Count,
                administration.CanEditSettings,
                services.GetRequiredService<ServiceDomaine>().Status.Error,
                administration.Users.First(membre => membre.Id == sessionDe(contexte).UserId).Login,
                miseAJour.Available,
                miseAJour.Error,
                miseAJour.CanInstall,
                miseAJour.Running
            );
        });

        admin.MapPut("/identity", (ReglagesIdentite identite, HttpContext contexte) =>
        {
            Fondateur(contexte);
            var nom = (identite.Name ?? "").Trim();
            var accueil = (identite.Welcome ?? "").Trim();

            if (nom.Length is 0 or > 40 || accueil.Length > 300)
            {
                throw new RefusException("Nom (40 caractères) ou message d'accueil (300 caractères) incorrect.");
            }

            config.Update(donnees => donnees with { Name = nom, Welcome = accueil });
            depot.Note(sessionDe(contexte), "a modifié la présentation du serveur");
            return Results.NoContent();
        });

        // ---------- emplacements ----------
        admin.MapGet("/places", (HttpContext contexte) =>
        {
            depot.Require(sessionDe(contexte), Roles.Admin);
            return config.List();
        });

        admin.MapPut("/places/{id}", (string id, DemandeEmplacement demande, HttpContext contexte) =>
        {
            depot.SetPlace(sessionDe(contexte), id, demande.Path);
            return config.List();
        });

        admin.MapGet("/folders", (string? path, HttpContext contexte) =>
        {
            Fondateur(contexte);
            return config.Browse(path);
        });

        // ---------- réseau ----------
        admin.MapPut("/network", (ReglagesReseau reseau, HttpContext contexte) =>
        {
            Fondateur(contexte);

            // Docker publie le port à la création du conteneur : le serveur ne peut pas le changer lui-même.
            if (Container && reseau.Port != enCours.Port)
            {
                throw new RefusException("Avec Docker, le port se règle par RAXO_PORT dans le fichier .env.");
            }

            if (reseau.Port is < 1 or > 65535)
            {
                throw new RefusException("Port incorrect (1 à 65535).");
            }

            if (reseau.Port != enCours.Port && !EstLibre(reseau.Port))
            {
                throw new RefusException("Ce port est déjà utilisé par un autre programme, ou réservé par Windows.");
            }

            config.SetNetwork(reseau);

            depot.Note(
                sessionDe(contexte),
                $"a réglé le réseau : port {reseau.Port}, {(reseau.Tls12 ? "TLS 1.2 accepté" : "TLS 1.3 seulement")}"
            );

            return Results.NoContent();
        });

        admin.MapPost("/restart", (HttpContext contexte) =>
        {
            Fondateur(contexte);

            if (!Service && !Container)
            {
                throw new RefusException("Ce serveur a été lancé à la main : relancez-le vous-même.");
            }

            depot.Note(sessionDe(contexte), "a redémarré le serveur");
            // Un code d'erreur demande à Windows (ou à Docker) de relancer le serveur.
            _ = Task.Delay(700).ContinueWith(_ => Environment.Exit(3));
            return Results.NoContent();
        });

        // ---------- nom de domaine et sécurité ----------
        var domaine = services.GetRequiredService<ServiceDomaine>();

        InfosDomaine Domaine() =>
            new(
                config.Current.Domain,
                config.Current.Access,
                domaine.Status,
                [
                    .. domaine
                        .Secrets.Read()
                        .Keys.Where(cle =>
                            FournisseurDns.All.Any(fournisseur =>
                                fournisseur.Keys.Any(cleCourante => cleCourante.Id == cle)
                            )
                        ),
                ],
                enCours.Port,
                !Container,
                !Container,
                domaine.Secrets.Read().ContainsKey(FichierSecrets.BackupKey)
            );

        admin.MapGet("/domain", (HttpContext contexte) =>
        {
            depot.Require(sessionDe(contexte), Roles.Admin);
            return Domaine();
        });

        admin.MapGet("/domain/providers", (HttpContext contexte) =>
        {
            depot.Require(sessionDe(contexte), Roles.Admin);
            return FournisseurDns.All;
        });

        admin.MapPut("/domain", async (DemandeDomaine demande, HttpContext contexte) =>
        {
            Fondateur(contexte);

            if (demande.Settings is null)
            {
                throw new RefusException("Réglages absents.");
            }

            var domaineCourant = demande.Settings with { Name = "", Provider = demande.Settings.Provider ?? "" };

            var saisies = demande
                .Keys?.Where(paire => !string.IsNullOrWhiteSpace(paire.Value))
                .ToDictionary(paire => paire.Key, paire => paire.Value.Trim())
                ?? [];

            if (!string.IsNullOrWhiteSpace(demande.Settings.Name))
            {
                domaineCourant = domaineCourant with
                {
                    Name = ReglagesDomaine.Clean(demande.Settings.Name)
                        ?? throw new RefusException("Nom de domaine incorrect. Exemple : jeux.mondomaine.fr"),
                };

                var infos = FournisseurDns.Info(domaineCourant.Provider)
                    ?? throw new RefusException("Choisissez un fournisseur.");

                if (saisies.Keys.Except(infos.Keys.Select(cle => cle.Id)).Any())
                {
                    throw new RefusException("Clé inconnue pour ce fournisseur.");
                }

                if (domaineCourant.Certificate && !domaineCourant.TermsAccepted)
                {
                    throw new RefusException("Acceptez les conditions de Let's Encrypt pour obtenir le certificat.");
                }

                if (
                    domaineCourant.Certificate
                    && !infos.Automatic
                    && Container
                )
                {
                    throw new RefusException(
                        "Avec Docker, le certificat automatique demande un fournisseur de la liste."
                    );
                }

                // Vérifié avant d'enregistrer : une clé fausse est signalée tout de suite.
                try
                {
                    using var fournisseurDns = domaine.OpenProvider(
                        domaineCourant.Provider,
                        domaine
                            .Secrets
                            .Read()
                            .Concat(saisies)
                            .GroupBy(paire => paire.Key)
                            .ToDictionary(groupe => groupe.Key, groupe => groupe.Last().Value)
                    );

                    if (fournisseurDns is not null)
                    {
                        await fournisseurDns.CheckAsync(domaineCourant.Name, contexte.RequestAborted);
                    }
                }
                catch (DomaineException erreur)
                {
                    throw new RefusException(erreur.Message);
                }
            }

            // Les clés des autres fournisseurs ne servent plus : elles sont effacées.
            HashSet<string> garder;

            if (domaineCourant.Name == "")
            {
                garder = [];
            }
            else
            {
                garder = FournisseurDns
                    .Info(domaineCourant.Provider)!
                    .Keys
                    .Select(cle => cle.Id)
                    .ToHashSet();
            }

            domaine.Secrets.Write([
                .. saisies.Select(paire => (paire.Key, (string?)paire.Value)),
                .. FournisseurDns
                    .All
                    .SelectMany(fournisseur => fournisseur.Keys)
                    .Where(cle => !garder.Contains(cle.Id))
                    .Select(cle => (cle.Id, (string?)null)),
            ]);

            config.Update(donnees => donnees with { Domain = domaineCourant, Access = demande.Access });

            string action;

            if (domaineCourant.Name == "")
            {
                action = "a retiré le nom de domaine";
            }
            else
            {
                action = $"a réglé le nom de domaine {domaineCourant.Name}";
            }

            depot.Note(sessionDe(contexte), action);

            domaine.Wake();
            return Domaine();
        });

        admin.MapPost("/domain/retry", (HttpContext contexte) =>
        {
            Fondateur(contexte);
            domaine.Wake();
            return Results.NoContent();
        });

        // ---------- sauvegardes ----------
        admin.MapPut("/backups/password", (DemandeMotDePasseSauvegarde demande, HttpContext contexte) =>
        {
            Fondateur(contexte);

            if (demande.Password is { Length: < FichierChiffre.MinPassword })
            {
                throw new RefusException("Le mot de passe doit contenir au moins 10 caractères.");
            }

            domaine.Secrets.SetBackupPassword(demande.Password);

            string action;

            if (demande.Password is null)
            {
                action = "a arrêté le chiffrement des sauvegardes";
            }
            else
            {
                action = "a changé le mot de passe des sauvegardes";
            }

            depot.Note(sessionDe(contexte), action);

            return Results.NoContent();
        });

        admin.MapGet("/backups", (HttpContext contexte) =>
        {
            depot.Require(sessionDe(contexte), Roles.Admin);
            return sauvegardes.Info();
        });

        admin.MapPut("/backups", (PlanSauvegarde plan, HttpContext contexte) =>
        {
            Fondateur(contexte);
            sauvegardes.SetPlan(plan);
            depot.Note(sessionDe(contexte), "a modifié la sauvegarde automatique");
            return Results.NoContent();
        });

        admin.MapPost("/backups", (HttpContext contexte) =>
        {
            depot.Require(sessionDe(contexte), Roles.Admin);
            sauvegardes.Start();
            depot.Note(sessionDe(contexte), "a lancé une sauvegarde");
            return Results.NoContent();
        });

        admin.MapPost("/backups/cancel", (HttpContext contexte) =>
        {
            depot.Require(sessionDe(contexte), Roles.Admin);
            sauvegardes.Cancel();
            return Results.NoContent();
        });

        // Une sauvegarde contient les comptes et les messages privés : fondateurs seulement.
        admin.MapGet("/backups/{name}", (string name, HttpContext contexte) =>
        {
            Fondateur(contexte);
            return Results.File(sauvegardes.Find(name), "application/octet-stream", name);
        });

        admin.MapDelete("/backups/{name}", (string name, HttpContext contexte) =>
        {
            Fondateur(contexte);
            sauvegardes.Delete(name);
            depot.Note(sessionDe(contexte), $"a supprimé la sauvegarde {name}");
            return Results.NoContent();
        });

        admin.MapPost("/backups/{name}/restore", (string name, DemandeRestauration? demande, HttpContext contexte) =>
        {
            Fondateur(contexte);

            sauvegardes.Restore(name, demande?.Password, () =>
                depot.Note(sessionDe(contexte), $"a restauré la sauvegarde {name}")
            );

            return Results.NoContent();
        });

        // ---------- mises à jour ----------
        admin.MapGet("/updates", (HttpContext contexte) =>
        {
            depot.Require(sessionDe(contexte), Roles.Admin);
            misesAJour.DetectFailure();
            return misesAJour.Status;
        });

        admin.MapPut("/updates", (PlanMiseAJour plan, HttpContext contexte) =>
        {
            Fondateur(contexte);
            misesAJour.SetPlan(plan);
            depot.Note(sessionDe(contexte), "a réglé les mises à jour automatiques");
            return Results.NoContent();
        });

        admin.MapPost("/updates/check", async (HttpContext contexte) =>
        {
            depot.Require(sessionDe(contexte), Roles.Admin);
            await misesAJour.CheckAsync(contexte.RequestAborted);
            return misesAJour.Status;
        });

        admin.MapPost("/updates/install", (HttpContext contexte) =>
        {
            Fondateur(contexte);
            misesAJour.Install();
            depot.Note(sessionDe(contexte), "a lancé la mise à jour du serveur");
            return Results.NoContent();
        });

        // ---------- communauté ----------
        admin.MapGet("/community", (HttpContext contexte) => depot.CommunityAdmin(sessionDe(contexte)));

        admin.MapPut("/community", (ReglagesCommunaute reglages, HttpContext contexte) =>
        {
            depot.SetCommunity(sessionDe(contexte), reglages);
            return Results.NoContent();
        });

        admin.MapPost("/forums", (ModificationForum modification, HttpContext contexte) =>
            depot.SaveForum(sessionDe(contexte), null, modification)
        );

        admin.MapPut("/forums/{id}", (string id, ModificationForum modification, HttpContext contexte) =>
            depot.SaveForum(sessionDe(contexte), id, modification)
        );

        admin.MapPost("/forums/{id}/move", (string id, int way, HttpContext contexte) =>
        {
            depot.MoveForum(sessionDe(contexte), id, way);
            return Results.NoContent();
        });

        admin.MapDelete("/forums/{id}", (string id, HttpContext contexte) =>
        {
            depot.DeleteForum(sessionDe(contexte), id);
            return Results.NoContent();
        });

        // ---------- rôles ----------
        admin.MapGet("/roles", (HttpContext contexte) => depot.RolesAdmin(sessionDe(contexte)));

        admin.MapPost("/roles", (ModificationRole modification, HttpContext contexte) =>
            depot.SaveRole(sessionDe(contexte), null, modification)
        );

        admin.MapPut("/roles/{id}", (string id, ModificationRole modification, HttpContext contexte) =>
            depot.SaveRole(sessionDe(contexte), id, modification)
        );

        admin.MapDelete("/roles/{id}", (string id, HttpContext contexte) =>
        {
            depot.DeleteRole(sessionDe(contexte), id);
            return Results.NoContent();
        });

        // ---------- base de données ----------
        admin.MapGet("/database", (HttpContext contexte) => depot.Database(sessionDe(contexte)));

        admin.MapDelete("/database/{part}", (string part, HttpContext contexte) =>
        {
            depot.ClearDatabase(sessionDe(contexte), part);
            return Results.NoContent();
        });

        admin.MapDelete("/devices/{id}", (string id, HttpContext contexte) =>
        {
            depot.DisconnectDevice(sessionDe(contexte), id);
            return Results.NoContent();
        });

        admin.MapGet("/users/{id}", (string id, HttpContext contexte) => depot.Account(sessionDe(contexte), id));

        admin.MapPut("/users/{id}", (string id, ModificationCompte modification, HttpContext contexte) =>
        {
            depot.EditAccount(sessionDe(contexte), id, modification);
            return Results.NoContent();
        });

        admin.MapPut("/users/{id}/games/{game}", (
            string id,
            string game,
            DemandeTempsDeJeu demande,
            HttpContext contexte
        ) =>
        {
            depot.SetPlayTime(sessionDe(contexte), id, game, demande.Seconds);
            return Results.NoContent();
        });

        // ---------- comptes ----------
        admin.MapPost("/users", (DemandeNouveauCompte demande, HttpContext contexte) =>
        {
            depot.AddUser(sessionDe(contexte), demande);
            return Results.NoContent();
        });

        admin.MapPut("/users/{id}/password", (string id, DemandeNouveauMotDePasse demande, HttpContext contexte) =>
        {
            depot.ResetPassword(sessionDe(contexte), id, demande.Password);
            return Results.NoContent();
        });
    }

    static bool EstLibre(int port)
    {
        try
        {
            using var ecouteur = new TcpListener(IPAddress.IPv6Any, port);
            ecouteur.Server.DualMode = true;
            ecouteur.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    /// <summary>Disques qui contiennent les dossiers du serveur, sans doublon.</summary>
    static List<InfosDisque> Disques(ConfigurationServeur config)
    {
        var liste = new List<InfosDisque>();

        foreach (var chemin in Emplacements.All.Select(config.Place).Where(cheminCourant => cheminCourant != ""))
        {
            if (config.CheminsHote.EstIntermediaire(chemin))
            {
                continue;
            }

            try
            {
                var disque = new DriveInfo(OperatingSystem.IsWindows() ? Path.GetPathRoot(chemin)! : chemin);

                if (
                    liste.All(disqueCourant =>
                    {
                        if (OperatingSystem.IsWindows())
                        {
                            return disqueCourant.Name != disque.Name;
                        }

                        return (disqueCourant.Total, disqueCourant.Free)
                            != (disque.TotalSize, disque.AvailableFreeSpace);
                    })
                )
                {
                    liste.Add(new(config.CheminsHote.Disque(disque.Name), disque.AvailableFreeSpace, disque.TotalSize));
                }
            }
            catch (Exception erreur) when (erreur is IOException or ArgumentException or UnauthorizedAccessException)
            {
                // disque absent ou partage réseau
            }
        }

        return liste;
    }
}
