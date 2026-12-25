using Microsoft.AspNetCore.Http.Features;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Envois vers les PC. Consulter : administrateurs. Préparer et envoyer : fondateurs. Recevoir : le launcher d'un PC
/// visé.
/// </summary>
public static class RoutesEnvois
{
    public static void Map(RouteGroupBuilder api, IServiceProvider services, Func<HttpContext, SessionCompte> sessionDe)
    {
        var comptes = services.GetRequiredService<DepotMembres>();
        var envois = services.GetRequiredService<GestionnaireEnvois>();
        var bibliotheque = services.GetRequiredService<Bibliotheque>();
        var reglages = services.GetRequiredService<ReglagesBibliotheque>();
        var admin = api.MapGroup("/admin/deployments");
        var agent = api.MapGroup("/agent/deployments");

        void ExigerAdministrateur(HttpContext requete)
        {
            comptes.Require(sessionDe(requete), Roles.Admin);
        }

        void ExigerFondateur(HttpContext requete)
        {
            comptes.Require(sessionDe(requete), Roles.Founder);
        }

        // ---------- backoffice ----------
        admin.MapGet("", (HttpContext requete) =>
        {
            ExigerAdministrateur(requete);

            return new AdministrationEnvois(
                envois.List(),
                comptes.Recipients(),
                ListerEmulateurs(bibliotheque, reglages),
                ThemesDisponibles.All
            );
        });

        admin.MapGet("/{id}", (string id, HttpContext requete) =>
        {
            ExigerAdministrateur(requete);

            return envois.Get(id);
        });

        admin.MapPost("", (ModificationEnvoi modification, HttpContext requete) =>
        {
            ExigerFondateur(requete);

            return new ReponseCreation(envois.Create(modification));
        });

        admin.MapPut("/{id}", (string id, ModificationEnvoi modification, HttpContext requete) =>
        {
            ExigerFondateur(requete);
            envois.Edit(id, modification);

            return Results.NoContent();
        });

        admin.MapPut("/{id}/file", async (string id, string path, bool? extract, HttpContext requete) =>
        {
            ExigerFondateur(requete);

            // Un logiciel dépasse la limite habituelle des requêtes ; la place libre est contrôlée à la place.
            if (requete.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limite)
            {
                limite.MaxRequestBodySize = null;
            }

            await envois.AddFileAsync(
                id,
                path,
                extract == true,
                requete.Request.Body,
                requete.Request.ContentLength,
                requete.RequestAborted
            );

            return Results.NoContent();
        });

        admin.MapDelete("/{id}/file", (string id, string? path, HttpContext requete) =>
        {
            ExigerFondateur(requete);
            envois.RemoveFiles(id, path);

            return Results.NoContent();
        });

        admin.MapPost("/{id}/send", (string id, HttpContext requete) =>
        {
            EnvoiAdministre envoi;

            ExigerFondateur(requete);
            envoi = envois.Send(id);
            comptes.Note(sessionDe(requete), $"a envoyé « {envoi.Title} » sur {envoi.Devices.Count} PC");

            return Results.Ok(envoi);
        });

        admin.MapPost("/{id}/pause", (string id, HttpContext requete) =>
        {
            ExigerFondateur(requete);
            envois.Pause(id);
            comptes.Note(sessionDe(requete), $"a arrêté l'envoi « {envois.Get(id).Title} »");

            return Results.NoContent();
        });

        admin.MapDelete("/{id}", (string id, HttpContext requete) =>
        {
            ExigerFondateur(requete);
            comptes.Note(sessionDe(requete), $"a supprimé l'envoi « {envois.Remove(id)} »");

            return Results.NoContent();
        });

        // ---------- launchers ----------
        agent.MapGet("", (HttpContext requete) => envois.For(sessionDe(requete)));

        agent.MapGet("/{id}/files/{empreinte}", (string id, string empreinte, HttpContext requete) =>
        {
            var fichier = envois.FindContent(sessionDe(requete), id, empreinte);

            if (fichier is null || !File.Exists(fichier))
            {
                return Results.Json(new ReponseErreur("Fichier inconnu."), statusCode: 404);
            }

            return Results.File(fichier, "application/octet-stream", enableRangeProcessing: true);
        });

        agent.MapPost("/{id}/report", (string id, CompteRenduEnvoi compteRendu, HttpContext requete) =>
        {
            envois.Report(sessionDe(requete), id, compteRendu);

            return Results.NoContent();
        });
    }

    /// <summary>Émulateurs dont des réglages sont partagés. Vide si la bibliothèque est illisible.</summary>
    static List<InfosEmulateur> ListerEmulateurs(Bibliotheque bibliotheque, ReglagesBibliotheque reglages)
    {
        try
        {
            var partages = reglages.List().Select(partage => partage.Id).ToHashSet();

            return bibliotheque.Get().Catalog.Emulators.Where(emulateur => partages.Contains(emulateur.Id)).ToList();
        }
        catch (Exception erreur)
            when (erreur is RefusException or IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return [];
        }
    }
}
