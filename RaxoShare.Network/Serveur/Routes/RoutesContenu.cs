using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Contenu des dossiers partagés, pour le backoffice. Masquer : administrateurs. Supprimer : fondateurs, avec
/// inventaire puis confirmation écrite.
/// </summary>
public static class RoutesContenu
{
    const int LargeurApercu = 320;
    const int MaxNomsAuJournal = 5;
    const double OctetsParMo = 1024 * 1024;

    public static void Map(RouteGroupBuilder api, IServiceProvider services, Func<HttpContext, SessionCompte> sessionDe)
    {
        var comptes = services.GetRequiredService<DepotMembres>();
        var contenu = services.GetRequiredService<GestionnaireContenu>();
        var bibliotheque = services.GetRequiredService<Bibliotheque>();
        var miniatures = services.GetRequiredService<Miniatures>();

        void ExigerAdministrateur(HttpContext requete)
        {
            comptes.Require(sessionDe(requete), Roles.Admin);
        }

        void ExigerFondateur(HttpContext requete)
        {
            comptes.Require(sessionDe(requete), Roles.Founder);
        }

        void VerifierAcces(DemandeMasquage demande, HttpContext requete)
        {
            var identite = comptes.IdentiteDe(sessionDe(requete));

            foreach (var cle in demande.Keys ?? [])
            {
                contenu.VerifierAcces(cle ?? "", identite);
            }
        }

        async Task<IResult> EnvoyerMiniature(string? image, HttpContext requete)
        {
            if (image is null)
            {
                return Results.NotFound();
            }

            var miniature = await miniatures.GetAsync(image, LargeurApercu, requete.RequestAborted);

            return miniature is null ? Results.NotFound() : Results.File(miniature, "image/jpeg");
        }

        var groupe = api.MapGroup("/admin/content");

        groupe.MapGet("", (HttpContext requete) =>
        {
            ExigerAdministrateur(requete);

            return contenu.List();
        });

        groupe.MapGet("/folder", (string root, string? path, HttpContext requete) =>
        {
            ExigerAdministrateur(requete);

            return contenu.Open(root, path, comptes.IdentiteDe(sessionDe(requete)));
        });

        groupe.MapGet("/thumb", async (string key, HttpContext requete) =>
        {
            ExigerAdministrateur(requete);
            contenu.VerifierAcces(key, comptes.IdentiteDe(sessionDe(requete)));
            requete.Response.Headers.CacheControl = "private, max-age=600";

            return await EnvoyerMiniature(contenu.Picture(key), requete);
        });

        groupe.MapGet("/cover/{id}", async (string id, HttpContext requete) =>
        {
            ExigerAdministrateur(requete);

            var catalogue = bibliotheque.Get();
            var jaquette = catalogue.Covers.GetValueOrDefault(id) ?? catalogue.HiddenCovers.GetValueOrDefault(id);

            return await EnvoyerMiniature(jaquette, requete);
        });

        groupe.MapPost("/hide", async (DemandeMasquage demande, HttpContext requete) =>
        {
            ExigerAdministrateur(requete);
            VerifierAcces(demande, requete);
            await contenu.HideAsync(demande);

            var action = demande.Hidden ? "masqué" : "réaffiché";
            comptes.Note(sessionDe(requete), $"a {action} du contenu : {NommerElements(bibliotheque, demande.Keys)}");

            return Results.NoContent();
        });

        groupe.MapPost("/plan", (DemandeSuppression demande, HttpContext requete) =>
        {
            ExigerFondateur(requete);

            return contenu.Plan(demande);
        });

        groupe.MapPost("/delete", (ConfirmationSuppression confirmation, HttpContext requete) =>
        {
            ExigerFondateur(requete);

            var (fichiers, taille, _) = contenu.Delete(confirmation);

            comptes.Note(
                sessionDe(requete),
                $"a supprimé définitivement du contenu : {fichiers} fichier(s), {taille / OctetsParMo:0.#} Mo"
            );

            return Results.NoContent();
        });

        groupe.MapGet("/status", (HttpContext requete) =>
        {
            ExigerAdministrateur(requete);

            return contenu.Status;
        });
    }

    static string NommerElements(Bibliotheque bibliotheque, List<string> cles)
    {
        var catalogue = bibliotheque.Get();

        var noms = cles.Take(MaxNomsAuJournal).Select(cle => NommerElement(catalogue, cle));

        var suite = cles.Count > MaxNomsAuJournal ? $" et {cles.Count - MaxNomsAuJournal} autres" : "";

        return string.Join(", ", noms) + suite;
    }

    static string NommerElement(Bibliotheque.Snapshot catalogue, string cle)
    {
        var id = cle[(cle.IndexOf(':') + 1)..];

        if (cle.StartsWith("game:"))
        {
            var jeu = catalogue.Games.GetValueOrDefault(id) ?? catalogue.HiddenGames.GetValueOrDefault(id);

            return jeu?.Game.Title ?? id;
        }

        if (cle.StartsWith("emulator:"))
        {
            var emulateur = catalogue.Emulators.GetValueOrDefault(id)
                ?? catalogue.HiddenEmulators.GetValueOrDefault(id);

            return emulateur?.Emulator.Title ?? id;
        }

        return cle.Split('/', ':')[^1];
    }
}
