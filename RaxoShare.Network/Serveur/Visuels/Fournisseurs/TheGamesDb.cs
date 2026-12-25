using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

sealed class TheGamesDb()
    : FournisseurVisuels(
        "thegamesdb",
        "TheGamesDB",
        "Jaquettes de jeux, dont beaucoup de consoles anciennes. Le nombre de requêtes par mois est limité.",
        "https://thegamesdb.net/",
        [TypesRepertoire.Games],
        [new("key", "Clé d'API")],
        ["api.thegamesdb.net", "cdn.thegamesdb.net"]
    )
{
    static string Adresse(IReadOnlyDictionary<string, string> cles, string titre) =>
        $"https://api.thegamesdb.net/v1.1/Games/ByGameName?apikey={Q(cles["key"])}&name={Q(titre)}&fields=overview&include=boxart";

    public override Task TestAsync(Call call, IReadOnlyDictionary<string, string> keys) =>
        call(Get(Adresse(keys, "tetris")));

    public override async Task<List<VisuelTrouve>> SearchAsync(
        Call call,
        IReadOnlyDictionary<string, string> keys,
        RechercheVisuel wanted
    )
    {
        var titre = wanted.Title;
        var resultat = await call(Get(Adresse(keys, titre)));
        var racine = Str(resultat, "include", "boxart", "base_url", "original");

        return
        [
            .. List(resultat, "data", "games")
                .Take(8)
                .Where(jeu => Str(jeu, "game_title") is not null)
                .Select(jeu =>
                {
                    var id = Str(jeu, "id") ?? "";

                    var devant = List(resultat, "include", "boxart", "data", id)
                        .Where(visuel => Str(visuel, "type") == "boxart" && Str(visuel, "side") == "front")
                        .Select(visuel => Str(visuel, "filename"))
                        .FirstOrDefault();

                    return new VisuelTrouve(
                        Id,
                        id,
                        Str(jeu, "game_title")!,
                        YearOf(Str(jeu, "release_date")),
                        Str(jeu, "overview"),
                        racine is null || devant is null ? null : racine + devant
                    );
                }),
        ];
    }
}
