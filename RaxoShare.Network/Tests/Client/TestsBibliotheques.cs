using System.Net;
using System.Runtime.Versioning;
using System.Text;
using RaxoShare.Network.Client;

namespace RaxoShare.Network.Tests;

[SupportedOSPlatform("windows")]
public sealed class TestsBibliotheques : IDisposable
{
    const string Cle = "0123456789ABCDEF0123456789ABCDEF";
    const string SteamId = "76561197960435530";
    const string ApiSteam = "https://api.steampowered.com/";
    const string JetonGog = "https://auth.gog.com/token";
    const string ListeGog = "https://embed.gog.com/account/getFilteredProducts?mediaType=1&page=";
    const string JetonEpic = "https://account-public-service-prod03.ol.epicgames.com/account/api/oauth/token";
    const string ListeEpic = "https://library-service.live.use1a.on.epicgames.com/library/api/public/items";
    const string CatalogueEpic =
        "https://catalog-public-service-prod06.ol.epicgames.com/catalog/api/shared/namespace/";

    readonly string _dossier = Directory.CreateTempSubdirectory("raxoshare-boutiques-").FullName;
    readonly BoutiquesFictives _internet = new();

    string Fichier => Path.Combine(_dossier, "bibliotheques.dat");
    string Images => Path.Combine(_dossier, "images");

    GestionnaireBibliotheques Ouvrir() => new(Fichier, Images, _internet);

    public void Dispose() => Directory.Delete(_dossier, true);

    void PreparerSteam()
    {
        _internet.Answer(
            ApiSteam + "ISteamUser/GetPlayerSummaries",
            """{"response":{"players":[{"personaname":"Raxo"}]}}"""
        );

        _internet.Answer(
            ApiSteam + "IPlayerService/GetOwnedGames",
            """{"response":{"game_count":2,"games":[{"appid":620,"name":"Portal 2","playtime_forever":90},{"appid":10,"name":"Counter-Strike","playtime_forever":0}]}}"""
        );

        _internet.Answer(
            ApiSteam + "IStoreBrowseService/GetItems",
            """{"response":{"store_items":[{"appid":620,"assets":{"asset_url_format":"steam/apps/620/${FILENAME}?t=1","library_capsule":"abc/capsule.jpg"}}]}}"""
        );
    }

    [Fact]
    public async Task Steam_games_are_read_and_kept_encrypted()
    {
        PreparerSteam();
        await Ouvrir().LinkAsync(IdentifiantsBoutiques.Steam, SteamId, Cle);

        var contenu = Encoding.UTF8.GetString(File.ReadAllBytes(Fichier));
        var compte = Ouvrir().Account(IdentifiantsBoutiques.Steam);

        Assert.DoesNotContain(Cle, contenu);
        Assert.DoesNotContain("Portal", contenu);
        Assert.NotNull(compte);
        Assert.Equal("Raxo", compte.Name);
        Assert.Equal(["Portal 2", "Counter-Strike"], compte.Games.Select(jeu => jeu.Title));
        Assert.Equal(5400, compte.Games[0].Seconds);
        Assert.EndsWith("steam/apps/620/abc/capsule.jpg?t=1", compte.Games[0].Cover);
        Assert.EndsWith("steam/apps/10/library_600x900.jpg", compte.Games[1].Cover);
    }

    [Fact]
    public async Task Steam_profile_address_is_accepted()
    {
        PreparerSteam();

        _internet.Answer(
            ApiSteam + "ISteamUser/ResolveVanityURL",
            """{"response":{"steamid":"SteamId","success":1}}""".Replace("SteamId", SteamId)
        );

        var bibliotheques = Ouvrir();
        await bibliotheques.LinkAsync(IdentifiantsBoutiques.Steam, "https://steamcommunity.com/id/raxo/", Cle);

        Assert.Equal(SteamId, bibliotheques.Account(IdentifiantsBoutiques.Steam)!.AccountId);
        Assert.Contains(_internet.Requests, demande => demande.Contains("vanityurl=raxo "));
    }

    [Fact]
    public async Task Refused_key_and_private_profile_are_explained_and_link_nothing()
    {
        var bibliotheques = Ouvrir();
        _internet.Answer(ApiSteam, "", HttpStatusCode.Unauthorized);

        var refus = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            bibliotheques.LinkAsync(IdentifiantsBoutiques.Steam, SteamId, Cle)
        );

        Assert.Contains("refuse cette clé", refus.Message);
        Assert.DoesNotContain(Cle, refus.ToString());

        var prive = new BoutiquesFictives();
        prive.Answer(ApiSteam + "ISteamUser", """{"response":{"players":[{"personaname":"Raxo"}]}}""");
        prive.Answer(ApiSteam + "IPlayerService", """{"response":{}}""");

