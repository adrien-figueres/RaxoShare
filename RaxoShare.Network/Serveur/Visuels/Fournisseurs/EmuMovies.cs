using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// EmuMovies, par son API 3 (https://api3.emumovies.com). Les listes sont publiques ; télécharger demande une clé d'API
/// et un compte.
/// </summary>
sealed partial class EmuMovies()
    : FournisseurVisuels(
        "emumovies",
        "EmuMovies",
        "Jaquettes, logos et captures de jeux, classés par console. Il faut un compte EmuMovies et une clé d'API, à demander sur leur site.",
        "https://emumovies.com/",
        [TypesRepertoire.Games],
        [new("key", "Clé d'API"), new("user", "Identifiant EmuMovies"), new("password", "Mot de passe EmuMovies")],
        ["api3.emumovies.com"]
    )
{
    const string Racine = "https://api3.emumovies.com/api/";

    static readonly TimeSpan Garder = TimeSpan.FromHours(24);
    static readonly TimeSpan AgeJeton = TimeSpan.FromMinutes(50);

    readonly ConcurrentDictionary<string, (DateTime At, List<string> List)> _listes = [];
    (string For, string Token, DateTime Until) _jeton;

    static HttpRequestMessage Demander(string chemin, IReadOnlyDictionary<string, string> cles) =>
        Get(Racine + chemin, cles["key"]);

    async Task<List<string>> ListerAsync(Call appel, IReadOnlyDictionary<string, string> cles, string chemin)
    {
        if (_listes.TryGetValue(chemin, out var releve) && releve.At > DateTime.UtcNow - Garder)
        {
            return releve.List;
        }

        List<string> liste =
        [
            .. List(await appel(Demander(chemin, cles)), "data")
                .Where(element => element.ValueKind == JsonValueKind.String)
                .Select(element => element.GetString()!),
        ];

        _listes[chemin] = (DateTime.UtcNow, liste);
        return liste;
    }

    async Task<string> JetonAsync(Call appel, IReadOnlyDictionary<string, string> cles)
    {
        var identite = string.Join('|', cles["key"], cles["user"], cles["password"]);

        if (_jeton.For == identite && _jeton.Until > DateTime.UtcNow)
        {
            return _jeton.Token;
        }

        var requete = Get(Racine + "User/authenticate", cles["key"]);
        requete.Method = HttpMethod.Post;
        requete.Content = JsonContent.Create(new { username = cles["user"], password = cles["password"] });
        var jeton = TrouverJeton(await appel(requete))
            ?? throw new RefusException("EmuMovies n'a pas accepté ce compte.", 502);
        _jeton = (identite, jeton, DateTime.UtcNow + AgeJeton);
        return jeton;
    }

    /// <summary>La forme exacte de la réponse n'est pas documentée : on cherche le jeton par son nom.</summary>
    static string? TrouverJeton(JsonElement element, bool nomme = false) =>
        element.ValueKind switch
        {
            JsonValueKind.String when nomme => element.GetString() is { Length: > 8 } systeme ? systeme : null,
            JsonValueKind.Object => element
                .EnumerateObject()
                .OrderByDescending(propriete => propriete.Name.Contains("access", StringComparison.OrdinalIgnoreCase))
                .Select(propriete =>
                    TrouverJeton(
                        propriete.Value,
                        propriete.Name.Replace("_", "").ToLowerInvariant() is "accesstoken" or "token"
                    )
                )
                .FirstOrDefault(titre => titre is not null),
            _ => null,
        };

    public override Task TestAsync(Call call, IReadOnlyDictionary<string, string> keys)
    {
        _jeton = default;
        return JetonAsync(call, keys);
    }

    static readonly Dictionary<string, string> Alias = new()
    {
        ["nintendo64"] = "Nintendo_N64",
        ["nintendoentertainmentsystem"] = "Nintendo_NES",
        ["supernintendoentertainmentsystem"] = "Nintendo_SNES",
        ["segamegadrive"] = "Sega_Genesis",
        ["segamegacd"] = "Sega_CD",
        ["msdos"] = "Microsoft_DOS",
        ["microsoftmsdos"] = "Microsoft_DOS",
        ["mame"] = "Arcade",
        ["windows"] = "Microsoft_Windows",
        ["sonyplaystationportable"] = "Sony_PSP",
    };

    static string? SystemeDe(List<string> systemes, string plateforme)
    {
        if (ServiceVisuels.Plain(plateforme) is var nomSimple && Alias.TryGetValue(nomSimple, out var connus))
        {
            return connus;
        }

        return systemes.FirstOrDefault(systeme => ServiceVisuels.Plain(systeme) == nomSimple);
    }

    [GeneratedRegex(@"\(([^)]*)\)")]
    private static partial Regex Region();

    static readonly string[] Regions = ["France", "Europe", "World", "USA", "United Kingdom"];

    static int Rang(string fichier)
    {
        if (
            Region().Match(fichier) is { Success: true } correspondance
            && Array.FindIndex(Regions, region => correspondance.Groups[1].Value.Contains(region)) is >= 0 and var i
        )
        {
            return i;
        }

        return Regions.Length;
    }

    static string TitreDe(string fichier) =>
        ServiceVisuels.Clean(Path.GetFileNameWithoutExtension(fichier), false).Title;

    static bool EstImage(string fichier) => TypesElement.Of(fichier) == TypesElement.Image;

    static string Adresse(string systeme, string type, string definir, string fichier) =>
        $"{Racine}Media/Download?systemName={Q(systeme)}&mediaType={Q(type)}&mediaSet={Q(definir)}&filename={Q(fichier)}";

    async Task<(string Set, List<string> Files)?> FichiersAsync(
        Call appel,
        IReadOnlyDictionary<string, string> cles,
        string systeme,
        params string[] types
    )
    {
        var connus = await ListerAsync(appel, cles, $"Media/MediaTypes?systemName={Q(systeme)}");

        foreach (var type in types.Where(connus.Contains))
        {
            foreach (
                var definir in (
                    await ListerAsync(appel, cles, $"Media/MediaSets?systemName={Q(systeme)}&mediaType={Q(type)}")
                )
                    .OrderByDescending(systemeCourant => systemeCourant == "default")
                    .Take(1)
            )
            {
                if (
                    await ListerAsync(
                        appel,
                        cles,
                        $"Media/MediaList?systemName={Q(systeme)}&mediaType={Q(type)}&mediaSet={Q(definir)}"
                    ) is
                    { Count: > 0 } fichiers
                )
                {
                    return ($"{type}|{definir}", fichiers);
                }
            }
        }

        return null;
    }

    /// <summary>Id du résultat : console et titre. Les images sont choisies ensuite.</summary>
    public override async Task<List<VisuelTrouve>> SearchAsync(
        Call call,
        IReadOnlyDictionary<string, string> keys,
        RechercheVisuel wanted
    )
    {
        if (
            wanted.Platform is not { Length: > 0 } plateforme
            || SystemeDe(await ListerAsync(call, keys, "Systems"), plateforme) is not { } systeme
        )
        {
            return [];
        }

        if (
            await FichiersAsync(call, keys, systeme, "Box", "BoxFront", "Cart", "Marquee", "Title", "Snap")
            is not { } boite
        )
        {
            return [];
        }

        var simple = ServiceVisuels.TitleKey(ServiceVisuels.Clean(wanted.Title, false).Title);
        var type = boite.Set.Split('|')[0];
        var definir = boite.Set.Split('|')[1];

        // Jeux d'arcade : les fichiers portent le nom de l'ensemble MAME.
        if (
            wanted.Rom is { } rom
            && boite.Files.FirstOrDefault(fichier =>
                EstImage(fichier)
                && Path.GetFileNameWithoutExtension(fichier).Equals(rom, StringComparison.OrdinalIgnoreCase)
            )
                is { } exact
        )
        {
            return
            [
                new(
                    Id,
                    systeme + "|" + TitreDe(exact),
                    wanted.Title,
                    null,
                    null,
                    Adresse(systeme, type, definir, exact)
                ),
            ];
        }

        return
        [
            .. boite
                .Files
                .Where(EstImage)
                .Select(fichier => (File: fichier, Title: TitreDe(fichier)))
                .Select(visuel => (visuel.File, visuel.Title, Plain: ServiceVisuels.TitleKey(visuel.Title)))
                .Where(visuel =>
                    visuel.Plain == simple
                    || simple.Length > 3 && visuel.Plain.Contains(simple)
                )
                .OrderBy(visuel => visuel.Plain != simple)
                .ThenBy(visuel => visuel.Plain.Length)
                .ThenBy(visuel => Rang(visuel.File))
                .DistinctBy(visuel => visuel.Plain)
                .Take(8)
                .Select(visuel => new VisuelTrouve(
                    Id,
                    systeme + "|" + visuel.Title,
                    visuel.Title,
                    null,
                    null,
                    Adresse(systeme, type, definir, visuel.File)
                )),
        ];
    }

    public override async Task<VisuelTrouve> CompleteAsync(
        Call call,
        IReadOnlyDictionary<string, string> keys,
        VisuelTrouve f
    )
    {
        var systeme = f.Id.Split('|', 2)[0];
        var titre = ServiceVisuels.TitleKey(f.Id.Split('|', 2)[1]);

        async Task<string?> Premier(params string[] types)
        {
            if (await FichiersAsync(call, keys, systeme, types) is not { } lot)
            {
                return null;
            }

            return lot
                .Files
                .Where(nom => EstImage(nom) && ServiceVisuels.TitleKey(TitreDe(nom)) == titre)
                .OrderBy(Rang)
                .Select(nom => Adresse(systeme, lot.Set.Split('|')[0], lot.Set.Split('|')[1], nom))
                .FirstOrDefault();
        }

        return f with
        {
            Background = await Premier("Background"),
            Logo = await Premier("Logos", "Logo"),
            Shots = [.. new[] { await Premier("Snap"), await Premier("Title") }.OfType<string>()],
        };
    }

    public override bool NeedsCompletion => true;

    /// <summary>Le jeton n'est ajouté qu'au moment de l'envoi : il n'est jamais gardé avec les résultats.</summary>
    public override async Task<HttpRequestMessage> ImageRequestAsync(
        Call call,
        IReadOnlyDictionary<string, string> keys,
        Uri url
    ) => Get($"{url.AbsoluteUri}&accessToken={Q(await JetonAsync(call, keys))}", keys["key"]);
}
