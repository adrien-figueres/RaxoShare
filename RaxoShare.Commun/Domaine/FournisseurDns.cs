using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RaxoShare.Commun;

/// <summary>
/// Erreur compréhensible par l'utilisateur, renvoyée par un fournisseur ou l'autorité de certification.
/// </summary>
public sealed class DomaineException(string message) : Exception(message);

/// <summary>Clé à demander pour un fournisseur.</summary>
public record CleFournisseurDns(string Id, string Label);

/// <summary>
/// Automatic : RaxoShare règle l'adresse lui-même et peut prouver par le DNS que le domaine est à vous. KeyPage : où
/// créer les clés.
/// </summary>
public record InfosFournisseurDns(
    string Id,
    string Name,
    bool Automatic,
    string Help,
    string KeyPage,
    CleFournisseurDns[] Keys
);

/// <summary>
/// Fournisseurs de noms de domaine. Le même code sert à l'installateur (vérification) et au serveur (mise à jour).
/// </summary>
public abstract class FournisseurDns : IDisposable
{
    public const string Other = "autre";

    public static readonly InfosFournisseurDns[] All =
    [
        new(
            "cloudflare",
            "Cloudflare",
            true,
            "Créez un jeton avec le modèle « Modifier la zone DNS », limité à votre domaine.",
            "https://dash.cloudflare.com/profile/api-tokens",
            [new("cloudflare-token", "Jeton d'API")]
        ),
        new(
            "ovh",
            "OVHcloud",
            true,
            "La page d'OVH est déjà remplie avec les droits nécessaires. Choisissez une validité illimitée, puis recopiez les trois clés.",
            "https://eu.api.ovh.com/createToken/?GET=/domain/zone&GET=/domain/zone/*&POST=/domain/zone/*&PUT=/domain/zone/*&DELETE=/domain/zone/*",
            [
                new("ovh-app", "Application key"),
                new("ovh-secret", "Application secret"),
                new("ovh-consumer", "Consumer key"),
            ]
        ),
        new(
            "gandi",
            "Gandi",
            true,
            "Créez un jeton d'accès personnel qui peut gérer la configuration technique du domaine. Il expire : pensez à le renouveler.",
            "https://admin.gandi.net/organizations/account/pat",
            [new("gandi-token", "Jeton d'accès personnel")]
        ),
        new(
            "duckdns",
            "DuckDNS",
            true,
            "Service gratuit. Créez votre nom en .duckdns.org sur leur site, puis recopiez le jeton affiché en haut de la page.",
            "https://www.duckdns.org",
            [new("duckdns-token", "Jeton")]
        ),
        new(
            Other,
            "Autre",
            false,
            "Chez votre fournisseur, créez vous-même un enregistrement A vers l'adresse publique ci-dessous. Si elle change, vous devrez le corriger.",
            "",
            []
        ),
    ];

    public static InfosFournisseurDns? Info(string id) => All.FirstOrDefault(fournisseur => fournisseur.Id == id);

    /// <summary>Null pour « Autre » : rien n'est réglé automatiquement. handler ne sert qu'aux tests.</summary>
    public static FournisseurDns? Open(
        string id,
        IReadOnlyDictionary<string, string> cles,
        HttpMessageHandler? gestionnaire = null
    )
    {
        string Cle(string nom)
        {
            if (cles.GetValueOrDefault(nom) is { Length: > 0 } cle)
            {
                return cle.Trim();
            }

            throw new DomaineException(
                $"Il manque une clé : {All.SelectMany(fournisseur => fournisseur.Keys).First(cleCourante => cleCourante.Id == nom).Label}."
            );
        }

        FournisseurDns? fournisseurCourant = id switch
        {
            "cloudflare" => new Cloudflare(Cle("cloudflare-token")),
            "ovh" => new Ovh(Cle("ovh-app"), Cle("ovh-secret"), Cle("ovh-consumer")),
            "gandi" => new Gandi(Cle("gandi-token")),
            "duckdns" => new DuckDns(Cle("duckdns-token")),
            Other => null,
            _ => throw new DomaineException("Fournisseur inconnu."),
        };

        // Pas de redirection : une clé ne doit jamais partir vers un autre site.
        if (fournisseurCourant is not null)
        {
            fournisseurCourant.Http = new(
                gestionnaire
                    ?? new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(10) }
            )
            {
                Timeout = TimeSpan.FromSeconds(30),
            };
        }