        var cache = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new GestionnaireBibliotheques(Fichier, Images, prive).LinkAsync(IdentifiantsBoutiques.Steam, SteamId, Cle)
        );

        Assert.Contains("Détails des jeux", cache.Message);
        Assert.Empty(bibliotheques.Accounts);
        Assert.False(File.Exists(Fichier));
    }

    void PreparerGog()
    {
        _internet.Answer(
            JetonGog,
            """{"access_token":"acces","refresh_token":"premier","user_id":"42","expires_in":3600}"""
        );

        _internet.Answer("https://embed.gog.com/userData.json", """{"username":"raxo"}""");
        _internet.Answer(ListeGog + "1", """{"totalPages":2,"products":[{"id":1207658924,"title":"The Witcher"}]}""");
        _internet.Answer(ListeGog + "2", """{"totalPages":2,"products":[{"id":7,"title":"Gwent"}]}""");
    }

    [Fact]
    public async Task Gog_reads_every_page_and_keeps_the_renewed_token()
    {
        PreparerGog();
        var bibliotheques = Ouvrir();

        await bibliotheques.LinkAsync(
            IdentifiantsBoutiques.Gog,
            "",
            "https://embed.gog.com/on_login_success?origin=client&code=le-code_123"
        );

        Assert.Contains(_internet.Requests, demande => demande.Contains("&code=le-code_123&"));
        Assert.Equal(["The Witcher", "Gwent"], bibliotheques.Accounts[0].Games.Select(jeu => jeu.Title));

        // La liste échoue après le renouvellement : le nouveau jeton doit tout de même être gardé.
        _internet.Answer(JetonGog, """{"access_token":"acces","refresh_token":"second","user_id":"42"}""");
        _internet.Answer(ListeGog + "1", "", HttpStatusCode.BadGateway);
        await bibliotheques.RefreshAsync(true);

        Assert.NotNull(bibliotheques.Error(IdentifiantsBoutiques.Gog));
        Assert.Equal("second", Ouvrir().Accounts[0].Secret);
        Assert.Equal(2, Ouvrir().Accounts[0].Games.Count);
    }

    [Fact]
    public async Task Refused_renewal_asks_to_link_again_and_keeps_the_games()
    {
        PreparerGog();
        var bibliotheques = Ouvrir();
        await bibliotheques.LinkAsync(IdentifiantsBoutiques.Gog, "", "?code=abc");

        _internet.Answer(JetonGog, """{"error":"invalid_grant"}""", HttpStatusCode.BadRequest);
        await bibliotheques.RefreshAsync(true);

        Assert.True(bibliotheques.Accounts[0].Expired);
        Assert.Equal(2, bibliotheques.Accounts[0].Games.Count);
        Assert.False(bibliotheques.Refreshing);
    }

    [Fact]
    public async Task Recent_library_is_not_read_again()
    {
        PreparerGog();
        var bibliotheques = Ouvrir();
        await bibliotheques.LinkAsync(IdentifiantsBoutiques.Gog, "", "?code=abc");
        var demandes = _internet.Requests.Count;

        await bibliotheques.RefreshAsync(false);

        Assert.Equal(demandes, _internet.Requests.Count);
    }

    [Fact]
    public async Task Epic_skips_extensions_and_asks_only_for_new_games()
    {
        var bibliotheques = Ouvrir();

        _internet.Answer(
            JetonEpic,
            """{"access_token":"acces","refresh_token":"suite","account_id":"compte","displayName":"Raxo"}"""
        );

        _internet.Answer(ListeEpic + "?includeMetadata=true&cursor=page2", """{"responseMetadata":{},"records":[{"namespace":"ue","catalogItemId":"c4","appName":"Moteur"},{"namespace":"n3","catalogItemId":"c3","appName":"Prive","sandboxType":"PRIVATE"}]}""");
        _internet.Answer(ListeEpic, """{"responseMetadata":{"nextCursor":"page2"},"records":[{"namespace":"n1","catalogItemId":"c1","appName":"Jeu"},{"namespace":"n1","catalogItemId":"c2","appName":"Extension"}]}""");
        _internet.Answer(CatalogueEpic + "n1/bulk/items?id=c1", """{"c1":{"title":"Mon jeu","categories":[{"path":"games"}],"keyImages":[{"type":"Thumbnail","url":"https://a/petit"},{"type":"DieselGameBoxTall","url":"https://a/grand"}]}}""");
        _internet.Answer(CatalogueEpic + "n1/bulk/items?id=c2", """{"c2":{"title":"Extension","mainGameItem":{"id":"c1"}}}""");

        await bibliotheques.LinkAsync(
            IdentifiantsBoutiques.Epic,
            "",
            """{"redirectUrl":"https://localhost","authorizationCode":"0123456789abcdef0123456789abcdef","sid":null}"""
        );

        var jeu = Assert.Single(bibliotheques.Accounts[0].Games);
        var boutique = bibliotheques.Store(IdentifiantsBoutiques.Epic);

        Assert.Equal("https://a/grand", jeu.Cover);
        Assert.Equal(
            "com.epicgames.launcher://apps/n1%3Ac1%3AJeu?action=launch&silent=true",
            boutique.OpenAddress(jeu, true)
        );
        Assert.Contains(_internet.Requests, demande => demande.Contains("code=0123456789abcdef0123456789abcdef"));

        await bibliotheques.RefreshAsync(true);
        Assert.Single(_internet.Requests, demande => demande.Contains("items?id=c1"));
        Assert.Single(bibliotheques.Accounts[0].Games);
    }

    [Fact]
    public async Task Covers_are_downloaded_once_and_removed_with_the_account()
    {
        PreparerSteam();
        _internet.Answer("https://shared.steamstatic.com/", "image");
        var bibliotheques = Ouvrir();
        await bibliotheques.LinkAsync(IdentifiantsBoutiques.Steam, SteamId, Cle);
        var jeu = bibliotheques.Accounts[0].Games[0];

        await bibliotheques.CoverAsync(jeu);
        await bibliotheques.CoverAsync(jeu);

        Assert.Single(_internet.Requests, demande => demande.StartsWith("https://shared.steamstatic.com/"));
        Assert.Single(Directory.GetFiles(Images));

        bibliotheques.Unlink(IdentifiantsBoutiques.Steam);
        Assert.Empty(Directory.GetFiles(Images));
        Assert.Empty(Ouvrir().Accounts);
    }

    [Fact]
    public async Task Insecure_cover_address_is_refused()
    {
        var jeu = new JeuExterne(IdentifiantsBoutiques.Epic, "Jeu", "Jeu", "n:c:Jeu", "http://exemple.fr/image", 0);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Ouvrir().CoverAsync(jeu));
        Assert.Empty(_internet.Requests);
    }

    [Fact]
    public void Damaged_file_gives_an_empty_library()
    {
        File.WriteAllText(Fichier, "abîmé");
        Assert.Empty(Ouvrir().Accounts);
    }

    [Fact]
    public void Steam_installation_gives_the_recent_account_and_installed_games()
    {
        var steam = Path.Combine(_dossier, "Steam");
        var autre = Path.Combine(_dossier, "Autre disque");
        Directory.CreateDirectory(Path.Combine(steam, "config"));
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
        Directory.CreateDirectory(Path.Combine(autre, "steamapps"));

        File.WriteAllText(
            Path.Combine(steam, "config", "loginusers.vdf"),
            $$"""
            "users"
            {
                "76561197960000001" { "AccountName" "ancien" "MostRecent" "0" }
                "{{SteamId}}" { "AccountName" "raxo" "MostRecent" "1" }
            }
            """
        );

        File.WriteAllText(
            Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
            "\"path\"\t\t\"" + autre.Replace(@"\", @"\\") + "\"\n\"path\" \"Z:\\\\absent\""
        );

        File.WriteAllText(Path.Combine(steam, "steamapps", "appmanifest_620.acf"), "\"StateFlags\" \"4\"");
        File.WriteAllText(Path.Combine(steam, "steamapps", "appmanifest_10.acf"), "\"StateFlags\" \"1026\"");
        File.WriteAllText(Path.Combine(autre, "steamapps", "appmanifest_70.acf"), "\"StateFlags\" \"6\"");

        var installation = new InstallationSteam(steam);
        Assert.Equal(SteamId, installation.RecentAccount());
        Assert.Equal(["620", "70"], installation.InstalledIds().Order());
    }

    [Fact]
    public void Epic_manifests_give_installed_games()
    {
        File.WriteAllText(Path.Combine(_dossier, "a.item"), """{"AppName":"Jeu"}""");
        File.WriteAllText(Path.Combine(_dossier, "b.item"), "{");
        Assert.Equal(["Jeu"], BoutiqueEpic.ReadManifests(_dossier));
    }

    [Theory]
    [InlineData("")]
    [InlineData("https://www.gog.com/account")]
    public void Address_without_code_is_refused(string saisie)
    {
        Assert.Throws<ArgumentException>(() => BoutiqueGog.ReadCode(saisie));
        Assert.Throws<ArgumentException>(() => BoutiqueEpic.ReadCode(saisie));
    }
}
