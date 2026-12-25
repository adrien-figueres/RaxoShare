using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Nom de domaine : tient l'adresse publique à jour, obtient le certificat et le renouvelle, choisit le certificat de
/// chaque connexion.
/// </summary>
public sealed class ServiceDomaine : BackgroundService
{
    static readonly TimeSpan[] DelaiReprise =
    [
        TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(1),
        TimeSpan.FromHours(4),
        TimeSpan.FromHours(12),
        TimeSpan.FromHours(24),
    ];

    readonly ConfigurationServeur _config;
    readonly ILogger<ServiceDomaine> _journal;

    readonly string _pfx;
    readonly string _fichierEtat;
    readonly string _annuaire;

    readonly SslStreamCertificateContext _propre;
    readonly SslProtocols _protocoles;
    readonly SemaphoreSlim _reveil = new(0);
    readonly HttpMessageHandler? _clientAcme;
    volatile Issued? _certificatEmis;
    ReglagesDomaine? _vu;
    string? _adresse;

    DateTimeOffset _adresseReleveeA;
    DateTimeOffset _prochainEssai;

    int _echecs;

    sealed record Issued(string Host, SslStreamCertificateContext Context, DateTimeOffset From, DateTimeOffset Until);

    public FichierSecrets Secrets { get; }
    public EtatDomaine Status { get; private set; } = new(EtatsDomaine.Off, "", null, null, null, null);

    /// <summary>Remplaçable par les tests.</summary>
    public Func<string, IReadOnlyDictionary<string, string>, FournisseurDns?> OpenProvider { get; set; } =
        (id, cles) => FournisseurDns.Open(id, cles);

    public Func<CancellationToken, Task<IPAddress>> FindAddress { get; set; } = FournisseurDns.PublicAddressAsync;
    public bool SkipDnsWait { get; set; }

    public ServiceDomaine(
        ConfigurationServeur config,
        string dossierDonnees,
        X509Certificate2 propre,
        bool tls12,
        string? annuaire,
        ILogger<ServiceDomaine> journal,
        HttpMessageHandler? clientAcme = null
    )
    {
        _config = config;
        _journal = journal;
        _annuaire = annuaire ?? ClientAcme.LetsEncrypt;
        _clientAcme = clientAcme;
        _pfx = Path.Combine(dossierDonnees, "domaine.pfx");
        _fichierEtat = Path.Combine(dossierDonnees, "domaine.json");
        Secrets = new(dossierDonnees);
        _propre = SslStreamCertificateContext.Create(propre, null, true);
        _protocoles = tls12 ? SslProtocols.Tls12 | SslProtocols.Tls13 : SslProtocols.Tls13;
        ChargerCertificat();
        NoterEtat(config.Current.Domain.Name == "" ? EtatsDomaine.Off : EtatsDomaine.Working, "", null);
    }

    ReglagesDomaine Domaine => _config.Current.Domain;
    public string Host => Domaine.Name;

    /// <summary>Le certificat reconnu est en service pour le domaine actuel.</summary>
    public bool HasCertificate =>
        _certificatEmis is { } certificat
        && certificat.Host == Host
        && certificat.Until > DateTimeOffset.UtcNow;

    // ---------- connexions ----------
    /// <summary>
    /// Le certificat reconnu pour le nom de domaine, celui du serveur pour tout le reste : les launchers qui ont
    /// vérifié son empreinte continuent de marcher. Le launcher annonce un nom neutre à la place du domaine, car cette
    /// annonce circule en clair.
    /// </summary>
    public SslServerAuthenticationOptions Options(string? nom)
    {
        SslStreamCertificateContext contexte;

        if (
            _certificatEmis is { } certificat
            && (
                nom == ReglagesDomaine.NeutralName
                || certificat.Host.Equals(nom?.TrimEnd('.'), StringComparison.OrdinalIgnoreCase)
            )
            && certificat.Until > DateTimeOffset.UtcNow
        )
        {
            contexte = certificat.Context;
        }
        else
        {
            contexte = _propre;
        }

        return new()
        {
            ServerCertificateContext = contexte,
            EnabledSslProtocols = _protocoles,
            ApplicationProtocols = [SslApplicationProtocol.Http2, SslApplicationProtocol.Http11],
        };
    }

