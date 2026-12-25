using System.Net;
using System.Net.Http.Json;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RaxoShare.Commun;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

/// <summary>Nom de domaine, certificat reconnu, accès limité et sauvegardes chiffrées.</summary>
public class TestsDomaine
{
    /// <summary>Faux fournisseur : note les demandes et répond ce que le test a prévu.</summary>
    sealed class Fake(Func<string, string, (int, string)> reponse) : HttpMessageHandler
    {
        public readonly List<string> Seen = [];
        public readonly List<HttpRequestMessage> Requests = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var corps = r.Content is null ? "" : await r.Content.ReadAsStringAsync(ct);
            Seen.Add($"{r.Method} {r.RequestUri!.PathAndQuery} {corps}".Trim());
            Requests.Add(r);
            var (code, texte) = reponse($"{r.Method} {r.RequestUri.PathAndQuery}", corps);
            return new((HttpStatusCode)code) { Content = new StringContent(texte) };
        }
    }

    [Theory]
    [InlineData("jeux.exemple.fr", "jeux.exemple.fr")]
    [InlineData(" HTTPS://Jeux.Exemple.fr:8443/admin ", "jeux.exemple.fr")]
    [InlineData("été.fr", "xn--t-9fab.fr")]
    [InlineData("exemple.fr/?x=1", "exemple.fr")]
    [InlineData("localhost", null)]
    [InlineData("192.168.1.14", null)]
    [InlineData("a b.fr", null)]
    [InlineData("-x.fr", null)]
    [InlineData("exemple.fr&type=A", null)]
    public void Domain_names_are_cleaned(string saisies, string? attendu) =>
        Assert.Equal(attendu, ReglagesDomaine.Clean(saisies));

    [Fact]
    public async Task Cloudflare_finds_the_zone_and_replaces_the_address()
    {
        var web = new Fake(
            (requete, _) =>
                requete switch
                {
                    "GET /client/v4/zones?name=jeux.exemple.fr" => (200, """{"success":true,"result":[]}"""),
                    "GET /client/v4/zones?name=exemple.fr" => (200, """{"success":true,"result":[{"id":"Z"}]}"""),
                    _ when requete.StartsWith("GET") => (
                        200,
                        """{"success":true,"result":[{"id":"R1"},{"id":"R2"}]}"""
                    ),
                    _ => (200, """{"success":true,"result":{"id":"R1"}}"""),
                }
        );

        using var fournisseurDns = FournisseurDns.Open(
            "cloudflare",
            new Dictionary<string, string> { ["cloudflare-token"] = "jeton" },
            web
        )!;

        await fournisseurDns.SetAddressAsync("jeux.exemple.fr", IPAddress.Parse("203.0.113.7"));

        Assert.Contains(
            """PUT /client/v4/zones/Z/dns_records/R1 {"type":"A","name":"jeux.exemple.fr","content":"203.0.113.7","ttl":300,"proxied":false}""",
            web.Seen
        );

        Assert.Contains("DELETE /client/v4/zones/Z/dns_records/R2", web.Seen);
        Assert.All(web.Requests, requete => Assert.Equal("Bearer jeton", requete.Headers.Authorization!.ToString()));
    }

    [Fact]
    public async Task Ovh_signs_requests_and_refreshes_the_zone()
    {
        var web = new Fake(
            (requete, _) =>
                requete switch
                {
                    "GET /1.0/auth/time" => (200, "1700000000"),
                    "GET /1.0/domain/zone" => (200, """["autre.fr","exemple.fr"]"""),
                    _ when requete.StartsWith("GET") => (200, "[]"),
                    _ => (200, "null"),
                }
        );

        using var fournisseurDns = FournisseurDns.Open(
            "ovh",
            new Dictionary<string, string>
            {
                ["ovh-app"] = "AK",
                ["ovh-secret"] = "AS",
                ["ovh-consumer"] = "CK",
            },
            web
        )!;

        await fournisseurDns.SetAddressAsync("jeux.exemple.fr", IPAddress.Parse("203.0.113.7"));
        var message = web.Seen.FindIndex(demande => demande.StartsWith("POST /1.0/domain/zone/exemple.fr/record "));
        const string corps = """{"fieldType":"A","subDomain":"jeux","target":"203.0.113.7","ttl":300}""";
        Assert.EndsWith(corps, web.Seen[message]);
        var entetes = web.Requests[message].Headers;
        var temps = entetes.GetValues("X-Ovh-Timestamp").Single();
        Assert.InRange(long.Parse(temps), 1700000000, 1700000060);

        Assert.Equal(
            "$1$"
                + Convert.ToHexStringLower(
                    SHA1.HashData(
                        Encoding.UTF8.GetBytes(
                            $"AS+CK+POST+https://eu.api.ovh.com/1.0/domain/zone/exemple.fr/record+{corps}+{temps}"
                        )
                    )
                ),
            entetes.GetValues("X-Ovh-Signature").Single()
        );

        Assert.StartsWith("POST /1.0/domain/zone/exemple.fr/refresh", web.Seen[^1]);

        Assert.Contains(
            "ne correspond",
            (await Assert.ThrowsAsync<DomaineException>(() => fournisseurDns.CheckAsync("jeux.inconnu.fr"))).Message
        );
    }

    [Fact]
    public async Task Gandi_and_duckdns_use_their_own_formats()
    {
        var gandi = new Fake(
            (requete, _) =>
            {
                if (requete.EndsWith("/domains/exemple.fr"))
                {
                    return (200, "{}");
                }

                if (requete.StartsWith("GET"))
                {
                    return (404, "{}");
                }

                return (201, "{}");
            }
        );

        using (
            var fournisseurDns = FournisseurDns.Open(
                "gandi",
                new Dictionary<string, string> { ["gandi-token"] = "pat" },
                gandi
            )!
        )
        {
            await fournisseurDns.SetTextAsync("_acme-challenge.exemple.fr", "preuve");
        }

        Assert.StartsWith("PUT /v5/livedns/domains/exemple.fr/records/_acme-challenge/TXT ", gandi.Seen[^1]);

        Assert.Equal(
            "\"preuve\"",
            (string?)
                System.Text.Json.Nodes.JsonNode.Parse(gandi.Seen[^1][gandi.Seen[^1].IndexOf('{')..])!["rrset_values"]![
                    0
                ]
        );

        var duckDns = new Fake((requete, _) => (200, requete.Contains("token=bon") ? "OK" : "KO"));

        using (
            var fournisseurDns = FournisseurDns.Open(
                "duckdns",
                new Dictionary<string, string> { ["duckdns-token"] = "bon" },
                duckDns
            )!
        )
        {
            await fournisseurDns.SetTextAsync("_acme-challenge.moi.duckdns.org", "preuve");
        }

        Assert.Equal("GET /update?domains=moi&token=bon&txt=preuve", duckDns.Seen.Single());

        using var erreur = FournisseurDns.Open(
            "duckdns",
            new Dictionary<string, string> { ["duckdns-token"] = "faux" },
            duckDns
        )!;

        await Assert.ThrowsAsync<DomaineException>(() => erreur.CheckAsync("moi.duckdns.org"));

        Assert.Contains(
            "clé",
            Assert.Throws<DomaineException>(() => FournisseurDns.Open("ovh", new Dictionary<string, string>())).Message
        );
    }

    // ---------- connexions et accès ----------
    static X509Certificate2 CertificatAutoSigne(string nom)
    {
        using var cle = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var demande = new CertificateRequest("CN=" + nom, cle, HashAlgorithmName.SHA256);
        var nomsAlternatifs = new SubjectAlternativeNameBuilder();
        nomsAlternatifs.AddDnsName(nom);
        demande.CertificateExtensions.Add(nomsAlternatifs.Build());
        return demande.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(60));
    }

    static async Task<string> NomDuCertificat(int port, string hote)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, port);
        await using var ssl = new SslStream(tcp.GetStream(), false, (_, _, _, _) => true);
        await ssl.AuthenticateAsClientAsync(hote);
        return ssl.RemoteCertificate!.Subject;
    }

    [Fact]
    public async Task Domain_gets_its_certificate_and_known_launchers_keep_theirs()
    {
        var dossier = Directory.CreateTempSubdirectory("raxo-domaine-").FullName;
        var donnees = Path.Combine(dossier, "data");
        Directory.CreateDirectory(donnees);

        new ConfigurationServeur(donnees, dossier).Update(donneesCourantes =>
            donneesCourantes with
            {
                Domain = new("jeux.exemple.fr", "autre", Certificate: false, Hsts: true),
                Access = new(true, true),
            }
        );

        using (var certificat = CertificatAutoSigne("jeux.exemple.fr"))
        {
            File.WriteAllBytes(Path.Combine(donnees, "domaine.pfx"), certificat.Export(X509ContentType.Pkcs12));
        }

        int port;

        using (var ecouteur = new TcpListener(IPAddress.Loopback, 0))
        {
            ecouteur.Start();
            port = ((IPEndPoint)ecouteur.LocalEndpoint).Port;
        }

        await using var app = ApplicationServeur.Build([
            $"--RAXO_DATA={donnees}",
            $"--RAXO_LIBRARY={dossier}",
            $"--RAXO_PORT={port}",
            $"--RAXO_RELEASES={dossier}",
            "--RAXO_MISES_A_JOUR=false",
        ]);

        var service = app.Services.GetRequiredService<ServiceDomaine>();
        service.FindAddress = _ => Task.FromResult(IPAddress.Parse("203.0.113.7"));
        await app.StartAsync();
        Assert.Equal("CN=jeux.exemple.fr", await NomDuCertificat(port, "jeux.exemple.fr"));
        Assert.Equal("CN=jeux.exemple.fr", await NomDuCertificat(port, "JEUX.exemple.fr"));
        // Annonce du launcher.
        Assert.Equal("CN=jeux.exemple.fr", await NomDuCertificat(port, ReglagesDomaine.NeutralName));
        Assert.Equal("CN=localhost", await NomDuCertificat(port, "localhost"));
        Assert.Equal("CN=localhost", await NomDuCertificat(port, "ailleurs.fr"));

        using var http = new HttpClient(
            new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true }
        );

        using var direct = await http.GetAsync($"https://localhost:{port}/admin.html");
        Assert.True(direct.IsSuccessStatusCode && !direct.Headers.Contains("Strict-Transport-Security")); // depuis ce PC : autorisé

        using var nomme = new HttpRequestMessage(HttpMethod.Get, $"https://localhost:{port}/")
        {
            Headers = { Host = "jeux.exemple.fr" },
        };

        Assert.True((await http.SendAsync(nomme)).Headers.Contains("Strict-Transport-Security"));

        // Réglages par l'API : droits, conditions, clés jamais renvoyées.
        var depot = app.Services.GetRequiredService<DepotMembres>();
        depot.Setup(new(depot.SetupCode, "chef", MotsDePasseEssai.Pour("fondateur")));

        http.DefaultRequestHeaders.Authorization = new(
            "Bearer",
            depot.Login(new("chef", MotsDePasseEssai.Pour("fondateur"), "PC"))!.Token
        );

        var adresse = $"https://localhost:{port}/api/admin/domain";
        service.OpenProvider = (_, cles) =>
            cles.GetValueOrDefault("cloudflare-token") == "bon" ? null : throw new DomaineException("Clé refusée");

        async Task<HttpStatusCode> Regler(ReglagesDomaine domaine, string? cle) =>
            (
                await http.PutAsJsonAsync(
                    adresse,
                    new DemandeDomaine(
                        domaine,
                        new(true, true),
                        cle is null ? null : new() { ["cloudflare-token"] = cle }
                    )
                )
            ).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await Regler(new("jeux.exemple.fr", "cloudflare", true, false), "bon"));
        Assert.Equal(HttpStatusCode.BadRequest, await Regler(new("jeux.exemple.fr", "cloudflare", false), "mauvais"));
        Assert.Equal(HttpStatusCode.OK, await Regler(new("jeux.exemple.fr", "cloudflare", false), "bon"));
        Assert.Equal(HttpStatusCode.OK, await Regler(new("jeux.exemple.fr", "cloudflare", false), null)); // la clé enregistrée suffit
        var texte = await http.GetStringAsync(adresse);
        Assert.Contains("cloudflare-token", texte);
        Assert.DoesNotContain("\"bon\"", texte);
        Assert.Equal(HttpStatusCode.OK, await Regler(new(), null));
        Assert.Empty(new FichierSecrets(donnees).Read());
        await app.StopAsync();
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("192.168.1.20", true)]
    [InlineData("::ffff:10.0.0.4", true)]
    [InlineData("fe80::1", true)]
    [InlineData("203.0.113.9", false)]
    [InlineData("172.32.0.1", false)]
    [InlineData("::ffff:8.8.8.8", false)]
    [InlineData("2001:4860:4860::8888", false)]
    public void Internet_is_told_apart_from_the_local_network(string adresse, bool local) =>
        Assert.Equal(local, ReseauLocal.Contains(IPAddress.Parse(adresse)));

    // ---------- chiffrement ----------
    [Theory]
    [InlineData(0)]
    [InlineData(5000)]
    [InlineData(1 << 20)]
    [InlineData((2 << 20) + 17)]
    public void Sealed_files_open_only_when_intact(int taille)
    {
        var fichier = Path.GetTempFileName();

        var clair = RandomNumberGenerator.GetBytes(taille);
        var cle = RandomNumberGenerator.GetBytes(32);
        var sel = RandomNumberGenerator.GetBytes(16);

        using (var flux = FichierChiffre.Create(File.Create(fichier), cle, sel))
        {
            flux.Write(clair);
        }

        byte[] Ouvrir(byte[] cleCourante)
        {
            var memoire = new MemoryStream();
            FichierChiffre.Open(fichier, cleCourante, memoire);
            return memoire.ToArray();
        }

        Assert.Equal(clair, Ouvrir(cle));
        Assert.Equal(sel, FichierChiffre.ReadSalt(fichier));
        Assert.ThrowsAny<CryptographicException>(() => Ouvrir(RandomNumberGenerator.GetBytes(32)));
        var scelle = File.ReadAllBytes(fichier);
        var change = (byte[])scelle.Clone();
        change[^20] ^= 1;
        File.WriteAllBytes(fichier, change);
        Assert.ThrowsAny<CryptographicException>(() => Ouvrir(cle));

        if (taille > 1 << 20) // fin coupée juste après un bloc entier
        {
            File.WriteAllBytes(fichier, scelle[..(32 + (1 << 20) + 16)]);
            Assert.ThrowsAny<CryptographicException>(() => Ouvrir(cle));
        }

        File.Delete(fichier);
    }

    [Fact]
    public void Encrypted_backups_need_their_password()
    {
        var dossier = Directory.CreateTempSubdirectory("raxo-coffre-").FullName;
        var config = new ConfigurationServeur(dossier, dossier);
        var secrets = new FichierSecrets(dossier);
        var depot = new DepotMembres(dossier, config);
        depot.Setup(new(depot.SetupCode, "chef", MotsDePasseEssai.Pour("fondateur")));

        var vitrine = new ServiceVitrine(
            dossier,
            new(config, NullLogger<Bibliotheque>.Instance),
            new(config, new(dossier)),
            depot
        );

        var gardes = vitrine.SaveArticle(
            null,
            new Article("", TypesElementBloc.News, "Gardé", "", "", DateTimeOffset.UtcNow, null, "", "", false)
        );

        var sauvegardes = new ServiceSauvegardes(
            config,
            depot,
            vitrine,
            NullLogger<ServiceSauvegardes>.Instance,
            secrets
        );

        secrets.SetBackupPassword(MotsDePasseEssai.Pour("premier"));
        sauvegardes.Run(ServiceSauvegardes.Manual, default);
        var fichier = sauvegardes.Info().Files.Single();
        Assert.True(fichier is { Encrypted: true, NeedsPassword: false } && fichier.Name.EndsWith(".raxo"));
        Assert.DoesNotContain("chef", File.ReadAllText(sauvegardes.Find(fichier.Name)));
        var fondateur = depot.Authenticate(depot.Login(new("chef", MotsDePasseEssai.Pour("fondateur"), null))!.Token)!;
        depot.AddUser(fondateur, new("tard", "", MotsDePasseEssai.Pour("tard"), Roles.Member));
        vitrine.DeleteArticle(gardes.Id);
        secrets.SetBackupPassword(MotsDePasseEssai.Pour("second"));
        Assert.True(sauvegardes.Info().Files.Single().NeedsPassword);
        Assert.Throws<RefusException>(() => sauvegardes.Restore(fichier.Name));
        Assert.Throws<RefusException>(() => sauvegardes.Restore(fichier.Name, "faux"));
        sauvegardes.Restore(fichier.Name, MotsDePasseEssai.Pour("premier"));
        Assert.Null(depot.Login(new("tard", MotsDePasseEssai.Pour("tard"), null)));

        Assert.Contains(
            "Gardé",
            System.Text.Json.JsonSerializer.Serialize(
                vitrine.Admin(),
                new System.Text.Json.JsonSerializerOptions
                {
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                }
            )
        );

        Assert.Empty(Directory.GetFiles(config.Place(Emplacements.Backups), ".raxo-*")); // rien de déchiffré ne reste

        if (OperatingSystem.IsWindows())
        {
            Assert.DoesNotContain(
                "backup-key",
                Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(dossier, "secrets.dat")))
            );
        }

        Directory.Delete(dossier, true);
    }

    /// <summary>Avec Pebble, l'autorité d'essai de Let's Encrypt. Sans RAXO_PEBBLE, ce test ne fait rien.</summary>
    [Theory]
    [InlineData("cloudflare")]
    [InlineData("autre")]
    public async Task Certificate_is_issued_by_a_real_acme_server(string fournisseur)
    {
        if (Environment.GetEnvironmentVariable("RAXO_PEBBLE") is not { Length: > 0 } pebble)
        {
            return;
        }

        var dossier = Directory.CreateTempSubdirectory("raxo-acme-").FullName;
        var config = new ConfigurationServeur(dossier, dossier);
        config.Update(donnees => donnees with { Domain = new("jeux.exemple.fr", fournisseur, true, true) });
        var gestionnaire = new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true };
        using var propre = CertificatsServeur.Load(dossier, "", null, null);

        using var service = new ServiceDomaine(
            config,
            dossier,
            propre,
            false,
            pebble,
            NullLogger<ServiceDomaine>.Instance,
            gestionnaire
        )
        {
            FindAddress = _ => Task.FromResult(IPAddress.Parse("203.0.113.7")),
            SkipDnsWait = true,
            OpenProvider = (id, _) =>
                id == "autre" ? null : new PebbleDns(Environment.GetEnvironmentVariable("RAXO_PEBBLE_DNS")!),
        };

        await service.RunAsync(default);
        Assert.Null(service.Status.Error);
        Assert.Equal(EtatsDomaine.Ready, service.Status.State);
        Assert.True(service.Status.CertificateUntil > DateTimeOffset.UtcNow);
        var contexte = service.Options("jeux.exemple.fr").ServerCertificateContext!;
        Assert.Contains("jeux.exemple.fr", contexte.TargetCertificate.GetNameInfo(X509NameType.DnsName, false));
        Assert.NotEmpty(contexte.IntermediateCertificates);
        Assert.Equal(propre.Subject, service.Options("localhost").ServerCertificateContext!.TargetCertificate.Subject);

        // Au redémarrage, le certificat est repris sans nouvelle demande.
        using var relance = new ServiceDomaine(
            config,
            dossier,
            propre,
            false,
            "https://localhost:1/",
            NullLogger<ServiceDomaine>.Instance,
            gestionnaire
        )
        {
            FindAddress = service.FindAddress,
            OpenProvider = service.OpenProvider,
        };

        await relance.RunAsync(default);
        Assert.Equal(EtatsDomaine.Ready, relance.Status.State);
    }

    sealed class PebbleDns(string adresse) : FournisseurDns
    {
        readonly HttpClient _http = new();
        public override TimeSpan Settle => TimeSpan.Zero;

        public override Task CheckAsync(string host, CancellationToken ct) => Task.CompletedTask;

        public override Task SetAddressAsync(string host, IPAddress address, CancellationToken ct) =>
            Task.CompletedTask;

        public override Task SetTextAsync(string host, string value, CancellationToken ct) =>
            _http.PostAsync(
                adresse + "/set-txt",
                new StringContent($$"""{"host":"{{host}}.","value":"{{value}}"}"""),
                ct
            );

        public override Task ClearTextAsync(string host, CancellationToken ct) =>
            _http.PostAsync(adresse + "/clear-txt", new StringContent($$"""{"host":"{{host}}."}"""), ct);
    }
}
