using System.IO.Compression;
using Microsoft.AspNetCore.Http.Features;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Dossiers partagés (membres) et leur administration, avec les services de visuels.</summary>
public static class RoutesRepertoires
{
    /// <summary>
    /// Seuls ces types s'affichent dans le navigateur. Tout le reste se télécharge : une page web déposée ici ne peut
    /// pas s'exécuter.
    /// </summary>
    static string? ValeurAffichee(string nom) =>
        Path.GetExtension(nom).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".mp4" or ".m4v" => "video/mp4",
            ".webm" => "video/webm",
            ".mp3" => "audio/mpeg",
            ".m4a" => "audio/mp4",
            ".ogg" or ".opus" => "audio/ogg",
            ".flac" => "audio/flac",
            ".wav" => "audio/wav",
            _ => null,
        };

    public static void Map(RouteGroupBuilder api, IServiceProvider services, Func<HttpContext, SessionCompte> sessionDe)
    {
        var depot = services.GetRequiredService<DepotMembres>();
        var partages = services.GetRequiredService<GestionnaireRepertoires>();
        var miniatures = services.GetRequiredService<Miniatures>();
        var media = services.GetRequiredService<MagasinVisuels>();
        var fournisseurs = services.GetRequiredService<ServiceVisuels>();

        IdentiteDossiers Identite(HttpContext contexte) => depot.IdentiteDe(sessionDe(contexte));

        void Fondateur(HttpContext contexte) => depot.Require(sessionDe(contexte), Roles.Founder);

        void Administration(HttpContext contexte) => depot.Require(sessionDe(contexte), Roles.Admin);

        // ---------- membres ----------
        var routes = api.MapGroup("/shares");
        routes.MapGet("", (HttpContext contexte) => partages.List(Identite(contexte)));

        routes.MapGet("/{id}/items", (string id, string? path, HttpContext contexte) =>
            partages.Open(id, Identite(contexte), path)
        );

        routes.MapGet("/{id}/thumb", async (string id, string path, int? w, HttpContext contexte) =>
        {
            if (
                partages.PictureOf(id, Identite(contexte), path) is not { } fichier
                || await miniatures.GetAsync(fichier, w ?? 320, contexte.RequestAborted) is not { } petit
            )
            {
                return Results.NotFound();
            }

            contexte.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.File(petit, "image/jpeg");
        });

        routes.MapGet("/{id}/file", (string id, string path, bool? show, HttpContext contexte) =>
        {
            var fichier = partages.File_(id, Identite(contexte), path);
            var type = show == true ? ValeurAffichee(fichier.Name) : null;

            return Results.File(
                fichier.FullName,
                type ?? "application/octet-stream",
                type is null ? fichier.Name : null,
                fichier.LastWriteTimeUtc,
                enableRangeProcessing: true
            );
        });

        routes.MapGet("/{id}/zip", (string id, string path, HttpContext contexte) =>
        {
            var (nom, fichiers) = partages.Folder(id, Identite(contexte), path);
            contexte.Features.Get<IHttpBodyControlFeature>()!.AllowSynchronousIO = true; // écriture de l'index du zip

            return Results.Stream(
                async corps =>
                {
                    using var zip = new ZipArchive(corps, ZipArchiveMode.Create, leaveOpen: true);

                    foreach (var (entree, fichier) in fichiers)
                    {
                        await using var entreeCourante = new FileStream(
                            fichier,
                            FileMode.Open,
                            FileAccess.Read,
                            FileShare.ReadWrite
                        );

                        await using var sortie = zip.CreateEntry(entree, CompressionLevel.NoCompression).Open();
                        await entreeCourante.CopyToAsync(sortie, 1 << 20, contexte.RequestAborted);
                    }
                },
                "application/zip",
                nom + ".zip"
            );
        });

        routes.MapPut("/{id}/file", async (string id, string? path, string name, bool? replace, HttpContext contexte) =>
        {
            // Les fichiers d'un NAS dépassent la limite habituelle des requêtes ; la place libre est contrôlée à la
            // place.
            if (contexte.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limite)
            {
                limite.MaxRequestBodySize = null;
            }

            return new ReponseElement(
                await partages.UploadAsync(
                    id,
                    Identite(contexte),
                    path,
                    name,
                    contexte.Request.Body,
                    contexte.Request.ContentLength,
                    replace == true,
                    contexte.RequestAborted
                )
            );
        });

        routes.MapPost("/{id}/folder", (string id, string? path, DemandeNom demande, HttpContext contexte) =>
            new ReponseElement(partages.NewFolder(id, Identite(contexte), path, demande.Name))
        );

        routes.MapPost("/{id}/rename", (string id, string path, DemandeNom demande, HttpContext contexte) =>
            new ReponseElement(partages.Rename(id, Identite(contexte), path, demande.Name))
        );

        routes.MapDelete("/{id}/item", (string id, string path, HttpContext contexte) =>
        {
            partages.Delete(id, Identite(contexte), path);
            depot.NoterDossier(sessionDe(contexte), $"a supprimé « {path} » d'un dossier partagé");
            return Results.NoContent();
        });

        // ---------- répertoires ----------
        var admin = api.MapGroup("/admin");

        admin.MapGet("/shares", (HttpContext contexte) =>
        {
            Administration(contexte);
            return partages.Admin();
        });

        admin.MapPost("/shares", (ModificationRepertoire modification, HttpContext contexte) =>
        {
            Fondateur(contexte);
            var repertoire = partages.Save(null, modification);
            depot.Note(sessionDe(contexte), $"a partagé le dossier {repertoire.Name}");
            return new ReponseElement(repertoire.Id);
        });

        admin.MapPut("/shares/{id}", (string id, ModificationRepertoire modification, HttpContext contexte) =>
        {
            Fondateur(contexte);
            var repertoire = partages.Save(id, modification);
            depot.Note(sessionDe(contexte), $"a modifié le dossier partagé {repertoire.Name}");
            return Results.NoContent();
        });

        admin.MapDelete("/shares/{id}", (string id, HttpContext contexte) =>
        {
            Fondateur(contexte);
            var repertoire = partages.Remove(id);
            depot.Note(sessionDe(contexte), $"ne partage plus le dossier {repertoire.Name}");
            return Results.NoContent();
        });

        // ---------- droits et limites ----------
        admin.MapGet("/shares/{id}/rights", (string id, string? path, HttpContext contexte) =>
        {
            Fondateur(contexte);
            return partages.LireDroits(id, path);
        });

        admin.MapPut(
            "/shares/{id}/rights",
            (string id, string? path, ModificationDroits modification, HttpContext contexte) =>
            {
                Fondateur(contexte);

                if (modification.Rules is not null)
                {
                    GestionnaireRepertoires.VerifierRegles(modification.Rules);
                    depot.VerifierBeneficiaires(modification.Rules);
                }

                var repertoire = partages.EnregistrerDroits(id, path, modification.Rules);
                var dossier = repertoire.Name;

                if (!string.IsNullOrEmpty(path))
                {
                    dossier = $"{repertoire.Name}/{path}";
                }

                depot.Note(sessionDe(contexte), $"a changé les droits du dossier {dossier}");
                return Results.NoContent();
            }
        );

        admin.MapPut("/shares/{id}/limits", (string id, LimitesDossier limites, HttpContext contexte) =>
        {
            Fondateur(contexte);
            var repertoire = partages.EnregistrerLimites(id, limites);
            depot.Note(sessionDe(contexte), $"a changé les limites du dossier {repertoire.Name}");
            return Results.NoContent();
        });

        // ---------- services de visuels ----------
        admin.MapGet("/providers", (HttpContext contexte) =>
        {
            Administration(contexte);
            return fournisseurs.List();
        });

        admin.MapPut("/providers/{id}", (string id, ModificationFournisseur modification, HttpContext contexte) =>
        {
            Fondateur(contexte);
            fournisseurs.Set(id, modification);
            depot.Note(sessionDe(contexte), $"a {(modification.Enabled ? "activé" : "désactivé")} le service {id}");
            return fournisseurs.List();
        });

        admin.MapDelete("/providers/{id}", (string id, HttpContext contexte) =>
        {
            Fondateur(contexte);
            fournisseurs.Forget(id);
            depot.Note(sessionDe(contexte), $"a effacé les clés du service {id}");
            return fournisseurs.List();
        });

        admin.MapPost("/providers/{id}/test", async (string id, HttpContext contexte) =>
        {
            Fondateur(contexte);
            await fournisseurs.TestAsync(id, contexte.RequestAborted);
            return Results.NoContent();
        });

        admin.MapGet("/visuals", (HttpContext contexte) =>
        {
            Administration(contexte);
            return fournisseurs.Status;
        });

        admin.MapGet("/visuals/missing", (HttpContext contexte) =>
        {
            Administration(contexte);
            return fournisseurs.Missing();
        });

        admin.MapPost("/visuals/fill", (HttpContext contexte) =>
        {
            Administration(contexte);
            fournisseurs.Start();
            depot.Note(sessionDe(contexte), "a lancé la recherche de visuels");
            return Results.NoContent();
        });

        admin.MapPost("/visuals/cancel", (HttpContext contexte) =>
        {
            Administration(contexte);
            fournisseurs.Cancel();
            return Results.NoContent();
        });

        admin.MapGet(
            "/visuals/search",
            async (string kind, string q, string? platform, string? rom, HttpContext contexte) =>
            {
                Administration(contexte);
                return await fournisseurs.SearchAsync(kind, q, contexte.RequestAborted, platform, rom);
            }
        );

        admin.MapGet("/visuals/preview/{token}", async (string token, HttpContext contexte) =>
        {
            Administration(contexte);

            if (await fournisseurs.PreviewAsync(token, contexte.RequestAborted) is { } donnees)
            {
                return Results.File(donnees, "image/jpeg");
            }

            return Results.NotFound();
        });

        admin.MapPost("/visuals/apply", async (ChoixVisuel choix, HttpContext contexte) =>
        {
            Administration(contexte);
            await fournisseurs.ApplyAsync(choix.Key, choix.Token, contexte.RequestAborted);
            return Results.NoContent();
        });

        admin.MapDelete("/visuals", (string key, HttpContext contexte) =>
        {
            Administration(contexte);
            media.Remove(key);
            return Results.NoContent();
        });
    }
}