    void ChargerCertificat()
    {
        try
        {
            if (!File.Exists(_pfx))
            {
                return;
            }

            var tous = X509CertificateLoader.LoadPkcs12CollectionFromFile(_pfx, null);
            var feuille = tous.First(certificat => certificat.HasPrivateKey);
            tous.Remove(feuille);

            _certificatEmis = new(
                feuille.GetNameInfo(X509NameType.DnsName, false),
                SslStreamCertificateContext.Create(feuille, tous, true),
                feuille.NotBefore,
                feuille.NotAfter
            );
        }
        catch (Exception erreur) when (erreur is CryptographicException or InvalidOperationException or IOException)
        {
            _journal.LogWarning("Certificat du domaine illisible : {Message}", erreur.Message);
        }
    }

    // ---------- suivi ----------
    void NoterEtat(string etat, string etape, string? erreur)
    {
        Status = new(
            etat,
            etape,
            erreur,
            _adresse,
            HasCertificate ? _certificatEmis!.Until : null,
            etat == EtatsDomaine.Failed ? _prochainEssai : null
        );

        try
        {
            File.WriteAllText(_fichierEtat + ".tmp", JsonSerializer.Serialize(Status));
            File.Move(_fichierEtat + ".tmp", _fichierEtat, true);
        }
        catch (Exception erreurCourante) when (erreurCourante is IOException or UnauthorizedAccessException)
        {
            // sert seulement à l'installateur
        }
    }

    /// <summary>Reprend tout de suite, après un changement de réglage ou à la demande.</summary>
    public void Wake()
    {
        _prochainEssai = default;
        _echecs = 0;
        _adresseReleveeA = default;

        if (Domaine.Name != "")
        {
            NoterEtat(EtatsDomaine.Working, "Démarrage", null);
        }

        _reveil.Release();
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        await Task.Yield();

        try
        {
            while (true)
            {
                await RunAsync(stop);
                await _reveil.WaitAsync(TimeSpan.FromMinutes(5), stop);

                while (_reveil.Wait(0, stop)) { }
            }
        }
        catch (OperationCanceledException) { }
    }

    public async Task RunAsync(CancellationToken annulation)
    {
        var domaine = Domaine;

        if (domaine != _vu)
        {
            _vu = domaine;
            _adresse = null;
            _adresseReleveeA = default;
            _prochainEssai = default;
            _echecs = 0;
        }

        if (domaine.Name == "")
        {
            if (Status.State != EtatsDomaine.Off)
            {
                NoterEtat(EtatsDomaine.Off, "", null);
            }

            return;
        }

        if (DateTimeOffset.UtcNow < _prochainEssai)
        {
            return;
        }

        try
        {
            using var fournisseurDns = OpenProvider(domaine.Provider, Secrets.Read());
            await ActualiserAdresseAsync(domaine, fournisseurDns, annulation);

            if (domaine is { Certificate: true, TermsAccepted: true } && BesoinDeCertificat(domaine.Name))
            {
                await ObtenirCertificatAsync(domaine, fournisseurDns, annulation);
            }

            _echecs = 0;
            NoterEtat(EtatsDomaine.Ready, "", null);
        }
        catch (Exception erreur) when (erreur is not OperationCanceledException || !annulation.IsCancellationRequested)
        {
            // Attente croissante : l'autorité bloque un domaine après cinq échecs dans l'heure.
            _prochainEssai = DateTimeOffset.UtcNow + DelaiReprise[Math.Min(_echecs++, DelaiReprise.Length - 1)];
            _journal.LogWarning("Nom de domaine : {Message}", erreur.Message);

            NoterEtat(
                EtatsDomaine.Failed,
                "",
                erreur is DomaineException ? erreur.Message : $"Erreur inattendue : {erreur.Message}"
            );
        }
    }

