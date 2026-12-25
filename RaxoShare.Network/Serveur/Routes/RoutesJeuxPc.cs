using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Jeux PC trouvés dans les dossiers partagés : liste, corrections et apparence des boîtiers.</summary>
public static class RoutesJeuxPc
{
    public static void Map(RouteGroupBuilder api, IServiceProvider services, Func<HttpContext, SessionCompte> sessionDe)
    {
        var depot = services.GetRequiredService<DepotMembres>();
        var dossier = services.GetRequiredService<DossierJeuxPc>();
        var bibliotheque = services.GetRequiredService<Bibliotheque>();
        var config = services.GetRequiredService<ConfigurationServeur>();

        void Fondateur(HttpContext contexte) => depot.Require(sessionDe(contexte), Roles.Founder);

        ListeJeuxPc Lister()
        {
            var jeux = dossier.Get();
            Bibliotheque.Snapshot? instantane = null;

            try
            {
                instantane = bibliotheque.Get();
            }
            catch (Exception erreur)
                when (erreur is RefusException or IOException or UnauthorizedAccessException or System.Xml.XmlException)
            {
                // la liste reste utile sans LaunchBox
            }

            return new(
                config.CheminsHote.VersHote(config.Place(Emplacements.Games)),
                dossier.Scanning,
                config.Current.FlatGames,
                [
                    .. jeux.Select(jeu =>
                    {
                        string jaquette;

                        if (instantane?.Covers.ContainsKey(jeu.Id) != true || instantane.Drawn.Contains(jeu.Id))
                        {
                            jaquette = "drawn";
                        }
                        else
                        {
                            jaquette = "found";
                        }

                        return new JeuPc(
                            jeu.Id,
                            jeu.Folder,
                            jeu.Title,
                            jeu.Year,
                            jeu.Maker,
                            jeu.Exe,
                            jeu.Programs,
                            jeu.Size,
                            jeu.Files.Count,
                            jaquette,
                            jeu.Hidden,
                            jeu.Edited,
                            instantane?.Known.Contains(jeu.Id) == true
                        );
                    }),
                ]
            );
        }

        var admin = api.MapGroup("/admin/games");

        admin.MapGet("", (HttpContext contexte) =>
        {
            depot.Require(sessionDe(contexte), Roles.Admin);
            return Lister();
        });

        // Jaquette d'un jeu masqué comprise : le catalogue des membres, lui, ne la montre pas.
        admin.MapGet("/{id}/cover", (string id, HttpContext contexte) =>
        {
            depot.Require(sessionDe(contexte), Roles.Admin);
            var fichier = bibliotheque.Get().Covers.GetValueOrDefault(id) ?? dossier.Find(id)?.DrawnCover;
            contexte.Response.Headers.CacheControl = "no-store";

            if (fichier is null)
            {
                return Results.NotFound();
            }

            return Results.File(
                fichier,
                Path.GetExtension(fichier).ToLowerInvariant() switch
                {
                    ".png" => "image/png",
                    ".webp" => "image/webp",
                    _ => "image/jpeg",
                }
            );
        });

        admin.MapPost("/scan", async (HttpContext contexte) =>
        {
            depot.Require(sessionDe(contexte), Roles.Admin);
            await dossier.Rescan();
            return Results.Ok(Lister());
        });

        admin.MapPut("", (ReglagesJeuxPc reglages, HttpContext contexte) =>
        {
            Fondateur(contexte);
            config.Update(donnees => donnees with { FlatGames = reglages.Flat });
            depot.Note(sessionDe(contexte), $"a choisi des boîtiers {(reglages.Flat ? "2D" : "3D")} pour les jeux PC");
            return Lister();
        });

        admin.MapPut("/{id}", async (string id, ModificationJeuPc modification, HttpContext contexte) =>
        {
            Fondateur(contexte);
            await dossier.EditAsync(id, modification);
            depot.Note(sessionDe(contexte), $"a corrigé un jeu PC : {dossier.Find(id)?.Title}");
            return Results.Ok(Lister());
        });
    }
}
