using System.Net.Http.Headers;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RaxoShare.Network.Client;

/// <summary>
/// Bibliothèque Epic Games. Epic ne propose pas d'accès officiel aux autres logiciels : celui-ci passe par l'identifiant
/// public de son launcher, comme Legendary et Heroic (github.com/derrod/legendary).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class BoutiqueEpic(ClientBoutiques client) : BoutiqueExterne
{
    const string IdentifiantClient = "34a02cf8f4414e29b15921876da36f9a";

    /// <summary>Valeur publique, la même dans tous les exemplaires du launcher Epic : ce n'est pas un secret.</summary>
    const string CodeClient = "daafbccc737745039dffe53d94fc76cf";

    const string Jeton = "https://account-public-service-prod03.ol.epicgames.com/account/api/oauth/token";
    const string Possessions = "https://library-service.live.use1a.on.epicgames.com/library/api/public/items";
    const string Catalogue = "https://catalog-public-service-prod06.ol.epicgames.com/catalog/api/shared/namespace/";

    /// <summary>Contenus de l'Unreal Engine, qui ne sont pas des jeux.</summary>
    const string EspaceUnreal = "ue";

    /// <summary>Versions de test réservées aux studios.</summary>
    const string EspacePrive = "PRIVATE";

    const int PagesMaximum = 200;
    const int DemandesSimultanees = 8;

    /// <summary>Boîte verticale, puis ses remplaçantes.</summary>
    static readonly string[] TypesJaquette = ["DieselGameBoxTall", "OfferImageTall", "DieselGameBox"];

    static readonly string[] CategoriesHorsJeu = ["digitalextras", "plugins", "plugins/engine"];

    [GeneratedRegex("authorizationCode\"?\\s*[:=]\\s*\"?([0-9a-fA-F]{32})")]
    private static partial Regex CodeDansPage();

    [GeneratedRegex("^\"?([0-9a-fA-F]{32})\"?$")]
    private static partial Regex FormeCode();

    sealed record Possession(string Namespace, string CatalogId, string AppName);

    public override string Id => IdentifiantsBoutiques.Epic;
    public override string Name => "Epic Games";
    public override string ClientName => "Epic Games Launcher";
    public override string Protocol => "com.epicgames.launcher";

    public override string Instructions =>
        "Connectez-vous à Epic Games dans le navigateur. Une page de texte s'affiche ensuite : copiez tout son contenu ici, ou seulement la valeur « authorizationCode ».";

    public override string LinkAddress =>
        "https://www.epicgames.com/id/login?redirectUrl="
        + Uri.EscapeDataString(
            $"https://www.epicgames.com/id/api/redirect?clientId={IdentifiantClient}&responseType=code"
        );

    public override string LinkAddressLabel => "Se connecter à Epic Games";
    public override string CodeLabel => "Contenu de la page (authorizationCode)";

    public override string RefusedText =>
        "Epic Games refuse ce code. Il ne sert qu'une fois et expire vite : connectez-vous de nouveau pour en obtenir un autre.";

    /// <summary>Accepte tout le contenu de la page ou le code seul.</summary>
    public static string ReadCode(string saisie)
    {
        var texte = saisie.Trim();
        var page = CodeDansPage().Match(texte);
        var code = FormeCode().Match(texte);

        if (page.Success)
        {
            return page.Groups[1].Value;
        }

        if (code.Success)
        {
            return code.Groups[1].Value;
        }

        throw new ArgumentException(
            "Le code est introuvable. Si la page affiche « authorizationCode: null », reconnectez-vous à Epic Games."
        );
    }

    public override async Task<SessionBoutique> LinkAsync(string compte, string code)
    {
        var reponse = await DemanderJetonAsync("authorization_code", "code", ReadCode(code));
        var identifiant = Required(reponse, "account_id");
        var nom = LecteurJson.Text(reponse, "displayName") ?? identifiant;

        return new SessionBoutique(
            new CompteExterne(Id, identifiant, nom, Required(reponse, "refresh_token")),
            Required(reponse, "access_token")
        );
    }

    public override async Task<SessionBoutique> RenewAsync(CompteExterne compte)
    {
        var reponse = await DemanderJetonAsync("refresh_token", "refresh_token", compte.Secret);
        var renouvele = compte with { Secret = Required(reponse, "refresh_token") };

        return new SessionBoutique(renouvele, Required(reponse, "access_token"));
    }

    Task<JsonElement> DemanderJetonAsync(string genre, string champ, string valeur)
    {
        var identite = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{IdentifiantClient}:{CodeClient}"));

        var champs = new Dictionary<string, string>
        {
            ["grant_type"] = genre,
            [champ] = valeur,
            ["token_type"] = "eg1",
        };

        var demande = new HttpRequestMessage(HttpMethod.Post, Jeton) { Content = new FormUrlEncodedContent(champs) };
        demande.Headers.Authorization = new AuthenticationHeaderValue("Basic", identite);
        return client.SendAsync(Name, demande);
    }

    public override async Task<List<JeuExterne>> GamesAsync(SessionBoutique session)
    {
        var possessions = await LirePossessionsAsync(session.AccessToken);
        var connus = session.Account.Games.ToDictionary(jeu => jeu.Id);
        var fiches = new List<Task<JeuExterne?>>();
        var jeux = new List<JeuExterne>();
        using var acces = new SemaphoreSlim(DemandesSimultanees);

        foreach (var possession in possessions)
        {
            var connu = connus.GetValueOrDefault(possession.AppName);

            // Le catalogue se lit jeu par jeu : ceux déjà connus ne sont pas redemandés.
            if (connu is not null)
            {
                jeux.Add(connu);
            }
            else
            {
                fiches.Add(LireFicheAsync(possession, session.AccessToken, acces));
            }
        }

        foreach (var jeu in await Task.WhenAll(fiches))
        {
            if (jeu is not null)
            {
                jeux.Add(jeu);
            }
        }

        return jeux;
    }

    async Task<List<Possession>> LirePossessionsAsync(string jeton)
    {
        var trouvees = new Dictionary<string, Possession>();
        string? suite = null;

        for (var page = 0; page < PagesMaximum; page++)
        {
            var adresse = Possessions + "?includeMetadata=true";

            if (!string.IsNullOrEmpty(suite))
            {
                adresse += "&cursor=" + Uri.EscapeDataString(suite);
            }

            var reponse = await client.GetAsync(Name, adresse, jeton);

            foreach (var element in LecteurJson.List(reponse, "records"))
            {
                var espace = LecteurJson.Text(element, "namespace");
                var fiche = LecteurJson.Text(element, "catalogItemId");
                var application = LecteurJson.Text(element, "appName");

                if (espace is null || fiche is null || application is null)
                {
                    continue;
                }

                if (espace == EspaceUnreal || LecteurJson.Text(element, "sandboxType") == EspacePrive)
                {
                    continue;
                }

                trouvees[application] = new Possession(espace, fiche, application);
            }

            suite = LecteurJson.Text(LecteurJson.Child(reponse, "responseMetadata"), "nextCursor");

            if (string.IsNullOrEmpty(suite))
            {
                break;
            }
        }

        return [.. trouvees.Values];
    }

    async Task<JeuExterne?> LireFicheAsync(Possession possession, string jeton, SemaphoreSlim acces)
    {
        var espace = Uri.EscapeDataString(possession.Namespace);
        var fiche = Uri.EscapeDataString(possession.CatalogId);
        JsonElement reponse;

        await acces.WaitAsync();

        try
        {
            reponse = await client.GetAsync(
                Name,
                $"{Catalogue}{espace}/bulk/items?id={fiche}&includeDLCDetails=false&includeMainGameDetails=true&country=FR&locale=fr",
                jeton
            );
        }
        finally
        {
            acces.Release();
        }

        return Convertir(possession, LecteurJson.Child(reponse, possession.CatalogId));
    }

    /// <summary>Jeu de cette fiche, ou null pour une extension, un bonus ou un contenu retiré.</summary>
    JeuExterne? Convertir(Possession possession, JsonElement fiche)
    {
        var titre = LecteurJson.Text(fiche, "title");
        var jeuPrincipal = LecteurJson.Child(fiche, "mainGameItem");

        if (string.IsNullOrWhiteSpace(titre) || jeuPrincipal.ValueKind == JsonValueKind.Object)
        {
            return null;
        }

        foreach (var categorie in LecteurJson.List(fiche, "categories"))
        {
            if (CategoriesHorsJeu.Contains(LecteurJson.Text(categorie, "path")))
            {
                return null;
            }
        }

        return new JeuExterne(
            Id,
            possession.AppName,
            titre,
            $"{possession.Namespace}:{possession.CatalogId}:{possession.AppName}",
            TrouverJaquette(fiche),
            0
        );
    }

    static string? TrouverJaquette(JsonElement fiche)
    {
        var images = LecteurJson.List(fiche, "keyImages");

        foreach (var type in TypesJaquette)
        {
            foreach (var image in images)
            {
                if (LecteurJson.Text(image, "type") == type)
                {
                    return LecteurJson.Text(image, "url");
                }
            }
        }

        return null;
    }

    public override HashSet<string> InstalledIds()
    {
        var donnees = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        return ReadManifests(Path.Combine(donnees, "Epic", "EpicGamesLauncher", "Data", "Manifests"));
    }

    /// <summary>Jeux installés d'après les fiches « .item » du launcher Epic.</summary>
    public static HashSet<string> ReadManifests(string dossier)
    {
        var installes = new HashSet<string>();

        if (!Directory.Exists(dossier))
        {
            return installes;
        }

        foreach (var fichier in Directory.EnumerateFiles(dossier, "*.item"))
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllBytes(fichier));
                var application = LecteurJson.Text(document.RootElement, "AppName");

                if (application is not null)
                {
                    installes.Add(application);
                }
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException or JsonException)
            {
                // Installation en cours : relue au prochain passage.
            }
        }

        return installes;
    }

    public override string OpenAddress(JeuExterne jeu, bool installe)
    {
        var application = "com.epicgames.launcher://apps/" + Uri.EscapeDataString(jeu.LaunchId);

        if (installe)
        {
            return application + "?action=launch&silent=true";
        }

        return application + "?action=install";
    }
}