    /// <summary>
    /// Renouvelle au dernier tiers de la durée de vie : cela suivra les durées plus courtes annoncées par Let's
    /// Encrypt.
    /// </summary>
    bool BesoinDeCertificat(string hote) =>
        _certificatEmis is not { } certificat
        || certificat.Host != hote
        || certificat.Until - DateTimeOffset.UtcNow < (certificat.Until - certificat.From) / 3;

    async Task ActualiserAdresseAsync(
        ReglagesDomaine domaine,
        FournisseurDns? fournisseurDns,
        CancellationToken annulation
    )
    {
        var adresse = (await FindAddress(annulation)).ToString();

        // Réécrite aussi une fois par jour, au cas où elle aurait été modifiée chez le fournisseur.
        if (
            fournisseurDns is not null
            && (adresse != _adresse || DateTimeOffset.UtcNow - _adresseReleveeA > TimeSpan.FromDays(1))
        )
        {
            NoterEtat(EtatsDomaine.Working, "Adresse du domaine", null);
            await fournisseurDns.SetAddressAsync(domaine.Name, IPAddress.Parse(adresse), annulation);
            _adresseReleveeA = DateTimeOffset.UtcNow;
            _journal.LogInformation("{Host} pointe vers l'adresse publique de ce serveur", domaine.Name);
        }

        _adresse = adresse;
    }

