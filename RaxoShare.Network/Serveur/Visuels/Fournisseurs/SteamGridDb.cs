using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

sealed class SteamGridDb()
    : FournisseurVisuels(
        "steamgriddb",
        "SteamGridDB",
        "Jaquettes, grands fonds et logos de jeux.",
        "https://www.steamgriddb.com/profile/preferences/api",
        [TypesRepertoire.Games],
        [new("key", "Clé d'API")],
        ["www.steamgriddb.com", "*.steamgriddb.com"]
    )
{
    const string Racine = "https://www.steamgriddb.com/api/v2/";

    public override Task TestAsync(Call call, IReadOnlyDictionary<string, string> keys) =>
        call(Get(Racine + "search/autocomplete/portal", keys["key"]));

    public override async Task<List<VisuelTrouve>> SearchAsync(
        Call call,
        IReadOnlyDictionary<string, string> keys,
        RechercheVisuel wanted
    ) =>
        [
            .. List(await call(Get(Racine + "search/autocomplete/" + Q(wanted.Title), keys["key"])), "data")
                .Take(8)
                .Where(jeu => Str(jeu, "id") is not null && Str(jeu, "name") is not null)
                .Select(jeu => new VisuelTrouve(
                    Id,
                    Str(jeu, "id")!,
                    Str(jeu, "name")!,
                    UnixYear(jeu, "release_date"),
                    null,
                    null
                )),
        ];

    public override async Task<VisuelTrouve> CompleteAsync(
        Call call,
        IReadOnlyDictionary<string, string> keys,
        VisuelTrouve f
    )
    {
        // Un jeu sans image de ce type répond parfois par une erreur 404 : ce n'est pas une panne.
        async Task<string?> Premier(string chemin)
        {
            try
            {
                return List(await call(Get(Racine + chemin, keys["key"])), "data")
                    .Select(element => Str(element, "url"))
                    .FirstOrDefault(adresse => adresse is not null);
            }
            catch (RefusException erreur) when (erreur.Status == 404)
            {
                return null;
            }
        }

        var id = Q(f.Id);

        return f with
        {
            Cover = await Premier($"grids/game/{id}?dimensions=600x900&types=static&nsfw=false&humor=false"),
            Background = await Premier($"heroes/game/{id}?types=static&nsfw=false&humor=false"),
            Logo = await Premier($"logos/game/{id}?types=static&nsfw=false&humor=false"),
        };
    }
}
