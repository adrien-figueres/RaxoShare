using System.Text;
using System.Text.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

sealed class Igdb()
    : FournisseurVisuels(
        "igdb",
        "IGDB",
        "Jaquettes, illustrations, captures et présentations de jeux. Les identifiants se créent sur la console Twitch.",
        "https://api-docs.igdb.com/#account-creation",
        [TypesRepertoire.Games],
        [new("id", "Client ID"), new("secret", "Client Secret")],
        ["id.twitch.tv", "api.igdb.com", "images.igdb.com"]
    )
{
    (string For, string Token, DateTime Until) _jeton;

    async Task<string> JetonAsync(Call appel, IReadOnlyDictionary<string, string> cles)
    {
        var identite = cles["id"] + "|" + cles["secret"];

        if (_jeton.For == identite && _jeton.Until > DateTime.UtcNow)
        {
            return _jeton.Token;
        }

        // Dans le corps, pas dans l'adresse : le secret ne traîne dans aucun journal.
        var resultat = await appel(
            new(HttpMethod.Post, "https://id.twitch.tv/oauth2/token")
            {
                Content = new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["client_id"] = cles["id"],
                        ["client_secret"] = cles["secret"],
                        ["grant_type"] = "client_credentials",
                    }
                ),
            }
        );

        var jeton = Str(resultat, "access_token") ?? throw new RefusException("IGDB n'a pas accepté ces identifiants.");

        double duree;

        if (At(resultat, "expires_in") is { ValueKind: JsonValueKind.Number } valeur)
        {
            duree = valeur.GetDouble();
        }
        else
        {
            duree = 3600;
        }

        _jeton = (identite, jeton, DateTime.UtcNow.AddSeconds(Math.Max(60, duree - 300)));
        return jeton;
    }

    async Task<JsonElement> ChercherJeux(Call appel, IReadOnlyDictionary<string, string> cles, string corps)
    {
        var requete = new HttpRequestMessage(HttpMethod.Post, "https://api.igdb.com/v4/games")
        {
            Content = new StringContent(corps, Encoding.UTF8, "text/plain"),
        };

        requete.Headers.Authorization = new("Bearer", await JetonAsync(appel, cles));
        requete.Headers.Add("Client-ID", cles["id"]);
        return await appel(requete);
    }

    static string? Image(string? id, string taille) =>
        id is null ? null : $"https://images.igdb.com/igdb/image/upload/{taille}/{Q(id)}.jpg";

    public override Task TestAsync(Call call, IReadOnlyDictionary<string, string> keys) =>
        ChercherJeux(call, keys, "fields name; limit 1;");

    public override async Task<List<VisuelTrouve>> SearchAsync(
        Call call,
        IReadOnlyDictionary<string, string> keys,
        RechercheVisuel wanted
    )
    {
        var titre = wanted.Title;
        var texte = titre.Replace("\\", " ").Replace("\"", " ").Replace(";", " ");

        var resultat = await ChercherJeux(
            call,
            keys,
            $"search \"{texte}\"; fields name,first_release_date,summary,cover.image_id,artworks.image_id,screenshots.image_id; limit 8;"
        );

        if (resultat.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return
        [
            .. resultat
                .EnumerateArray()
                .Where(jeu => Str(jeu, "name") is not null)
                .Select(jeu => new VisuelTrouve(
                    Id,
                    Str(jeu, "id") ?? "",
                    Str(jeu, "name")!,
                    UnixYear(jeu, "first_release_date"),
                    Str(jeu, "summary"),
                    Image(Str(jeu, "cover", "image_id"), "t_cover_big_2x"),
                    Image(
                        List(jeu, "artworks").Select(element => Str(element, "image_id")).FirstOrDefault(),
                        "t_1080p"
                    ),
                    null,
                    [
                        .. List(jeu, "screenshots")
                            .Take(6)
                            .Select(capture => Image(Str(capture, "image_id"), "t_1080p"))
                            .OfType<string>(),
                    ]
                )),
        ];
    }
}