    async Task ObtenirCertificatAsync(
        ReglagesDomaine domaine,
        FournisseurDns? fournisseurDns,
        CancellationToken annulation
    )
    {
        using var cle = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        if (Secrets.Read().GetValueOrDefault(FichierSecrets.AcmeKey) is { } enregistre)
        {
            cle.ImportPkcs8PrivateKey(Convert.FromBase64String(enregistre), out _);
        }
        else
        {
            Secrets.Write((FichierSecrets.AcmeKey, Convert.ToBase64String(cle.ExportPkcs8PrivateKey())));
        }

        using var http = new HttpClient(
            _clientAcme ?? new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) },
            _clientAcme is null
        )
        {
            Timeout = TimeSpan.FromSeconds(60),
        };

        // Demandé par le protocole ; ne contient rien de personnel.
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("RaxoShare", ApplicationServeur.Version));

        IPreuveAcme preuveChoisie;

        if (fournisseurDns is null)
        {
            preuveChoisie = new HttpProof();
        }
        else
        {
            preuveChoisie = new DnsProof(fournisseurDns, SkipDnsWait);
        }

        await using var preuve = preuveChoisie;

        var chaine = await new ClientAcme(http, _annuaire, cle).IssueAsync(
            domaine.Name,
            preuve,
            etape => NoterEtat(EtatsDomaine.Working, etape, null),
            annulation
        );

        File.WriteAllBytes(_pfx + ".tmp", chaine.Export(X509ContentType.Pkcs12)!);

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_pfx + ".tmp", UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Move(_pfx + ".tmp", _pfx, true);
        ChargerCertificat();
        _journal.LogInformation("Certificat du domaine valable jusqu'au {Until:d}", _certificatEmis?.Until);
    }

    // ---------- preuves ----------
    /// <summary>
    /// Preuve par un enregistrement TXT : marche quel que soit le port, même avant l'ouverture de la box.
    /// </summary>
    sealed class DnsProof(FournisseurDns fournisseurDns, bool sansAttente) : IPreuveAcme
    {
        string? _nom;
        public string Kind => "dns-01";

        public async Task PublishAsync(string hote, string jeton, string reponse, CancellationToken annulation)
        {
            await fournisseurDns.SetTextAsync("_acme-challenge." + hote, reponse, annulation);
            _nom = "_acme-challenge." + hote;

            if (sansAttente)
            {
                return;
            }

            await Task.Delay(fournisseurDns.Settle, annulation);
            // Puis jusqu'à trois minutes, tant que l'enregistrement n'est pas visible d'ailleurs.
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

            for (var i = 0; i < 12 && !await EstVisibleAsync(http, _nom, reponse, annulation); i++)
            {
                await Task.Delay(TimeSpan.FromSeconds(15), annulation);
            }
        }

        static async Task<bool> EstVisibleAsync(
            HttpClient http,
            string nom,
            string reponse,
            CancellationToken annulation
        )
        {
            try
            {
                return (
                    await http.GetStringAsync($"https://dns.google/resolve?type=TXT&name={nom}", annulation)
                ).Contains(reponse);
            }
            catch (Exception erreur)
                when (erreur is HttpRequestException
                    || (erreur is TaskCanceledException && !annulation.IsCancellationRequested)
                )
            {
                return true;
            } // sans ce contrôle, l'autorité jugera
        }

        public async ValueTask DisposeAsync()
        {
            if (_nom is null)
            {
                return;
            }

            try
            {
                await fournisseurDns.ClearTextAsync(_nom);
            }
            catch (DomaineException)
            {
                // un vieux texte de preuve ne gêne pas
            }
        }
    }

    /// <summary>
    /// Preuve par une page sur le port 80, ouvert seulement le temps de la vérification. Il ne sert que cette réponse.
    /// </summary>
    sealed class HttpProof : IPreuveAcme
    {
        readonly CancellationTokenSource _arret = new();
        TcpListener? _ecouteur;
        public string Kind => "http-01";

        public Task PublishAsync(string hote, string jeton, string reponse, CancellationToken annulation)
        {
            _ecouteur = new(IPAddress.IPv6Any, 80);
            _ecouteur.Server.DualMode = true;

            try
            {
                _ecouteur.Start();
            }
            catch (SocketException)
            {
                throw new DomaineException(
                    "Le port 80 de ce PC est déjà utilisé par un autre programme. Il doit être libre pendant la vérification."
                );
            }

            _ = Task.Run(async () =>
            {
                while (!_arret.IsCancellationRequested)
                {
                    try
                    {
                        _ = RepondreAsync(await _ecouteur.AcceptTcpClientAsync(_arret.Token), jeton, reponse);
                    }
                    catch (Exception erreur)
                        when (erreur is OperationCanceledException or SocketException or ObjectDisposedException)
                    {
                        return;
                    }
                }
            });

            return Task.CompletedTask;
        }

        static async Task RepondreAsync(TcpClient client, string jeton, string reponse)
        {
            using (client)
            {
                using (var limite = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                {
                    try
                    {
                        var flux = client.GetStream();
                        var tampon = new byte[4096];
                        var lus = 0;

                        while (lus < tampon.Length && !tampon.AsSpan(0, lus).EndsWith("\r\n\r\n"u8))
                        {
                            var lusCourants = await flux.ReadAsync(tampon.AsMemory(lus), limite.Token);

                            if (lusCourants == 0)
                            {
                                return;
                            }

                            lus += lusCourants;
                        }

                        var correct = tampon
                            .AsSpan(0, lus)
                            .StartsWith(Encoding.ASCII.GetBytes($"GET /.well-known/acme-challenge/{jeton} HTTP/1."));

                        var corps = correct ? reponse : "";

                        await flux.WriteAsync(
                            Encoding.ASCII.GetBytes(
                                $"HTTP/1.1 {(correct ? "200 OK" : "404 Not Found")}\r\nContent-Type: application/octet-stream\r\nContent-Length: {corps.Length}\r\nConnection: close\r\n\r\n{corps}"
                            ),
                            limite.Token
                        );
                    }
                    catch (Exception erreur)
                        when (erreur is IOException or OperationCanceledException or SocketException)
                    {
                        // visiteur parti
                    }
                }
            }
        }

        public ValueTask DisposeAsync()
        {
            _arret.Cancel();
            _ecouteur?.Dispose();
            return default;
        }
    }
}
