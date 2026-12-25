using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

sealed class Tmdb()
    : FournisseurVisuels(
        "tmdb",
        "TMDB",
        "Affiches, fonds et résumés en français de films et de séries.",
        "https://www.themoviedb.org/settings/api",
        [TypesRepertoire.Videos],
        [new("token", "Jeton d'accès en lecture à l'API")],
        ["api.themoviedb.org", "image.tmdb.org"]
    )
{
    public override Task TestAsync(Call call, IReadOnlyDictionary<string, string> keys) =>
        call(Get("https://api.themoviedb.org/3/configuration", keys["token"]));

    public override async Task<List<VisuelTrouve>> SearchAsync(
        Call call,
        IReadOnlyDictionary<string, string> keys,
        RechercheVisuel wanted
    )
    {
        var titre = wanted.Title;

        var resultat = await call(
            Get(
                $"https://api.themoviedb.org/3/search/multi?query={Q(titre)}&language=fr-FR&include_adult=false",
                keys["token"]
            )
        );

        static string? Image(string? chemin, string taille) =>
            chemin is null ? null : $"https://image.tmdb.org/t/p/{taille}{chemin}";

        return
        [
            .. List(resultat, "results")
                .Where(element => Str(element, "media_type") is "movie" or "tv")
                .Take(8)
                .Select(element => (Item: element, Title: Str(element, "title") ?? Str(element, "name")))
                .Where(jeu => jeu.Title is not null)
                .Select(jeu => new VisuelTrouve(
                    Id,
                    Str(jeu.Item, "id") ?? "",
                    jeu.Title!,
                    YearOf(Str(jeu.Item, "release_date") ?? Str(jeu.Item, "first_air_date")),
                    Str(jeu.Item, "overview"),
                    Image(Str(jeu.Item, "poster_path"), "w780"),
                    Image(Str(jeu.Item, "backdrop_path"), "w1280")
                )),
        ];
    }
}
