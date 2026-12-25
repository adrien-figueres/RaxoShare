using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Espace Émulateurs du backoffice. Consulter et chercher les versions : administrateurs. Télécharger, retirer et
/// changer les sources : fondateurs.
/// </summary>
public static class RoutesEmulateurs
{
    public static void Map(RouteGroupBuilder api, IServiceProvider services, Func<HttpContext, SessionCompte> sessionDe)
    {
        var comptes = services.GetRequiredService<DepotMembres>();
        var catalogue = services.GetRequiredService<CatalogueEmulateurs>();
        var bibliotheque = services.GetRequiredService<Bibliotheque>();
        var groupe = api.MapGroup("/admin/emulators");

        void ExigerAdministrateur(HttpContext requete)
        {
            comptes.Require(sessionDe(requete), Roles.Admin);
        }

        void ExigerFondateur(HttpContext requete)
        {
            comptes.Require(sessionDe(requete), Roles.Founder);
        }

        groupe.MapGet("", (HttpContext requete) =>
        {
            ExigerAdministrateur(requete);

            return catalogue.List(ListerProgrammes(bibliotheque));
        });

        groupe.MapPost("/{id}/check", async (string id, HttpContext requete) =>
        {
            ExigerAdministrateur(requete);
            await catalogue.CheckAsync(id, requete.RequestAborted);

            return Results.NoContent();
        });

        groupe.MapPost("/{id}/install", (string id, HttpContext requete) =>
        {
            ExigerFondateur(requete);
            _ = catalogue.Install(id);
            comptes.Note(sessionDe(requete), $"a lancé le téléchargement de l'émulateur {catalogue.NameOf(id)}");

            return Results.NoContent();
        });

        groupe.MapPost("/{id}/cancel", (string id, HttpContext requete) =>
        {
            ExigerFondateur(requete);
            catalogue.Cancel(id);

            return Results.NoContent();
        });

        groupe.MapDelete("/{id}", async (string id, HttpContext requete) =>
        {
            ExigerFondateur(requete);
            await catalogue.RemoveAsync(id, requete.RequestAborted);
            comptes.Note(sessionDe(requete), $"a retiré l'émulateur {catalogue.NameOf(id)}");

            return Results.NoContent();
        });

        // ---------- sources ajoutées ----------
        groupe.MapPost("/sources", (DemandeSourceEmulateur demande, HttpContext requete) =>
        {
            SourceEmulateur source;

            ExigerFondateur(requete);
            source = catalogue.AddSource(demande);
            comptes.Note(sessionDe(requete), $"a ajouté la source d'émulateur {source.Name} ({source.Address})");

            return Results.Ok(source);
        });

        groupe.MapPut("/sources/{id}", (string id, DemandeSourceEmulateur demande, HttpContext requete) =>
        {
            SourceEmulateur source;

            ExigerFondateur(requete);
            source = catalogue.EditSource(id, demande);
            comptes.Note(sessionDe(requete), $"a modifié la source d'émulateur {source.Name} ({source.Address})");

            return Results.Ok(source);
        });

        groupe.MapDelete("/sources/{id}", (string id, HttpContext requete) =>
        {
            SourceEmulateur source;

            ExigerFondateur(requete);
            source = catalogue.RemoveSource(id);
            comptes.Note(sessionDe(requete), $"a supprimé la source d'émulateur {source.Name}");

            return Results.NoContent();
        });
    }

    /// <summary>Programmes des émulateurs de la bibliothèque, masqués ou non. Vide si elle est illisible.</summary>
    static List<string> ListerProgrammes(Bibliotheque bibliotheque)
    {
        try
        {
            var instantane = bibliotheque.Get();

            return instantane
                .Emulators.Values
                .Concat(instantane.HiddenEmulators.Values)
                .Select(emulateur => emulateur.Exe)
                .ToList();
        }
        catch (Exception erreur)
            when (erreur is RefusException or IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return [];
        }
    }
}
