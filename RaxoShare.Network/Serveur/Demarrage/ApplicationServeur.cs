using System.IO.Compression;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

public static class ApplicationServeur
{
    public static readonly string Version = VersionRaxo.Of(typeof(ApplicationServeur).Assembly);

    static readonly string VersionLauncher = VersionRaxo.OfMetadata(
        typeof(ApplicationServeur).Assembly,
        "VersionLauncher"
    );

    static readonly string VersionAndroid = VersionRaxo.OfMetadata(
        typeof(ApplicationServeur).Assembly,
        "VersionAndroid"
    );

    /// <summary>Le même numéro que Version, à comparer aux versions publiées.</summary>
    public static readonly Version Numero = System.Version.Parse(Version);

    const string Cookie = "__Host-raxo";

    public static WebApplication Build(string[] args)
    {
        var constructeur = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                Args = args,
                ContentRootPath = AppContext.BaseDirectory,
                WebRootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot"),
            }
        );

        var configuration = constructeur.Configuration;
        var donnees = configuration["RAXO_DATA"] ?? "/data";
        var bibliotheque = configuration["RAXO_LIBRARY"] ?? "/library";

        // Le backoffice peut remplacer le port et la version de TLS choisis à l'installation.
        var config = new ConfigurationServeur(
            donnees,
            bibliotheque,
            configuration.GetValue("RAXO_PORT", 8443),
            configuration.GetValue("RAXO_TLS12", false),
            configuration["RAXO_STORAGE"],
            CheminsHote.Lire(configuration["RAXO_CHEMINS"])
        );

        var port = config.Network.Port;
        var tls12 = config.Network.Tls12;
        var publications = configuration["RAXO_RELEASES"] ?? "/releases";
        string installateur = Path.Combine(publications, "RaxoShare-Launcher.msi");
        string assistant = Path.Combine(publications, "RaxoShare-Launcher-Setup.exe");
        string apk = Path.Combine(publications, "RaxoShare.apk");

        var certificat = CertificatsServeur.Load(
            donnees,
            configuration["RAXO_HOSTS"] ?? "",
            configuration["RAXO_CERT"],
            configuration["RAXO_CERT_PASSWORD"]
        );

        constructeur.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;

            // En TLS 1.2, le certificat (donc le nom du serveur) circule en clair ; en TLS 1.3, il est chiffré.
            // RAXO_TLS12=true n'est utile que pour un appareil trop ancien pour TLS 1.3 (Windows 10 par exemple).
            options.ListenAnyIP(port, ecoute =>
                ecoute.UseHttps(
                    new TlsHandshakeCallbackOptions
                    {
                        OnConnection = contexte =>
                            ValueTask.FromResult(
                                options
                                    .ApplicationServices.GetRequiredService<ServiceDomaine>()
                                    .Options(contexte.ClientHelloInfo.ServerName)
                            ),
                    }
                )
            );
        });

        constructeur.Services.AddSingleton(config);
        constructeur.Services.AddSingleton<Bibliotheque>();
        constructeur.Services.AddSingleton<DossierJeuxPc>();
        constructeur.Services.AddSingleton<GestionnaireContenu>();
        constructeur.Services.AddSingleton(_ => new JaquettesDessinees(donnees));
        constructeur.Services.AddSingleton(new MagasinVisuels(donnees));
        constructeur.Services.AddSingleton(new Miniatures(donnees));
        constructeur.Services.AddSingleton<GestionnaireRepertoires>();

        constructeur.Services.AddSingleton(services => new GestionnaireEmulateurs(
            donnees,
            services.GetRequiredService<ILogger<GestionnaireEmulateurs>>()
        ));

        constructeur.Services.AddSingleton(services => new CatalogueEmulateurs(
            config,
            donnees,
            services.GetRequiredService<ILogger<CatalogueEmulateurs>>()
        ));

        constructeur.Services.AddSingleton(_ => new DepotReglagesEmulateurs(donnees));
        constructeur.Services.AddSingleton<ReglagesBibliotheque>();
        constructeur.Services.AddSingleton(_ => new ServiceRetroAchievements(donnees));

        constructeur.Services.AddSingleton(services => new ServiceVisuels(
            donnees,
            services.GetRequiredService<MagasinVisuels>(),
            services.GetRequiredService<GestionnaireRepertoires>(),
            services.GetRequiredService<Bibliotheque>(),
            services.GetRequiredService<ILogger<ServiceVisuels>>()
        ));

        constructeur.Services.AddSingleton(new DepotMembres(donnees, config));
        constructeur.Services.AddSingleton(new FichierSecrets(donnees));

        constructeur.Services.AddSingleton(services => new GestionnaireEnvois(
            donnees,
            services.GetRequiredService<DepotMembres>()
        ));

        constructeur.Services.AddSingleton(services => new ServiceVitrine(
            donnees,
            services.GetRequiredService<Bibliotheque>(),
            services.GetRequiredService<GestionnaireRepertoires>(),
            services.GetRequiredService<DepotMembres>()
        ));

        constructeur.Services.AddSingleton<ServiceSauvegardes>();

        // RAXO_ACME : autre autorité de certification, pour les essais.
        constructeur.Services.AddSingleton(services => new ServiceDomaine(
            config,
            donnees,
            certificat,
            tls12,
            configuration["RAXO_ACME"],
            services.GetRequiredService<ILogger<ServiceDomaine>>()
        ));

        constructeur.Services.AddSingleton(_ => new ReleasesGitHub());
        constructeur.Services.AddSingleton<ILanceurInstallation, LanceurInstallation>();

        // RAXO_MISES_A_JOUR=false : le serveur ne contacte jamais GitHub de lui-même.
        constructeur.Services.AddSingleton(services => new ServiceMisesAJour(
            config,
            donnees,
            Numero,
            services.GetRequiredService<ReleasesGitHub>(),
            services.GetRequiredService<ILanceurInstallation>(),
            services.GetRequiredService<ServiceSauvegardes>(),
            configuration.GetValue("RAXO_MISES_A_JOUR", true),
            services.GetRequiredService<ILogger<ServiceMisesAJour>>()
        ));

        constructeur.Services.AddHostedService(services => services.GetRequiredService<ServiceMisesAJour>());
        constructeur.Services.AddHostedService(services => services.GetRequiredService<ServiceDomaine>());
        constructeur.Services.AddHostedService(services => services.GetRequiredService<ServiceSauvegardes>());
        constructeur.Services.AddHostedService<PreparationBibliotheque>();
        constructeur.Services.AddWindowsService(options => options.ServiceName = "RaxoShareServer"); // sans effet hors d'un service Windows

        constructeur.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = 429;

            options.AddPolicy("login", contexte =>
                RateLimitPartition.GetFixedWindowLimiter(
                    contexte.Connection.RemoteIpAddress?.ToString() ?? "",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }
                )
            );
        });

        var app = constructeur.Build();
        var depot = app.Services.GetRequiredService<DepotMembres>();
        var bibliothequeCourante = app.Services.GetRequiredService<Bibliotheque>();
        var domaine = app.Services.GetRequiredService<ServiceDomaine>();

        // Docker remplace l'adresse des appareils par la sienne : impossible alors de distinguer internet du réseau
        // local.
        bool EstLocal(HttpContext contexte) =>
            RoutesAdministration.Container
            || ReseauLocal.Contains(contexte.Connection.RemoteIpAddress)
            || contexte.Connection.RemoteIpAddress?.MapToIPv4().ToString() == domaine.Status.PublicAddress;

        app.Use(
            async (contexte, suivant) =>
            {
                var entetes = contexte.Response.Headers;
                entetes.ContentSecurityPolicy =
                    "default-src 'self'; img-src 'self' data: blob:; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'";
                entetes.XContentTypeOptions = "nosniff";
                entetes["Referrer-Policy"] = "no-referrer";

                if (
                    config.Current.Domain.Hsts
                    && domaine.HasCertificate
                    && contexte.Request.Host.Host.Equals(domaine.Host, StringComparison.OrdinalIgnoreCase)
                )
                {
                    entetes.StrictTransportSecurity = "max-age=15552000";
                }

                await suivant();
            }
        );

        // Refus attendus (droits, saisie) : message clair pour l'utilisateur.
        app.Use(
            async (contexte, suivant) =>
            {
                try
                {
                    await suivant();
                }
                catch (RefusException erreur) when (!contexte.Response.HasStarted)
                {
                    contexte.Response.StatusCode = erreur.Status;
                    await contexte.Response.WriteAsJsonAsync(new ReponseErreur(erreur.Message));
                }
            }
        );

        // Accès depuis internet : le backoffice et la création du premier compte restent sur le réseau local.
        app.Use(
            (contexte, suivant) =>
            {
                var chemin = contexte.Request.Path;

                var admin =
                    chemin.StartsWithSegments("/api/admin")
                    || chemin == "/admin.html"
                    || chemin == "/vitrine.html"
                    || chemin.StartsWithSegments("/backoffice")
                    || chemin.StartsWithSegments("/editeur");

                if (
                    (!chemin.StartsWithSegments("/api/setup") && !(admin && config.Current.Access?.AdminLocal == true))
                    || EstLocal(contexte)
                )
                {
                    return suivant();
                }

                contexte.Response.StatusCode = 403;

                return contexte.Response.WriteAsJsonAsync(
                    new ReponseErreur("Le backoffice est réservé au réseau local du serveur.")
                );
            }
        );

        bool InviteAccepte(HttpContext contexte) => config.Current.Access?.GuestsLocal != true || EstLocal(contexte);

        // Le site ne sert plus que de vitrine et de backoffice. L'ancienne interface reste celle de l'app Android, qui
        // l'affiche elle-même.
        app.Use(
            (contexte, suivant) =>
            {
                if (
                    contexte.Request.Path.Value is not ("/app.html" or "/app")
                    || contexte.Request.Headers.UserAgent.ToString().Contains("RaxoShareAndroid")
                )
                {
                    return suivant();
                }

                contexte.Response.Redirect("/");
                return Task.CompletedTask;
            }
        );

        app.UseRouting();
        app.UseRateLimiter();
        app.UseDefaultFiles();

        app.UseStaticFiles(
            new StaticFileOptions
            {
                OnPrepareResponse = contexte => contexte.Context.Response.Headers.CacheControl = "no-cache",
            }
        );

        void EcrirePage()
        {
            if (configuration["RAXO_PAGE"] is { Length: > 0 } page)
            {
                PageConnexion.Write(
                    page,
                    port,
                    config.Place(Emplacements.LaunchBox),
                    config.Place(Emplacements.Emulators),
                    CertificatsServeur.Fingerprint(certificat),
                    depot.NeedsSetup ? depot.SetupCode : null,
                    config.Current.Domain.Name
                );
            }
        }

        static IResult Refus(string message, int code = 400) =>
            Results.Json(new ReponseErreur(message), statusCode: code);

        app.MapGet("/health", () => "ok");
        app.MapGet("/app", () => Results.Redirect("/app.html"));

        app.MapGet("/api/info", (HttpContext contexte) =>
            new InfosServeur(
                config.Current.Name,
                Version,
                depot.NeedsSetup,
                File.Exists(installateur),
                depot.AllowGuests && InviteAccepte(contexte),
                File.Exists(apk),
                config.Current.Welcome,
                VersionLauncher,
                VersionAndroid
            )
        );

        static IResult Telecharger(string fichier, string type)
        {
            if (File.Exists(fichier))
            {
                return Results.File(fichier, type, Path.GetFileName(fichier), enableRangeProcessing: true);
            }

            return Refus("Installateur non publié sur ce serveur.", 404);
        }

        // Le site propose l'assistant. Les launchers installés se mettent à jour, sans question, avec le .msi.
        app.MapGet("/download/launcher", () =>
        {
            if (File.Exists(assistant))
            {
                return Telecharger(assistant, "application/vnd.microsoft.portable-executable");
            }

            return Telecharger(installateur, "application/x-msi");
        });

        app.MapGet("/download/launcher.msi", () => Telecharger(installateur, "application/x-msi"));
        app.MapGet("/download/android", () => Telecharger(apk, "application/vnd.android.package-archive"));

        // Launcher : le jeton est renvoyé. Navigateur : cookie HttpOnly, que le JavaScript ne voit jamais.
        static IResult Ouvrir(ReponseConnexion reponse, HttpContext contexte)
        {
            if (reponse.DeviceId is not null)
            {
                return Results.Ok(reponse);
            }

            contexte.Response.Cookies.Append(
                Cookie,
                reponse.Token!,
                new CookieOptions
                {
                    HttpOnly = true,
                    Secure = true,
                    SameSite = SameSiteMode.Strict,
                    Path = "/",
                    MaxAge = TimeSpan.FromDays(30),
                }
            );

            return Results.Ok(new ReponseConnexion(null, null));
        }

        var acces = app.MapGroup("/api").RequireRateLimiting("login");

        acces.MapPost("/setup", (DemandeInstallation demande) =>
        {
            depot.Setup(demande);
            EcrirePage();
            return Results.NoContent();
        });

        acces.MapPost("/login", (DemandeConnexion demande, HttpContext contexte) =>
        {
            if (depot.Login(demande) is { } reponse)
            {
                return Ouvrir(reponse, contexte);
            }

            return Refus("Identifiant ou mot de passe incorrect.", 401);
        });

        acces.MapPost("/register", (DemandeInscription demande, HttpContext contexte) =>
            Ouvrir(depot.Register(demande), contexte)
        );

        acces.MapPost("/guest", (DemandeInvite demande, HttpContext contexte) =>
        {
            if (InviteAccepte(contexte))
            {
                return Ouvrir(depot.Guest(demande), contexte);
            }

            return Refus("Les invités ne sont acceptés que sur le réseau local du serveur.", 403);
        });

        var api = app.MapGroup("/api")
            .AddEndpointFilter(
                async (contexte, suivant) =>
                {
                    var contexteCourant = contexte.HttpContext;
                    var accesCourant = contexteCourant.Request.Headers.Authorization.ToString();
                    var jeton = accesCourant.StartsWith("Bearer ", StringComparison.Ordinal) ? accesCourant[7..] : null;

                    if (depot.Authenticate(jeton ?? contexteCourant.Request.Cookies[Cookie]) is not { } session)
                    {
                        return Refus("Connexion requise.", 401);
                    }

                    // Protection CSRF : un autre site ne peut pas ajouter cet en-tête.
                    if (
                        jeton is null
                        && !HttpMethods.IsGet(contexteCourant.Request.Method)
                        && contexteCourant.Request.Headers["X-Raxo"] != "1"
                    )
                    {
                        return Refus("Requête refusée.", 403);
                    }

                    if (session.UserId is null && !InviteAccepte(contexteCourant))
                    {
                        return Refus("Les invités ne sont acceptés que sur le réseau local du serveur.", 403);
                    }

                    // Un compte suspendu peut seulement se déconnecter.
                    if (depot.Suspension(session) is { } motif && contexteCourant.Request.Path != "/api/logout")
                    {
                        return Refus(motif, 403);
                    }

                    contexteCourant.Items["session"] = session;
                    contexteCourant.Response.Headers.CacheControl = "no-store";
                    return await suivant(contexte);
                }
            );

        static SessionCompte Me(HttpContext contexte) => (SessionCompte)contexte.Items["session"]!;

        InfosJeu? Jeu(string id) => bibliothequeCourante.Get().Games.GetValueOrDefault(id)?.Game;

        void ExigerInstallation(HttpContext contexte)
        {
            if (!depot.CanInstall(Me(contexte)))
            {
                throw new RefusException("Connectez-vous avec un compte pour installer des jeux.", 403);
            }
        }

        api.MapGet("/catalog", () => bibliothequeCourante.Get().Catalog);

        api.MapGet("/games/{id}", (string id, HttpContext contexte) =>
        {
            ExigerInstallation(contexte);

            if (!bibliothequeCourante.Get().Games.TryGetValue(id, out var jeu))
            {
                return Refus("Jeu inconnu.", 404);
            }

            return Results.Ok(jeu);
        });

        api.MapGet("/emulators/{id}", (string id, HttpContext contexte) =>
        {
            ExigerInstallation(contexte);

            if (bibliothequeCourante.Get().Emulators.TryGetValue(id, out var emulateur))
            {
                return Results.Ok(emulateur);
            }

            return Refus("Émulateur inconnu.", 404);
        });

        // Réglages partagés : publiés par un administrateur, posés par les launchers à l'installation d'un jeu.
        var reglagesEmulateurs = app.Services.GetRequiredService<DepotReglagesEmulateurs>();
        var reglagesDistribues = app.Services.GetRequiredService<ReglagesBibliotheque>();

        api.MapGet("/emulator-settings", () => reglagesDistribues.List());

        api.MapGet("/emulator-settings/{id}", (string id, HttpContext contexte) =>
        {
            ExigerInstallation(contexte);

            if (
                bibliothequeCourante.Get().Emulators.ContainsKey(id)
                && reglagesDistribues.Get(id) is { } reglages
            )
            {
                return Results.Ok(reglages);
            }

            return Refus("Aucun réglage partagé pour cet émulateur.", 404);
        });

        api.MapPut("/emulator-settings/{id}", (
            string id,
            bool? auto,
            DemandeReglagesEmulateur demande,
            HttpContext contexte
        ) =>
        {
            depot.Require(Me(contexte), Roles.Admin);

            if (!bibliothequeCourante.Get().Emulators.TryGetValue(id, out var emulateur))
            {
                return Refus("Émulateur inconnu.", 404);
            }

            // Les mises à jour automatiques rempliraient le journal : seul le premier envoi y figure.
            var aNoter = auto != true || reglagesEmulateurs.Get(id) is null;
            reglagesEmulateurs.Set(id, demande);

            if (aNoter)
            {
                depot.Note(Me(contexte), $"a partagé ses réglages de {emulateur.Emulator.Title}");
            }

            return Results.NoContent();
        });

        api.MapGet("/emulator-settings/{id}/bios/{empreinte}", (string id, string empreinte, HttpContext contexte) =>
        {
            ExigerInstallation(contexte);

            if (
                bibliothequeCourante.Get().Emulators.ContainsKey(id)
                && reglagesEmulateurs.FindBios(id, empreinte) is { } fichier
            )
            {
                return Results.File(fichier, "application/octet-stream");
            }

            return Refus("BIOS inconnu.", 404);
        });

        api.MapPut("/emulator-settings/{id}/bios/{empreinte}", async (
            string id,
            string empreinte,
            HttpContext contexte
        ) =>
        {
            depot.Require(Me(contexte), Roles.Admin);

            if (!bibliothequeCourante.Get().Emulators.ContainsKey(id))
            {
                return Refus("Émulateur inconnu.", 404);
            }

            await reglagesEmulateurs.AddBiosAsync(empreinte, contexte.Request.Body, contexte.RequestAborted);
            return Results.NoContent();
        });

        api.MapDelete("/emulator-settings/{id}", (string id, HttpContext contexte) =>
        {
            depot.Require(Me(contexte), Roles.Admin);

            if (reglagesEmulateurs.Remove(id))
            {
                var titre = bibliothequeCourante.Get().Emulators.GetValueOrDefault(id)?.Emulator.Title ?? id;
                depot.Note(Me(contexte), $"a retiré les réglages partagés de {titre}");
            }

            return Results.NoContent();
        });

        var miniatures = app.Services.GetRequiredService<Miniatures>();

        // w : version réduite, pour les pages qui montrent beaucoup d'images. Sans w, le fichier d'origine.
        async Task<IResult> Image(
            string? fichier,
            HttpContext contexte,
            int? largeurCourante = null,
            bool transparent = false
        )
        {
            if (fichier is null)
            {
                return Results.NotFound();
            }

            if (largeurCourante is { } largeur)
            {
                fichier = await miniatures.GetAsync(fichier, largeur, contexte.RequestAborted, transparent) ?? fichier;
            }

            contexte.Response.Headers.CacheControl = "private, max-age=86400";

            string type = Path.GetExtension(fichier).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".webp" => "image/webp",
                _ => "image/jpeg",
            };

            return Results.File(fichier, type);
        }

        api.MapGet("/games/{id}/cover", (string id, int? w, HttpContext contexte) =>
            Image(bibliothequeCourante.Get().Covers.GetValueOrDefault(id), contexte, w)
        );

        // Le nom est cherché dans l'index : ce n'est jamais un chemin.
        api.MapGet("/games/{id}/art/{name}", (string id, string name, int? w, HttpContext contexte) =>
        {
            // La vidéo et la notice ne sont pas des images : elles ont leur propre adresse.
            string? fichier;

            if (name is ImagesJeu.Video or ImagesJeu.Manual)
            {
                fichier = null;
            }
            else
            {
                fichier = bibliothequeCourante.Get().Art.GetValueOrDefault((id, name));
            }

            return Image(fichier, contexte, w, transparent: name == ImagesJeu.Logo);
        });

        // Vidéo et notice : lues par le launcher avec les programmes du PC.
        api.MapGet("/games/{id}/{kind:regex(^(video|manual)$)}", (string id, string kind, HttpContext contexte) =>
        {
            if (bibliothequeCourante.Get().Art.GetValueOrDefault((id, kind)) is not { } chemin)
            {
                return Refus("Fichier absent de la bibliothèque.", 404);
            }

            var extension = Path.GetExtension(chemin).ToLowerInvariant();

            return Results.File(
                chemin,
                extension == ".pdf" ? "application/pdf" : "application/octet-stream",
                kind + extension,
                enableRangeProcessing: true
            );
        });

        // Seuls les fichiers cités dans un manifeste sont accessibles : aucun chemin libre.
        api.MapGet("/files", (string path, HttpContext contexte) =>
        {
            ExigerInstallation(contexte);

            if (bibliothequeCourante.Get().Files.TryGetValue(path, out var chemin))
            {
                return Results.File(chemin, "application/octet-stream", enableRangeProcessing: true);
            }

            return Refus("Fichier inconnu.", 404);
        });

        // Téléchargement direct depuis le navigateur, sans launcher.
        api.MapGet("/games/{id}/zip", (string id, bool? emulator, HttpContext contexte) =>
        {
            ExigerInstallation(contexte);

            var instantane = bibliothequeCourante.Get();

            if (!instantane.Games.TryGetValue(id, out var jeu))
            {
                return Refus("Jeu inconnu.", 404);
            }

            var liste = jeu.Files.AsEnumerable();

            if (
                emulator == true
                && jeu.Launch is { } parametres
                && instantane.Emulators.TryGetValue(parametres.EmulatorId, out var emulateur)
            )
            {
                liste = liste.Concat(emulateur.Files);
            }

            contexte.Features.Get<IHttpBodyControlFeature>()!.AllowSynchronousIO = true; // écriture de l'index du zip

            return Results.Stream(
                async corps =>
                {
                    using var zip = new ZipArchive(corps, ZipArchiveMode.Create, leaveOpen: true);

                    foreach (var fichier in liste.DistinctBy(fichierCourant => fichierCourant.Path))
                    {
                        await using var entree = File.OpenRead(instantane.Files[fichier.Path]);
                        await using var sortie = zip.CreateEntry(fichier.Path, CompressionLevel.NoCompression).Open();
                        await entree.CopyToAsync(sortie, 1 << 20, contexte.RequestAborted);
                    }
                },
                "application/zip",
                jeu.Game.Title + ".zip"
            );
        });

        api.MapPost("/logout", (HttpContext contexte) =>
        {
            depot.Logout(Me(contexte));
            contexte.Response.Cookies.Delete(Cookie, new CookieOptions { Secure = true, Path = "/" });
            return Results.NoContent();
        });

        api.MapGet("/devices", (HttpContext contexte) => depot.Devices(Me(contexte)));

        api.MapDelete("/devices/{id}", (string id, HttpContext contexte) =>
        {
            depot.RemoveDevice(Me(contexte), id);
            return Results.NoContent();
        });

        api.MapPost("/devices/{id}/commands", (string id, DemandeCommande demande, HttpContext contexte) =>
        {
            if (!TypesCommande.All.Contains(demande.Kind))
            {
                return Refus("Commande inconnue.");
            }

            if (demande.Kind == TypesCommande.Install)
            {
                ExigerInstallation(contexte);

                if (Jeu(demande.GameId) is not { } voulu)
                {
                    return Refus("Jeu inconnu.", 404);
                }
            }

            depot.Send(Me(contexte), id, demande);
            return Results.NoContent();
        });

        // Communauté et profils.
        api.MapGet("/me", (HttpContext contexte) => depot.Me(Me(contexte)));

        api.MapPost("/me/login", (DemandeIdentifiant demande, HttpContext contexte) =>
            {
                depot.ChangeLogin(Me(contexte), demande);
                return Results.NoContent();
            })
            .RequireRateLimiting("login");

        api.MapPost("/me/password", (DemandeMotDePasse demande, HttpContext contexte) =>
        {
            depot.ChangePassword(Me(contexte), demande);
            return Results.NoContent();
        });

        api.MapGet("/community", () => depot.Community(bibliothequeCourante.Title));

        api.MapGet("/users/{id}", (string id, HttpContext contexte) =>
            depot.Profile(Me(contexte), id, bibliothequeCourante.Title)
        );

        api.MapPut("/me/profile", (ModificationProfil modification, HttpContext contexte) =>
        {
            depot.Edit(Me(contexte), modification);
            return Results.NoContent();
        });

        api.MapPut("/me/theme", (DemandeTheme demande, HttpContext contexte) =>
        {
            depot.SetTheme(Me(contexte), demande.Theme);
            return Results.NoContent();
        });

        api.MapPut("/me/{image}", async (string image, HttpContext contexte) =>
        {
            if (image is "avatar" or "banner")
            {
                return Results.Ok(
                    new ReponseMedia(depot.SetImage(Me(contexte), image == "banner", await Body(contexte)))
                );
            }

            return Results.NotFound();
        });

        api.MapDelete("/me/{image}", (string image, HttpContext contexte) =>
        {
            if (image is not ("avatar" or "banner"))
            {
                return Results.NotFound();
            }

            depot.SetImage(Me(contexte), image == "banner", null);
            return Results.NoContent();
        });

        api.MapPost("/me/captures", async (string? game, string? caption, HttpContext contexte) =>
            Results.Ok(
                new ReponseMedia(
                    depot.AddCapture(Me(contexte), await Body(contexte), game is null ? null : Jeu(game), caption)
                )
            )
        );

        api.MapDelete("/me/captures/{media}", (string media, HttpContext contexte) =>
        {
            depot.RemoveCapture(Me(contexte), media);
            return Results.NoContent();
        });

        api.MapGet("/media/{name}", (string name, HttpContext contexte) =>
        {
            if (depot.MediaPath(name) is not { } chemin)
            {
                return Results.NotFound();
            }

            contexte.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            return Results.File(chemin, name.EndsWith("png") ? "image/png" : "image/jpeg");
        });

        // Modération (modérateurs et plus) et backoffice (administrateurs et fondateurs). Les droits sont vérifiés dans
        // StoreAdmin.
        api.MapDelete("/users/{id}/captures/{media}", (string id, string media, HttpContext contexte) =>
        {
            depot.ModerateCapture(Me(contexte), id, media);
            return Results.NoContent();
        });

        api.MapDelete("/users/{id}/profile/{part}", (string id, string part, HttpContext contexte) =>
        {
            depot.ModerateProfile(Me(contexte), id, part);
            return Results.NoContent();
        });

        api.MapPut("/users/{id}/suspension", (string id, DemandeSuspension demande, HttpContext contexte) =>
        {
            depot.Suspend(Me(contexte), id, demande.Hours);
            return Results.NoContent();
        });

        api.MapDelete("/users/{id}/suspension", (string id, HttpContext contexte) =>
        {
            depot.Unsuspend(Me(contexte), id);
            return Results.NoContent();
        });

        api.MapGet("/admin", (HttpContext contexte) => depot.Admin(Me(contexte)));
        api.MapGet("/admin/log", (HttpContext contexte) => depot.AdminLog(Me(contexte)));

        api.MapPut("/admin", (ReglagesAdministration reglages, HttpContext contexte) =>
        {
            depot.SetAdmin(Me(contexte), reglages);
            return Results.NoContent();
        });

        api.MapPost("/admin/invite", (HttpContext contexte) =>
        {
            depot.RenewInvite(Me(contexte));
            return depot.Admin(Me(contexte));
        });

        api.MapPut("/admin/users/{id}/role", (string id, DemandeRole demande, HttpContext contexte) =>
        {
            depot.SetRole(Me(contexte), id, demande.Role);
            return Results.NoContent();
        });

        api.MapDelete("/admin/users/{id}", (string id, HttpContext contexte) =>
        {
            depot.RemoveUser(Me(contexte), id);
            return Results.NoContent();
        });

        // Forums, messages privés et signalements.
        api.MapGet("/forums", (HttpContext contexte) => depot.Forums(Me(contexte)));

        api.MapGet("/forums/{id}", (string id, int? page, HttpContext contexte) =>
            depot.Topics(Me(contexte), id, page ?? 1)
        );

        api.MapPost("/forums/{id}/topics", (string id, DemandeSujet demande, HttpContext contexte) =>
            depot.CreateTopic(Me(contexte), id, demande)
        );

        api.MapGet("/topics/{id}", (string id, int? page, HttpContext contexte) =>
            depot.ReadTopic(Me(contexte), id, page ?? 0)
        );

        api.MapPost("/topics/{id}/posts", (string id, DemandeTexte demande, HttpContext contexte) =>
            depot.Reply(Me(contexte), id, demande)
        );

        api.MapPut("/topics/{id}", (string id, ModificationSujet modification, HttpContext contexte) =>
        {
            depot.EditTopic(Me(contexte), id, modification);
            return Results.NoContent();
        });

        api.MapPut("/posts/{id}", (string id, DemandeTexte demande, HttpContext contexte) =>
        {
            depot.EditPost(Me(contexte), id, demande);
            return Results.NoContent();
        });

        api.MapDelete("/posts/{id}", (string id, HttpContext contexte) =>
        {
            depot.DeletePost(Me(contexte), id);
            return Results.NoContent();
        });

        api.MapGet("/messages", (HttpContext contexte) => depot.Conversations(Me(contexte)));
        api.MapGet("/messages/{id}", (string id, HttpContext contexte) => depot.Conversation(Me(contexte), id));

        api.MapPost("/messages/{id}", (string id, DemandeTexte demande, HttpContext contexte) =>
            depot.SendMessage(Me(contexte), id, demande)
        );

        api.MapPost("/reports", (DemandeSignalement demande, HttpContext contexte) =>
        {
            depot.Report(Me(contexte), demande);
            return Results.NoContent();
        });

        api.MapGet("/reports", (HttpContext contexte) => depot.Reports(Me(contexte)));

        api.MapDelete("/reports/{id}", (string id, bool? remove, HttpContext contexte) =>
        {
            depot.CloseReport(Me(contexte), id, remove == true);
            return Results.NoContent();
        });

        RoutesAdministration.Map(api, app.Services, new(port, tls12, CertificatsServeur.Fingerprint(certificat)), Me);

        RoutesRepertoires.Map(api, app.Services, Me);
        RoutesServices.Map(api, app.Services, Me);
        RoutesEmulateurs.Map(api, app.Services, Me);
        RoutesEnvois.Map(api, app.Services, Me);
        RoutesJeuxPc.Map(api, app.Services, Me);
        RoutesContenu.Map(api, app.Services, Me);
        RoutesVitrine.Map(api, app.Services, Me);

        // Réservé aux launchers.
        api.MapGet("/agent/commands", async (HttpContext contexte) =>
        {
            if (Me(contexte).DeviceId is { } id)
            {
                return Results.Ok(await depot.WaitCommands(id, TimeSpan.FromSeconds(25), contexte.RequestAborted));
            }

            return Refus("Réservé aux launchers.", 403);
        });

        api.MapPost("/agent/ack", (DemandeAccuse demande, HttpContext contexte) =>
        {
            if (Me(contexte).DeviceId is { } id)
            {
                depot.Ack(id, demande.Ids);
            }

            return Results.NoContent();
        });

        api.MapPost("/agent/state", (EtatAppareil etat, HttpContext contexte) =>
        {
            if (Me(contexte).DeviceId is { } id)
            {
                depot.Report(id, etat);
            }

            return Results.NoContent();
        });

        api.MapPost("/agent/sessions", (List<Partie> liste, HttpContext contexte) =>
        {
            depot.Record(Me(contexte), liste, Jeu);
            return Results.NoContent();
        });

        app.Logger.LogInformation(
            "Empreinte du certificat (SHA-256) : {Fp}",
            CertificatsServeur.Fingerprint(certificat)
        );

        if (depot.NeedsSetup)
        {
            app.Logger.LogWarning("Aucun compte. Code d'installation : {Code}", depot.SetupCode);
        }

        EcrirePage();
        return app;
    }

    /// <summary>Lit une image envoyée telle quelle, sans dépasser la taille permise.</summary>
    internal static async Task<byte[]> Body(HttpContext contexte)
    {
        var donnees = new MemoryStream();
        var tampon = new byte[1 << 16];

        for (int lus; (lus = await contexte.Request.Body.ReadAsync(tampon, contexte.RequestAborted)) > 0; )
        {
            if (donnees.Length + lus > DepotMembres.MaxImageBytes)
            {
                throw new RefusException("Image trop lourde (8 Mo au maximum).", 413);
            }

            donnees.Write(tampon, 0, lus);
        }

        return donnees.ToArray();
    }
}
