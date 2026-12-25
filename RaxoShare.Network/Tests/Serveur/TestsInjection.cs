using System.Collections;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using RaxoShare.Commun;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

/// <summary>
/// Saisies hostiles dans tous les formulaires. Le serveur n'a pas de base SQL ; ces tests vérifient qu'aucun texte n'y
/// est jamais interprété. Les routes sont découvertes toutes seules : un formulaire ajouté plus tard est contrôlé sans
/// rien changer ici.
/// </summary>
public class TestsInjection
{
    static readonly string MotDePasse = MotsDePasseEssai.Pour("fondateur");

    static readonly string[] Hostiles =
    [
        "' OR '1'='1",
        "admin'--",
        "\" OR \"\"=\"",
        "'; DROP TABLE users; --",
        "1 UNION SELECT login, hash FROM users",
        "%' AND SLEEP(5)#",
        "<script>alert(1)</script>",
        "\"},\"Role\":\"founder\",{\"",
        "{\"$ne\":null}",
        "../../../raxoshare.json",
        "..\\..\\secrets.dat",
        "C:\\Windows\\win.ini",
        "$(calc)",
        "`calc`",
        "a & calc.exe",
        "{{7*7}}",
        "%s%n%00",
        "x\0y",
        "a\r\nSet-Cookie: x=1",
        "\u202Eexe.gpj",
        new string('A', 20_000),
    ];

    /// <summary>Arrêt du serveur, déconnexion, attente longue, contact d'un site extérieur.</summary>
    static readonly string[] Ecartees =
    [
        "/api/admin/restart",
        "/api/logout",
        "/api/agent/commands",
        "/api/admin/tools/{id}/check",
        "/api/admin/tools/{id}/install",
        "/api/admin/domain/retry",
        "/api/admin/updates/check",
    ];

    /// <summary>Remplit tous les champs d'un formulaire : texte partout, ou null partout si texte est null.</summary>
    static object? Remplir(Type type, string? texte, int profondeur = 0)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;

        if (texte is null && profondeur > 0 && !type.IsValueType)
        {
            return null;
        }

        if (type == typeof(string))
        {
            return texte;
        }

        if (type == typeof(bool))
        {
            return true;
        }

        if (type == typeof(DateTimeOffset))
        {
            return DateTimeOffset.UtcNow;
        }

        if (type.IsPrimitive)
        {
            return 1;
        }

        if (profondeur > 5)
        {
            return null;
        }

        if (type.IsGenericType && typeof(IDictionary).IsAssignableFrom(type))
        {
            var valeur = Remplir(type.GetGenericArguments()[1], texte, profondeur + 1);
            return new Dictionary<string, object?> { [texte ?? "x"] = valeur };
        }

        if (typeof(IEnumerable).IsAssignableFrom(type))
        {
            var contenu = type.IsArray ? type.GetElementType()! : type.GetGenericArguments()[0];
            return new[] { Remplir(contenu, texte, profondeur + 1) };
        }

