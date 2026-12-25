using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Pages du launcher composées dans le backoffice : lecture pour tous, réglage pour les administrateurs.
/// </summary>
public static class RoutesVitrine
{
    public static void Map(RouteGroupBuilder api, IServiceProvider services, Func<HttpContext, SessionCompte> sessionDe)
    {
        var depot = services.GetRequiredService<DepotMembres>();
        var vitrine = services.GetRequiredService<ServiceVitrine>();
        var miniatures = services.GetRequiredService<Miniatures>();

        void Administration(HttpContext contexte) => depot.Require(sessionDe(contexte), Roles.Admin);

        // Le launcher garde cette demande ouverte : une publication s'affiche aussitôt chez tout le monde.
        api.MapGet("/vitrine", async (string? known, HttpContext contexte) =>
        {
            if (
                await vitrine.WaitAsync(
                    () => depot.IdentiteDe(sessionDe(contexte)),
                    known,
                    TimeSpan.FromSeconds(string.IsNullOrEmpty(known) ? 0 : 20),
                    contexte.RequestAborted
                ) is
                { } vitrineCourante
            )
            {
                return Results.Ok(vitrineCourante);
            }

            return Results.NoContent();
        });

        api.MapGet("/vitrine/articles/{id}", (string id, HttpContext contexte) =>
            vitrine.ArticleOf(id, depot.IdentiteDe(sessionDe(contexte)))
        );

        api.MapGet("/vitrine/images/{name}", async (string name, int? w, HttpContext contexte) =>
        {
            if (vitrine.ImagePath(name) is not { } fichier)
            {
                return Results.NotFound();
            }

            contexte.Response.Headers.CacheControl = "private, max-age=31536000, immutable";

            // Un .png peut être transparent : il est servi tel quel.
            if (name.EndsWith(".png"))
            {
                return Results.File(fichier, "image/png");
            }

            if (await miniatures.GetAsync(fichier, w ?? 1600, contexte.RequestAborted) is { } petit)
            {
                return Results.File(petit, "image/jpeg");
            }

            return Results.NotFound();
        });

        var admin = api.MapGroup("/admin");

        admin.MapGet("/vitrine", (HttpContext contexte) =>
        {
            Administration(contexte);
            return vitrine.Admin();
        });

        admin.MapPut("/vitrine", (EnregistrementVitrine vitrineCourante, HttpContext contexte) =>
        {
            Administration(contexte);
            return vitrine.SetPages(vitrineCourante, depot.NameOf(sessionDe(contexte)));
        });

        admin.MapGet("/vitrine/default", (HttpContext contexte) =>
        {
            Administration(contexte);
            return new EnregistrementVitrine(0, ServiceVitrine.DefaultHome, ServiceVitrine.DefaultStore, false);
        });

        admin.MapGet("/vitrine/live", (HttpContext contexte) =>
        {
            Administration(contexte);
            return vitrine.Live();
        });

        admin.MapPost("/vitrine/preview", (DemandeApercu demande, HttpContext contexte) =>
        {
            Administration(contexte);
            // Personne ne peut se faire passer pour un rôle plus élevé que le sien.
            var roleReel = depot.Me(sessionDe(contexte)).Role;

            return new ReponseApercu(
                vitrine.Preview(
                    demande.Blocks,
                    Roles.AtLeast(roleReel, demande.Role) ? demande.Role : roleReel,
                    demande.Home
                )
            );
        });

        admin.MapPut("/vitrine/images", async (HttpContext contexte) =>
        {
            Administration(contexte);
            return new ReponseMedia(vitrine.AddImage(await ApplicationServeur.Body(contexte)));
        });

        admin.MapPost("/articles", (Article article, HttpContext contexte) =>
        {
            Administration(contexte);
            var articleCourant = vitrine.SaveArticle(null, article);
            depot.Note(sessionDe(contexte), $"a publié « {articleCourant.Title} »");
            return articleCourant;
        });

        admin.MapPut("/articles/{id}", (string id, Article article, HttpContext contexte) =>
        {
            Administration(contexte);
            return vitrine.SaveArticle(id, article);
        });

        admin.MapDelete("/articles/{id}", (string id, HttpContext contexte) =>
        {
            Administration(contexte);
            depot.Note(sessionDe(contexte), $"a supprimé « {vitrine.DeleteArticle(id).Title} »");
            return Results.NoContent();
        });

        admin.MapGet("/trends", (int days, HttpContext contexte) =>
        {
            Administration(contexte);
            return depot.Trends(Math.Clamp(days, 0, 3650));
        });

        admin.MapPut("/trends", (ReglagesTendances tendances, HttpContext contexte) =>
        {
            Administration(contexte);
            vitrine.SetTrends(tendances);
            return Results.NoContent();
        });
    }
}