        return fournisseurCourant;
    }

    protected HttpClient Http = new();

    public void Dispose() => Http.Dispose();

    /// <summary>
    /// Attente conseillée avant que tous les serveurs du fournisseur connaissent un nouvel enregistrement.
    /// </summary>
    public abstract TimeSpan Settle { get; }

    /// <summary>Vérifie les clés et que ce domaine est bien géré par ce compte, sans rien modifier.</summary>
    public abstract Task CheckAsync(string hote, CancellationToken annulation = default);

    public abstract Task SetAddressAsync(string hote, IPAddress adresse, CancellationToken annulation = default);

    public abstract Task SetTextAsync(string hote, string valeur, CancellationToken annulation = default);

    public abstract Task ClearTextAsync(string hote, CancellationToken annulation = default);

    /// <summary>« a.b.exemple.fr » donne a.b.exemple.fr, b.exemple.fr, exemple.fr : la zone est l'un d'eux.</summary>
    protected static IEnumerable<string> Parents(string hote)
    {
        var parties = hote.Split('.');

        for (var i = 0; i < parties.Length - 1; i++)
        {
            yield return string.Join('.', parties[i..]);
        }
    }

    protected static string Relative(string hote, string zone) => hote == zone ? "" : hote[..^(zone.Length + 1)];

    protected static DomaineException NoZone(string hote) =>
        new(
            $"Aucun domaine de ce compte ne correspond à {hote}. Vérifiez le nom, et que la clé donne accès à ce domaine."
        );

    protected async Task<(HttpStatusCode Code, string Body)> SendAsync(
        HttpRequestMessage requete,
        CancellationToken annulation
    )
    {
        using (requete)
        {
            try
            {
                using var reponse = await Http.SendAsync(requete, annulation);
                return (reponse.StatusCode, await reponse.Content.ReadAsStringAsync(annulation));
            }
            catch (Exception erreur)
                when (erreur is HttpRequestException
                    || (erreur is TaskCanceledException && !annulation.IsCancellationRequested)
                )
            {
                throw new DomaineException("Le fournisseur ne répond pas. Vérifiez la connexion à internet de ce PC.");
            }
        }
    }

    protected static JsonNode? Parse(string corps)
    {
        try
        {
            return JsonNode.Parse(corps);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // ---------- adresse publique ----------
    /// <summary>Adresse IPv4 de ce PC vue d'internet.</summary>
    public static async Task<IPAddress> PublicAddressAsync(CancellationToken annulation = default)
    {
        using var http = new HttpClient(
            new SocketsHttpHandler
            {
                // En IPv4 : c'est l'adresse à mettre dans l'enregistrement A.
                ConnectCallback = async (contexte, jeton) =>
                {
                    var prise = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)
                    {
                        NoDelay = true,
                    };

                    try
                    {
                        await prise.ConnectAsync(contexte.DnsEndPoint, jeton);
                        return new NetworkStream(prise, true);
                    }
                    catch
                    {
                        prise.Dispose();
                        throw;
                    }
                },
            }
        )
        {
            Timeout = TimeSpan.FromSeconds(10),
        };

        foreach (var adresse in new[] { "https://one.one.one.one/cdn-cgi/trace", "https://api.ipify.org" })
        {
            try
            {
                var texte = await http.GetStringAsync(adresse, annulation);

                string ligne;

                if (
                    texte.Split('\n').FirstOrDefault(ligneCourante => ligneCourante.StartsWith("ip=")) is
                    { } ligneVoulue
                )
                {
                    ligne = ligneVoulue[3..];
                }
                else
                {
                    ligne = texte;
                }

                if (
                    IPAddress.TryParse(ligne.Trim(), out var adresseIp)
                    && adresseIp.AddressFamily == AddressFamily.InterNetwork
                )
                {
                    return adresseIp;
                }
            }
            catch (Exception erreur)
                when (erreur is HttpRequestException
                    || (erreur is TaskCanceledException && !annulation.IsCancellationRequested)
                )
            {
                // service suivant
            }
        }

        throw new DomaineException("Adresse publique introuvable. Ce PC est-il relié à internet ?");
    }

    // ---------- Cloudflare ----------
    sealed class Cloudflare(string jeton) : FournisseurDns
    {
        const string Api = "https://api.cloudflare.com/client/v4/";
        public override TimeSpan Settle => TimeSpan.FromSeconds(15);

        async Task<JsonNode?> Appeler(HttpMethod methode, string chemin, object? corps, CancellationToken annulation)
        {
            var requete = new HttpRequestMessage(methode, Api + chemin)
            {
                Content = corps is null ? null : JsonContent.Create(corps),
            };

            // TryAdd : un jeton mal recopié doit donner un message, pas une erreur de format.
            if (
                !requete.Headers.TryAddWithoutValidation("Authorization", "Bearer " + jeton)
                || jeton.Any(caractere => caractere is < '!' or > '~')
            )
            {
                throw new DomaineException("Ce jeton contient un caractère incorrect. Recopiez-le.");
            }

            var (code, texte) = await SendAsync(requete, annulation);
            var json = Parse(texte);

            if (json?["success"]?.GetValue<bool>() == true)
            {
                return json["result"];
            }

            string message;

            if (
                code is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                || (code == HttpStatusCode.BadRequest && methode == HttpMethod.Get)
            )
            {
                message = "Cloudflare refuse ce jeton. Il doit pouvoir modifier la zone DNS de votre domaine.";
            }
            else
            {
                message = $"Cloudflare a répondu : {json?["errors"]?[0]?["message"] ?? (int)code}";
            }

            throw new DomaineException(message);
        }

        async Task<string> Zone(string hote, CancellationToken annulation)
        {
            foreach (var zone in Parents(hote))
            {
                if (
                    (await Appeler(HttpMethod.Get, "zones?name=" + zone, null, annulation))?.AsArray() is
                    { Count: > 0 } trouve
                )
                {
                    return (string)trouve[0]!["id"]!;
                }
            }

            throw NoZone(hote);
        }

        async Task<List<string>> Enregistrements(string zone, string type, string hote, CancellationToken annulation) =>
            [
                .. (
                    await Appeler(HttpMethod.Get, $"zones/{zone}/dns_records?type={type}&name={hote}", null, annulation)
                )!
                    .AsArray()
                    .Select(resultat => (string)resultat!["id"]!),
            ];

        public override async Task CheckAsync(string host, CancellationToken ct) =>
            await Enregistrements(await Zone(host, ct), "A", host, ct);

        public override async Task SetAddressAsync(string host, IPAddress address, CancellationToken ct)
        {
            var zone = await Zone(host, ct);

            // proxied : les appareils doivent joindre ce PC directement, sinon le certificat et les gros
            // téléchargements ne passent pas.
            var record = new
            {
                type = "A",
                name = host,
                content = address.ToString(),
                ttl = 300,
                proxied = false,
            };

            var ancien = await Enregistrements(zone, "A", host, ct);

            await Appeler(
                ancien.Count > 0 ? HttpMethod.Put : HttpMethod.Post,
                $"zones/{zone}/dns_records" + (ancien.Count > 0 ? "/" + ancien[0] : ""),
                record,
                ct
            );

            foreach (var supplement in ancien.Skip(1))
            {
                await Appeler(HttpMethod.Delete, $"zones/{zone}/dns_records/{supplement}", null, ct);
            }
        }

        public override async Task SetTextAsync(string host, string value, CancellationToken ct)
        {
            await ClearTextAsync(host, ct);

            await Appeler(
                HttpMethod.Post,
                $"zones/{await Zone(host, ct)}/dns_records",
                new
                {
                    type = "TXT",
                    name = host,
                    content = $"\"{value}\"",
                    ttl = 60,
                },
                ct
            );
        }

        public override async Task ClearTextAsync(string host, CancellationToken ct)
        {
            var zone = await Zone(host, ct);

            foreach (var id in await Enregistrements(zone, "TXT", host, ct))
            {
                await Appeler(HttpMethod.Delete, $"zones/{zone}/dns_records/{id}", null, ct);
            }
        }
    }

    // ---------- OVHcloud ----------
    sealed class Ovh(string app, string secret, string consommateur) : FournisseurDns
    {
        const string Api = "https://eu.api.ovh.com/1.0";
        long? _decalage;
        public override TimeSpan Settle => TimeSpan.FromSeconds(60);

        async Task<JsonNode?> Appeler(HttpMethod methode, string chemin, object? corps, CancellationToken annulation)
        {
            // L'horloge d'OVH fait foi : une signature trop décalée est refusée.
            if (_decalage is null)
            {
                var horloge = await SendAsync(new(HttpMethod.Get, Api + "/auth/time"), annulation);

                _decalage = 0;

                if (long.TryParse(horloge.Body, out var temps))
                {
                    _decalage = temps - DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                }
            }

            var adresse = Api + chemin;
            var texte = corps is null ? "" : JsonSerializer.Serialize(corps);
            var tempsCourant = (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + _decalage.Value).ToString();

            var requete = new HttpRequestMessage(methode, adresse);

            if (corps is not null)
            {
                requete.Content = new StringContent(texte, Encoding.UTF8, "application/json");
            }

            // SHA-1 est imposé par l'API d'OVH ; l'échange lui-même est protégé par HTTPS.
            var signature =
                "$1$"
                + Convert.ToHexStringLower(
                    SHA1.HashData(
                        Encoding.UTF8.GetBytes(
                            string.Join('+', secret, consommateur, methode.Method, adresse, texte, tempsCourant)
                        )
                    )
                );

            foreach (
                var (nom, valeur) in new[]
                {
                    ("X-Ovh-Application", app),
                    ("X-Ovh-Consumer", consommateur),
                    ("X-Ovh-Timestamp", tempsCourant),
                    ("X-Ovh-Signature", signature),
                }
            )
            {
                requete.Headers.TryAddWithoutValidation(nom, valeur);
            }

            var (code, reponse) = await SendAsync(requete, annulation);

            if ((int)code is >= 200 and < 300)
            {
                return Parse(reponse);
            }

            string message;

            if (
                code is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                || (code == HttpStatusCode.BadRequest && methode == HttpMethod.Get)
            )
            {
                message =
                    "OVH refuse ces clés. Vérifiez les trois clés, leur validité et leurs droits sur /domain/zone.";
            }
            else
            {
                message = $"OVH a répondu : {Parse(reponse)?["message"] ?? (int)code}";
            }

            throw new DomaineException(message);
        }

        async Task<string> Zone(string hote, CancellationToken annulation)
        {
            var miens = (await Appeler(HttpMethod.Get, "/domain/zone", null, annulation))!
                .AsArray()
                .Select(zone => (string)zone!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            return Parents(hote).FirstOrDefault(miens.Contains) ?? throw NoZone(hote);
        }

        async Task<List<long>> Enregistrements(string zone, string type, string hote, CancellationToken annulation) =>
            [
                .. (
                    await Appeler(
                        HttpMethod.Get,
                        $"/domain/zone/{zone}/record?fieldType={type}&subDomain={Relative(hote, zone)}",
                        null,
                        annulation
                    )
                )!
                    .AsArray()
                    .Select(resultat => (long)resultat!),
            ];

        public override async Task CheckAsync(string host, CancellationToken ct) =>
            await Enregistrements(await Zone(host, ct), "A", host, ct);

        public override async Task SetAddressAsync(string host, IPAddress address, CancellationToken ct)
        {
            var zone = await Zone(host, ct);
            var ancien = await Enregistrements(zone, "A", host, ct);

            if (ancien.Count > 0)
            {
                await Appeler(
                    HttpMethod.Put,
                    $"/domain/zone/{zone}/record/{ancien[0]}",
                    new
                    {
                        subDomain = Relative(host, zone),
                        target = address.ToString(),
                        ttl = 300,
                    },
                    ct
                );
            }
            else
            {
                await Appeler(
                    HttpMethod.Post,
                    $"/domain/zone/{zone}/record",
                    new
                    {
                        fieldType = "A",
                        subDomain = Relative(host, zone),
                        target = address.ToString(),
                        ttl = 300,
                    },
                    ct
                );
            }

            foreach (var supplement in ancien.Skip(1))
            {
                await Appeler(HttpMethod.Delete, $"/domain/zone/{zone}/record/{supplement}", null, ct);
            }

            await Appeler(HttpMethod.Post, $"/domain/zone/{zone}/refresh", null, ct);
        }

        public override async Task SetTextAsync(string host, string value, CancellationToken ct)
        {
            var zone = await Zone(host, ct);

            foreach (var id in await Enregistrements(zone, "TXT", host, ct))
            {
                await Appeler(HttpMethod.Delete, $"/domain/zone/{zone}/record/{id}", null, ct);
            }

            await Appeler(
                HttpMethod.Post,
                $"/domain/zone/{zone}/record",
                new
                {
                    fieldType = "TXT",
                    subDomain = Relative(host, zone),
                    target = $"\"{value}\"",
                    ttl = 60,
                },
                ct
            );

            await Appeler(HttpMethod.Post, $"/domain/zone/{zone}/refresh", null, ct);
        }

        public override async Task ClearTextAsync(string host, CancellationToken ct)
        {
            var zone = await Zone(host, ct);
            var ancien = await Enregistrements(zone, "TXT", host, ct);

            foreach (var id in ancien)
            {
                await Appeler(HttpMethod.Delete, $"/domain/zone/{zone}/record/{id}", null, ct);
            }

            if (ancien.Count > 0)
            {
                await Appeler(HttpMethod.Post, $"/domain/zone/{zone}/refresh", null, ct);
            }
        }
    }

    // ---------- Gandi ----------
    sealed class Gandi(string jeton) : FournisseurDns
    {
        const string Api = "https://api.gandi.net/v5/livedns/domains";
        public override TimeSpan Settle => TimeSpan.FromSeconds(60);

        async Task<HttpStatusCode> Appeler(
            HttpMethod methode,
            string chemin,
            object? corps,
            CancellationToken annulation,
            bool absenceAdmise = false
        )
        {
            var requete = new HttpRequestMessage(methode, Api + chemin)
            {
                Content = corps is null ? null : JsonContent.Create(corps),
            };

            requete.Headers.TryAddWithoutValidation("Authorization", "Bearer " + jeton);
            var (code, texte) = await SendAsync(requete, annulation);

            if (
                (int)code is >= 200 and < 300
                || (absenceAdmise && code == HttpStatusCode.NotFound)
            )
            {
                return code;
            }

            string message;

            if (code is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                message = "Gandi refuse ce jeton. Vérifiez sa validité et ses droits sur le domaine.";
            }
            else
            {
                message = $"Gandi a répondu : {Parse(texte)?["message"] ?? (int)code}";
            }

            throw new DomaineException(message);
        }

        async Task<string> Zone(string hote, CancellationToken annulation)
        {
            foreach (var zone in Parents(hote))
            {
                if (await Appeler(HttpMethod.Get, "/" + zone, null, annulation, true) == HttpStatusCode.OK)
                {
                    return zone;
                }
            }

            throw NoZone(hote);
        }

        async Task<string> ValeurEnregistree(string hote, string type, CancellationToken annulation)
        {
            var zone = await Zone(hote, annulation);
            return $"/{zone}/records/{(Relative(hote, zone) is { Length: > 0 } nom ? nom : "@")}/{type}";
        }

        public override async Task CheckAsync(string host, CancellationToken ct) =>
            await Appeler(HttpMethod.Get, await ValeurEnregistree(host, "A", ct), null, ct, true);

        public override async Task SetAddressAsync(string host, IPAddress address, CancellationToken ct) =>
            await Appeler(
                HttpMethod.Put,
                await ValeurEnregistree(host, "A", ct),
                new { rrset_ttl = 300, rrset_values = new[] { address.ToString() } },
                ct
            );

        public override async Task SetTextAsync(string host, string value, CancellationToken ct) =>
            await Appeler(
                HttpMethod.Put,
                await ValeurEnregistree(host, "TXT", ct),
                new { rrset_ttl = 300, rrset_values = new[] { $"\"{value}\"" } },
                ct
            );

        public override async Task ClearTextAsync(string host, CancellationToken ct) =>
            await Appeler(HttpMethod.Delete, await ValeurEnregistree(host, "TXT", ct), null, ct, true);
    }

    // ---------- DuckDNS ----------
    sealed class DuckDns(string jeton) : FournisseurDns
    {
        const string Suffixe = ".duckdns.org";
        public override TimeSpan Settle => TimeSpan.FromSeconds(45);

        async Task Appeler(string hote, string changement, CancellationToken annulation)
        {
            if (!hote.EndsWith(Suffixe))
            {
                throw new DomaineException("Avec DuckDNS, le nom se termine par .duckdns.org.");
            }

            var nom = hote[..^Suffixe.Length].Split('.')[^1];

            var (_, texte) = await SendAsync(
                new(
                    HttpMethod.Get,
                    $"https://www.duckdns.org/update?domains={nom}&token={Uri.EscapeDataString(jeton)}{changement}"
                ),
                annulation
            );

            if (!texte.StartsWith("OK"))
            {
                throw new DomaineException(
                    "DuckDNS refuse ce nom ou ce jeton. Vérifiez que le nom a bien été créé avec ce compte."
                );
            }
        }

        // DuckDNS n'a pas de lecture : effacer le texte de validation est sans effet sur l'adresse.
        public override Task CheckAsync(string host, CancellationToken ct) => ClearTextAsync(host, ct);

        public override Task SetAddressAsync(string host, IPAddress address, CancellationToken ct) =>
            Appeler(host, "&ip=" + address, ct);

        public override Task SetTextAsync(string host, string value, CancellationToken ct) =>
            Appeler(host, "&txt=" + Uri.EscapeDataString(value), ct);

        public override Task ClearTextAsync(string host, CancellationToken ct) =>
            Appeler(host, "&txt=x&clear=true", ct);
    }
}
