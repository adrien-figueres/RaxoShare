using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.Network.Tests;

/// <summary>Écoute le réseau à la place de Wireshark : enregistre tous les octets échangés avec le serveur.</summary>
public class TestsEcouteReseau(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    async Task<string> Intercepter(Func<Uri, Task> utiliser)
    {
        var journal = new MemoryStream();
        using var ecouteur = new TcpListener(IPAddress.Loopback, 0);
        ecouteur.Start();

        var accepter = Task.Run(async () =>
        {
            while (true)
            {
                var client = await ecouteur.AcceptTcpClientAsync();
                var serveur = new TcpClient();
                await serveur.ConnectAsync("127.0.0.1", essai.Address.Port);
                _ = Pipe(client, serveur);
                _ = Pipe(serveur, client);
            }
        });

        async Task Pipe(TcpClient depart, TcpClient destination)
        {
            var tampon = new byte[1 << 16];

            try
            {
                for (int lus; (lus = await depart.GetStream().ReadAsync(tampon)) > 0; )
                {
                    lock (journal)
                    {
                        journal.Write(tampon, 0, lus);
                    }

                    await destination.GetStream().WriteAsync(tampon.AsMemory(0, lus));
                }
            }
            catch (Exception)
            {
                // connexion fermée
            }

            destination.Close();
        }

        // « localhost » est un nom : il serait annoncé en clair si le client envoyait le SNI.
        await utiliser(new Uri($"https://localhost:{((IPEndPoint)ecouteur.LocalEndpoint).Port}/"));
        ecouteur.Stop();
        await Task.WhenAny(accepter);

        lock (journal)
        {
            return Encoding.Latin1.GetString(journal.ToArray());
        }
    }

    [Fact]
    public async Task Nothing_readable_travels_on_the_network()
    {
        string jeton = "";

        var liaison = await Intercepter(async adresse =>
        {
            using (var anonyme = new ConnexionServeur(adresse, essai.Fingerprint, null))
            {
                jeton = (await anonyme.LoginAsync(ServeurEssai.User, ServeurEssai.Password, "PC-ESPION")).Token!;
            }

            using var serveur = new ConnexionServeur(adresse, essai.Fingerprint, jeton);
            await serveur.CatalogAsync();
            await serveur.ReportAsync(new(1, ["zip"], [], "zip"), default);
            // Téléchargement d'un vrai fichier : 3 Mo de « b », impossibles à manquer en clair.
            var (fichier, _) = await serveur.OpenFileAsync("Emulateurs/Emu/Roms/Disque/jeu piste.bin", 0, default);

            using (fichier)
            {
                Assert.Equal(3_000_000, (await fichier.Content.ReadAsByteArrayAsync()).Length);
            }
        });

        Assert.True(liaison.Length > 3_000_000);

        foreach (
            var secret in new[]
            {
                ServeurEssai.User,
                ServeurEssai.Password,
                jeton,
                "PC-ESPION",
                "Jeu disque",
                "jeu piste",
                "Emulateurs",
                "bbbbbbbb",
                "HTTP/1.1",
                "RaxoShare",
                "localhost",
            }
        )
        {
            Assert.DoesNotContain(secret, liaison, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task First_visit_and_recognized_certificates_never_announce_the_server_name()
    {
        // Première visite, avant toute empreinte ; puis launcher qui attend un certificat reconnu (ici refusé).
        var liaison = await Intercepter(async adresse =>
        {
            Assert.Equal(essai.Fingerprint, await ConnexionServeur.ProbeAsync(adresse));
            using var serveur = new ConnexionServeur(adresse, null, null);
            await Assert.ThrowsAnyAsync<HttpRequestException>(() => serveur.InfoAsync());
        });

        // L'écoute voit bien l'annonce, mais elle est neutre.
        Assert.Contains(ReglagesDomaine.NeutralName, liaison);

        foreach (var secret in new[] { "localhost", "RaxoShare", "HTTP/1.1 " })
        {
            Assert.DoesNotContain(secret, liaison, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void A_neutral_announcement_does_not_weaken_the_certificate_check()
    {
        using var cle = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var demande = new CertificateRequest("CN=autre.fr", cle, HashAlgorithmName.SHA256);
        var noms = new SubjectAlternativeNameBuilder();
        noms.AddDnsName("jeux.exemple.fr");
        demande.CertificateExtensions.Add(noms.Build());

        using var certificat = demande.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(1)
        );

        const SslPolicyErrors ecart = SslPolicyErrors.RemoteCertificateNameMismatch;
        const SslPolicyErrors chaine = SslPolicyErrors.RemoteCertificateChainErrors;
        Assert.True(ConnexionServeur.IsTrusted(certificat, ecart, null, "jeux.exemple.fr"));
        Assert.False(ConnexionServeur.IsTrusted(certificat, ecart, null, "pirate.fr"));
        // Le CN seul ne suffit pas.
        Assert.False(ConnexionServeur.IsTrusted(certificat, ecart, null, "autre.fr"));
        Assert.False(ConnexionServeur.IsTrusted(certificat, SslPolicyErrors.None, null, "pirate.fr"));
        Assert.False(ConnexionServeur.IsTrusted(certificat, ecart | chaine, null, "jeux.exemple.fr"));
        Assert.False(ConnexionServeur.IsTrusted(null, SslPolicyErrors.None, null, "jeux.exemple.fr"));
        Assert.False(ConnexionServeur.IsTrusted(certificat, SslPolicyErrors.None, "AA", "jeux.exemple.fr"));
    }

    [Fact]
    public async Task Old_tls_and_plain_http_are_refused()
    {
        using var ancien = new TcpClient("127.0.0.1", essai.Address.Port);
        using var ssl = new SslStream(ancien.GetStream(), false, (_, _, _, _) => true);

        await Assert.ThrowsAnyAsync<Exception>(() =>
            ssl.AuthenticateAsClientAsync(
                new SslClientAuthenticationOptions { TargetHost = "x", EnabledSslProtocols = SslProtocols.Tls12 }
            )
        );

        using var simple = new TcpClient("127.0.0.1", essai.Address.Port);
        await simple.GetStream().WriteAsync("GET /api/info HTTP/1.1\r\nHost: x\r\n\r\n"u8.ToArray());
        var reponse = new MemoryStream();

        try
        {
            await simple.GetStream().CopyToAsync(reponse);
        }
        catch (IOException)
        {
            // coupée par le serveur
        }

        Assert.DoesNotContain("HTTP", Encoding.Latin1.GetString(reponse.ToArray()));
        Assert.Throws<ArgumentException>(() => ConnexionServeur.ParseAddress("http://192.168.1.14:8443"));
    }
}
