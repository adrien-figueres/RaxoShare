using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Émulateurs installés par le serveur, lancement depuis un répertoire et succès RetroAchievements.</summary>
public static class RoutesServices
{
    public static void Map(RouteGroupBuilder api, IServiceProvider services, Func<HttpContext, SessionCompte> sessionDe)
    {
        var depot = services.GetRequiredService<DepotMembres>();
        var partages = services.GetRequiredService<GestionnaireRepertoires>();
        var outils = services.GetRequiredService<GestionnaireEmulateurs>();
        var retro = services.GetRequiredService<ServiceRetroAchievements>();
        var bibliotheque = services.GetRequiredService<Bibliotheque>();

        void Fondateur(HttpContext contexte) => depot.Require(sessionDe(contexte), Roles.Founder);

        void Administration(HttpContext contexte) => depot.Require(sessionDe(contexte), Roles.Admin);

        // ---------- membres ----------
        api.MapGet("/shares/{id}/plan", (string id, string path, HttpContext contexte) =>
            partages.Plan(id, depot.IdentiteDe(sessionDe(contexte)), path)
        );

        api.MapGet("/tools/{id}/file", (string id) =>
            Results.File(outils.File_(id), "application/octet-stream", id + ".paquet", enableRangeProcessing: true)
        );

        // Delegate : sans lui, ASP.NET prendrait cette fonction pour un gestionnaire sans réponse.
        api.MapGet(
            "/retro/me",
            (Delegate)(
                (HttpContext contexte) => retro.MeAsync(depot.Me(sessionDe(contexte)).Id, contexte.RequestAborted)
            )
        );

        api.MapPut("/retro/me", async (LienRetro lien, HttpContext contexte) =>
        {
            await retro.LinkAsync(
                depot.Me(sessionDe(contexte)).Id ?? throw new RefusException("Réservé aux comptes.", 403),
                lien.User,
                contexte.RequestAborted
            );

            return Results.NoContent();
        });

        api.MapGet("/retro/games/{id}", async (string id, HttpContext contexte) =>
        {
            if (
                bibliotheque.Get().Games.GetValueOrDefault(id)?.Game is { } jeu
                && await retro.GameAsync(jeu, depot.Me(sessionDe(contexte)).Id, contexte.RequestAborted)
                    is { } jeuCourant
            )
            {
                return Results.Ok(jeuCourant);
            }

            return Results.NoContent();
        });

        api.MapGet("/retro/badges/{name}", async (string name, HttpContext contexte) =>
        {
            if (await retro.BadgeAsync(name, contexte.RequestAborted) is not { } fichier)
            {
                return Results.NotFound();
            }

            contexte.Response.Headers.CacheControl = "private, max-age=2592000";
            return Results.File(fichier, "image/png");
        });

        // ---------- administration ----------
        var admin = api.MapGroup("/admin");

        admin.MapGet("/tools", (HttpContext contexte) =>
        {
            Administration(contexte);
            return outils.List();
        });

        admin.MapPost("/tools/{id}/check", async (string id, HttpContext contexte) =>
        {
            Administration(contexte);
            await outils.CheckAsync(id, contexte.RequestAborted);
            return outils.List();
        });

        admin.MapPost("/tools/{id}/install", (string id, HttpContext contexte) =>
        {
            Fondateur(contexte);
            outils.Install(id);
            depot.Note(sessionDe(contexte), $"a lancé l'installation de {id}");
            return Results.NoContent();
        });

        admin.MapPost("/tools/{id}/cancel", (string id, HttpContext contexte) =>
        {
            Fondateur(contexte);
            outils.Cancel(id);
            return Results.NoContent();
        });

        admin.MapDelete("/tools/{id}", (string id, HttpContext contexte) =>
        {
            Fondateur(contexte);
            outils.Remove(id);
            depot.Note(sessionDe(contexte), $"a retiré {id}");
            return Results.NoContent();
        });

        admin.MapGet("/retro", (HttpContext contexte) =>
        {
            Administration(contexte);
            return retro.Admin();
        });

        admin.MapPut("/retro", async (ClesRetro cles, HttpContext contexte) =>
        {
            Fondateur(contexte);
            await retro.SetAsync(cles, contexte.RequestAborted);
            depot.Note(sessionDe(contexte), "a connecté RetroAchievements");
            return retro.Admin();
        });

        admin.MapDelete("/retro", (HttpContext contexte) =>
        {
            Fondateur(contexte);
            retro.Forget();
            depot.Note(sessionDe(contexte), "a déconnecté RetroAchievements");
            return retro.Admin();
        });
    }
}