        return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(propriete =>
                propriete.GetIndexParameters().Length == 0
                && propriete.GetMethod!.IsDefined(typeof(CompilerGeneratedAttribute))
            )
            .ToDictionary(
                propriete => JsonNamingPolicy.CamelCase.ConvertName(propriete.Name),
                propriete => Remplir(propriete.PropertyType, texte, profondeur + 1)
            );
    }

    static async Task<(WebApplication App, HttpClient Http, string Dossier)> DemarrerAsync()
    {
        var dossier = Directory.CreateTempSubdirectory("raxo-injection-").FullName;
        int port;

        using (var ecouteur = new TcpListener(IPAddress.Loopback, 0))
        {
            ecouteur.Start();
            port = ((IPEndPoint)ecouteur.LocalEndpoint).Port;
        }

        var app = ApplicationServeur.Build([
            $"--RAXO_DATA={Path.Combine(dossier, "data")}",
            $"--RAXO_LIBRARY={dossier}",
            $"--RAXO_PORT={port}",
            $"--RAXO_RELEASES={dossier}",
            "--RAXO_MISES_A_JOUR=false",
        ]);

        await app.StartAsync();

        var http = new HttpClient(
            new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (_, _, _, _) => true,
                AllowAutoRedirect = false,
            }
        )
        {
            BaseAddress = new($"https://localhost:{port}/"),
        };

        return (app, http, dossier);
    }

    static async Task EssayerRouteAsync(HttpClient http, RouteEndpoint route, string chemin, List<string> echecs)
    {
        var methode = route.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.FirstOrDefault() ?? "GET";
        var corps = route.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType;

        var champs = route
            .Metadata.OfType<MethodInfo>()
            .FirstOrDefault()
            ?.GetParameters()
            .Where(parametre => parametre.ParameterType == typeof(string) && !chemin.Contains("{" + parametre.Name))
            .Select(parametre => parametre.Name!)
            .ToList()
            ?? [];

        // Le texte nul n'a de sens que dans le corps ; une route sans aucun champ n'est essayée qu'une fois.
        IEnumerable<string?> textes =
            corps is null && champs.Count == 0 && !chemin.Contains('{') ? ["x"] : Hostiles.Append(null);

        foreach (var texte in textes)
        {
            var court = texte ?? "x";
            var saisi = Uri.EscapeDataString(court.Length > 1500 ? court[..1500] : court);

            var adresse = Regex.Replace(
                chemin,
                @"\{[^}]*(\{[^}]*\})*[^}]*\}",
                chemin.Contains("regex") ? "x" : saisi.Replace("$", "$$")
            );

            using var requete = new HttpRequestMessage(
                new HttpMethod(methode),
                adresse + "?" + string.Join('&', champs.Select(champ => $"{champ}={saisi}"))
            );

            if (corps is not null)
            {
                requete.Content = JsonContent.Create(Remplir(corps, texte));
            }

            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var reponse = await http.SendAsync(requete, limite.Token);

            // 502 et 503 sont des réponses prévues (service extérieur ou dossier absent) ; 500 est une erreur non
            // maîtrisée.
            if (reponse.StatusCode == HttpStatusCode.InternalServerError)
            {
                echecs.Add($"{methode} {chemin} ← {(texte is null ? "null" : texte[..Math.Min(40, texte.Length)])}");
            }

            if (reponse.Headers.Contains("Set-Cookie"))
            {
                echecs.Add($"{chemin} : en-tête injecté");
            }
        }
    }

    [Fact]
    public async Task No_form_interprets_what_is_typed()
    {
        var (app, http, dossier) = await DemarrerAsync();
        await using var fermeture = app;
        using var client = http;
        var temoin = Path.Combine(dossier, "temoin.txt");
        File.WriteAllText(temoin, "intact");
        var membres = app.Services.GetRequiredService<DepotMembres>();
        membres.Setup(new(membres.SetupCode, "chef", MotDePasse));
        http.DefaultRequestHeaders.Authorization = new("Bearer", membres.Login(new("chef", MotDePasse, "PC"))!.Token);

        var routes = app
            .Services.GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(route => (Chemin: "/" + route.RoutePattern.RawText!.Trim('/'), Route: route))
            .Where(paire => paire.Chemin.StartsWith("/api/") && !Ecartees.Contains(paire.Chemin))
            .ToList();

        Assert.True(routes.Count > 80, $"{routes.Count} routes seulement");
        var echecs = new List<string>();

        foreach (var (chemin, route) in routes)
        {
            await EssayerRouteAsync(http, route, chemin, echecs);
        }

        Assert.True(echecs.Count == 0, string.Join('\n', echecs.Distinct()));

        // Rien n'a été détruit ni obtenu : même fondateur, un seul, et les données se relisent.
        Assert.Equal("intact", File.ReadAllText(temoin));
        Assert.NotNull(membres.Login(new("chef", MotDePasse, null)));
        var comptes = BaseComptes.Load(Path.Combine(dossier, "data", "raxoshare.json"));
        Assert.Equal("chef", Assert.Single(comptes.Users, compte => compte.Role == Roles.Founder).Login);
        Assert.True((await http.GetAsync("api/me")).IsSuccessStatusCode);
        await app.StopAsync();
        Directory.Delete(dossier, true);
    }

    [Fact]
    public void Hostile_logins_open_nothing_and_are_kept_as_plain_text()
    {
        var dossier = Directory.CreateTempSubdirectory("raxo-injection-").FullName;
        var membres = new DepotMembres(dossier);
        membres.Setup(new(membres.SetupCode, "chef", MotDePasse));

        foreach (var texte in Hostiles)
        {
            Assert.Null(membres.Login(new(texte, texte, "PC")));
            Assert.Null(membres.Login(new("chef", texte, "PC")));
            Assert.Null(membres.Login(new("chef" + texte, MotDePasse, "PC")));
            Assert.Null(membres.Authenticate(texte));
        }

        Assert.Null(membres.Login(new(null!, null!, null)));
        // Un pseudo hostile reste un simple texte, avec le rôle prévu.
        var fondateur = membres.Authenticate(membres.Login(new("chef", MotDePasse, null))!.Token)!;
        const string nom = "x\",\"Role\":\"founder";
        membres.AddUser(fondateur, new(nom, "", MotsDePasseEssai.Pour("membre"), Roles.Member));
        var relus = new DepotMembres(dossier);
        var moi = relus.Me(relus.Authenticate(relus.Login(new(nom, MotsDePasseEssai.Pour("membre"), null))!.Token)!);
        Assert.Equal((nom, Roles.Member), (moi.Name, moi.Role));
        Directory.Delete(dossier, true);
    }

    /// <summary>
    /// Le titre saisi part dans la requête d'IGDB, écrite dans son propre langage : il ne doit pas pouvoir en sortir.
    /// </summary>
    [Fact]
    public async Task Search_text_cannot_leave_its_quotes()
    {
        var envoyes = new List<string>();

        async Task<JsonElement> Appeler(HttpRequestMessage requete)
        {
            if (requete.RequestUri!.Host == "id.twitch.tv")
            {
                return JsonDocument.Parse("""{"access_token":"jeton","expires_in":3600}""").RootElement;
            }

            envoyes.Add(await requete.Content!.ReadAsStringAsync());
            return JsonDocument.Parse("[]").RootElement;
        }

        var igdb = ServiceVisuels.All.Single(fournisseur => fournisseur.Id == "igdb");
        var cles = new Dictionary<string, string> { ["id"] = "a", ["secret"] = "b" };

        foreach (var texte in Hostiles)
        {
            await igdb.SearchAsync(Appeler, cles, new(texte));
        }

        Assert.Equal(Hostiles.Length, envoyes.Count);

        Assert.All(envoyes, requete =>
        {
            Assert.StartsWith("search \"", requete);
            Assert.Equal(2, requete.Count(caractere => caractere == '"'));
            Assert.True(requete[..requete.LastIndexOf('"')].IndexOfAny([';', '\\']) < 0);
        });
    }
}
