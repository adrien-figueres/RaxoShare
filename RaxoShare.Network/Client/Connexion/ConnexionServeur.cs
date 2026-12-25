using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>
/// Accès HTTPS au serveur. Le certificat doit être reconnu par Windows, ou correspondre à l'empreinte épinglée.
/// </summary>
public sealed partial class ConnexionServeur : IDisposable
{
    /// <summary>Une adresse IP n'est jamais annoncée au début d'une connexion TLS.</summary>
    const string SansNom = "127.0.0.1";

    readonly HttpClient _http;
    public Uri Address { get; }

    public ConnexionServeur(Uri adresse, string? empreinte, string? jeton)
    {
        if (adresse.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("L'adresse du serveur doit commencer par https://");
        }

        Address = adresse;

        var gestionnaire = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(8),
            SslOptions = new()
            {
                RemoteCertificateValidationCallback = (_, certificat, _, erreurs) =>
                    IsTrusted(certificat, erreurs, empreinte, adresse.IdnHost),
            },
        };

        _http = new(gestionnaire) { BaseAddress = adresse, Timeout = Timeout.InfiniteTimeSpan };

        // Le nom demandé au début d'une connexion TLS circule en clair (SNI) : le vrai nom du serveur n'y est jamais mis.
        // Certificat épinglé : aucun nom. Certificat reconnu : un nom neutre, et le vrai est comparé au certificat reçu,
        // qui est chiffré.
        if (empreinte is null && EstUnNom(adresse))
        {
            _http.DefaultRequestHeaders.Host = ReglagesDomaine.NeutralName;
        }
        else
        {
            _http.DefaultRequestHeaders.Host = SansNom;
        }

        if (jeton is not null)
        {
            _http.DefaultRequestHeaders.Authorization = new("Bearer", jeton);
        }
    }

    static bool EstUnNom(Uri adresse) => adresse.HostNameType == UriHostNameType.Dns;

    /// <summary>
    /// Hote : nom ou adresse que le certificat doit porter. L'écart de nom signalé par Windows ne compte pas, puisque le
    /// nom annoncé est neutre : il est contrôlé ici.
    /// </summary>
    public static bool IsTrusted(X509Certificate? certificat, SslPolicyErrors erreurs, string? empreinte, string hote)
    {
        if (certificat is null)
        {
            return false;
        }

        if (empreinte is not null)
        {
            return Empreinte(certificat) == empreinte;
        }

        if ((erreurs & ~SslPolicyErrors.RemoteCertificateNameMismatch) != SslPolicyErrors.None)
        {
            return false;
        }

        using var complet = new X509Certificate2(certificat);
        return complet.MatchesHostname(hote.Trim('[', ']'), allowWildcards: true, allowCommonName: false);
    }

    static string Empreinte(X509Certificate certificat) =>
        string.Join(':', SHA256.HashData(certificat.GetRawCertData()).Select(octet => octet.ToString("X2")));

    /// <summary>
    /// Complète une adresse saisie à la main : « 192.168.1.14 » devient « https://192.168.1.14:8443 ».
    /// </summary>
    public static Uri ParseAddress(string texte)
    {
        texte = texte.Trim().TrimEnd('/');

        if (!texte.Contains("://"))
        {
            texte = "https://" + texte;

            if (!texte[8..].Contains(':'))
            {
                texte += ":8443";
            }
        }

        if (
            Uri.TryCreate(texte + "/", UriKind.Absolute, out var adresse)
            && adresse.Scheme == Uri.UriSchemeHttps
            && adresse.Host != ""
        )
        {
            return adresse;
        }

        throw new ArgumentException("Adresse invalide. Exemple : 192.168.1.14");
    }

    /// <summary>Renvoie l'empreinte à faire vérifier par l'utilisateur, ou null si Windows reconnaît déjà le certificat.
    /// Aucune donnée n'est envoyée pendant cette étape.</summary>
    public static async Task<string?> ProbeAsync(Uri adresse, CancellationToken annulation = default)
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(annulation);
        limite.CancelAfter(TimeSpan.FromSeconds(8));

        // Mêmes noms annoncés que dans le constructeur : l'empreinte relevée est celle que les connexions suivantes
        // recevront.
        if (EstUnNom(adresse) && (await RegarderAsync(adresse, ReglagesDomaine.NeutralName, limite.Token)).Fiable)
        {
            return null;
        }

        var (fiable, empreinte) = await RegarderAsync(adresse, SansNom, limite.Token);
        return fiable && !EstUnNom(adresse) ? null : empreinte;
    }

    /// <summary>Relève le certificat que le serveur présente quand ce nom lui est annoncé.</summary>
    static async Task<(bool Fiable, string Empreinte)> RegarderAsync(
        Uri adresse,
        string annonce,
        CancellationToken annulation
    )
    {
        var fiable = false;
        var empreinte = "";
        using var tcp = new System.Net.Sockets.TcpClient();
        await tcp.ConnectAsync(adresse.Host, adresse.Port, annulation);

        await using var ssl = new SslStream(tcp.GetStream(), false, (_, certificat, _, erreurs) =>
        {
            if (certificat is null)
            {
                return false;
            }

            fiable = IsTrusted(certificat, erreurs, null, adresse.IdnHost);
            empreinte = Empreinte(certificat);
            return true;
        });

        await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = annonce }, annulation);
        return (fiable, empreinte);
    }

    async Task<HttpResponseMessage> EnvoyerAsync(
        HttpRequestMessage requete,
        TimeSpan? delai,
        CancellationToken annulation
    )
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(annulation);
        limite.CancelAfter(delai ?? TimeSpan.FromSeconds(30));
        HttpResponseMessage reponse;

        try
        {
            reponse = await _http.SendAsync(requete, HttpCompletionOption.ResponseHeadersRead, limite.Token);
        }
        catch (OperationCanceledException) when (!annulation.IsCancellationRequested)
        {
            throw new HttpRequestException("Le serveur ne répond pas.");
        }

        if (reponse.IsSuccessStatusCode)
        {
            return reponse;
        }

        using (reponse)
        {
            string? message = null;

            try
            {
                message = (await reponse.Content.ReadFromJsonAsync<ReponseErreur>(annulation))?.Error;
            }
            catch (JsonException) { }

            string messageParDefaut;

            if (reponse.StatusCode == HttpStatusCode.TooManyRequests)
            {
                messageParDefaut = "Trop de tentatives. Réessayez dans une minute.";
            }
            else
            {
                messageParDefaut = $"Erreur du serveur ({(int)reponse.StatusCode}).";
            }

            throw new ErreurServeurException(message ?? messageParDefaut, reponse.StatusCode);
        }
    }

    async Task<T> LireAsync<T>(string chemin, CancellationToken annulation, TimeSpan? delai = null)
    {
        using var requete = new HttpRequestMessage(HttpMethod.Get, chemin);
        using var reponse = await EnvoyerAsync(requete, delai, annulation);
        return (await reponse.Content.ReadFromJsonAsync<T>(annulation))!;
    }

    async Task PublierAsync(string chemin, object corps, CancellationToken annulation, HttpMethod? methode = null)
    {
        using var requete = new HttpRequestMessage(methode ?? HttpMethod.Post, chemin)
        {
            Content = JsonContent.Create(corps, corps.GetType()),
        };

        using var reponse = await EnvoyerAsync(requete, null, annulation);
    }

    async Task<T> PublierAsync<T>(
        string chemin,
        HttpContent corps,
        CancellationToken annulation,
        HttpMethod? methode = null
    )
    {
        using var requete = new HttpRequestMessage(methode ?? HttpMethod.Post, chemin) { Content = corps };
        using var reponse = await EnvoyerAsync(requete, null, annulation);
        return (await reponse.Content.ReadFromJsonAsync<T>(annulation))!;
    }

    async Task SupprimerAsync(string chemin, CancellationToken annulation)
    {
        using var requete = new HttpRequestMessage(HttpMethod.Delete, chemin);
        using var reponse = await EnvoyerAsync(requete, null, annulation);
    }

    async Task<byte[]> LireOctetsAsync(string chemin, CancellationToken annulation)
    {
        using var requete = new HttpRequestMessage(HttpMethod.Get, chemin);
        using var reponse = await EnvoyerAsync(requete, null, annulation);
        return await reponse.Content.ReadAsByteArrayAsync(annulation);
    }

    public Task<InfosServeur> InfoAsync(CancellationToken annulation = default) =>
        LireAsync<InfosServeur>("api/info", annulation);

    public Task<Catalogue> CatalogAsync(CancellationToken annulation = default) =>
        LireAsync<Catalogue>("api/catalog", annulation, TimeSpan.FromMinutes(2));

    public Task<ManifesteJeu> GameAsync(string id, CancellationToken annulation = default) =>
        LireAsync<ManifesteJeu>("api/games/" + Uri.EscapeDataString(id), annulation);

    public Task<ManifesteEmulateur> EmulatorAsync(string id, CancellationToken annulation = default) =>
        LireAsync<ManifesteEmulateur>("api/emulators/" + Uri.EscapeDataString(id), annulation);

    public Task<List<CommandeAppareil>> CommandsAsync(CancellationToken annulation) =>
        LireAsync<List<CommandeAppareil>>("api/agent/commands", annulation, TimeSpan.FromSeconds(40));

    public Task AckAsync(List<string> identifiants, CancellationToken annulation) =>
        PublierAsync("api/agent/ack", new DemandeAccuse(identifiants), annulation);

    public Task ReportAsync(EtatAppareil etat, CancellationToken annulation) =>
        PublierAsync("api/agent/state", etat, annulation);

    public Task LogoutAsync(CancellationToken annulation = default) => PublierAsync("api/logout", new { }, annulation);

    public Task<ReponseConnexion> LoginAsync(
        string utilisateur,
        string motDePasse,
        string nomAppareil,
        CancellationToken annulation = default
    ) =>
        PublierAsync<ReponseConnexion>(
            "api/login",
            JsonContent.Create(new DemandeConnexion(utilisateur, motDePasse, nomAppareil)),
            annulation
        );

    public Task<ReponseConnexion> GuestAsync(string nomAppareil, CancellationToken annulation = default) =>
        PublierAsync<ReponseConnexion>("api/guest", JsonContent.Create(new DemandeInvite(nomAppareil)), annulation);

    public Task<ReponseConnexion> RegisterAsync(DemandeInscription demande, CancellationToken annulation = default) =>
        PublierAsync<ReponseConnexion>("api/register", JsonContent.Create(demande), annulation);

    public Task<ProfilConnecte> MeAsync(CancellationToken annulation = default) =>
        LireAsync<ProfilConnecte>("api/me", annulation);

    public Task<Communaute> CommunityAsync(CancellationToken annulation = default) =>
        LireAsync<Communaute>("api/community", annulation);

    public Task<Profil> ProfileAsync(string id, CancellationToken annulation = default) =>
        LireAsync<Profil>("api/users/" + Uri.EscapeDataString(id), annulation);

    public Task SetThemeAsync(string theme, CancellationToken annulation = default) =>
        PublierAsync("api/me/theme", new DemandeTheme(theme), annulation, HttpMethod.Put);

    public Task EditProfileAsync(ModificationProfil modification, CancellationToken annulation = default) =>
        PublierAsync("api/me/profile", modification, annulation, HttpMethod.Put);

    public Task<ReponseMedia> SetImageAsync(bool banniere, byte[] image, CancellationToken annulation = default) =>
        PublierAsync<ReponseMedia>(
            banniere ? "api/me/banner" : "api/me/avatar",
            new ByteArrayContent(image),
            annulation,
            HttpMethod.Put
        );

    public Task<ReponseMedia> PublishCaptureAsync(
        byte[] image,
        string? idJeu,
        string legende,
        CancellationToken annulation = default
    ) =>
        PublierAsync<ReponseMedia>(
            $"api/me/captures?game={Uri.EscapeDataString(idJeu ?? "")}&caption={Uri.EscapeDataString(legende)}",
            new ByteArrayContent(image),
            annulation
        );

    public Task DeleteCaptureAsync(string media, CancellationToken annulation = default) =>
        SupprimerAsync("api/me/captures/" + Uri.EscapeDataString(media), annulation);

    public Task SendSessionsAsync(List<Partie> sessions, CancellationToken annulation) =>
        PublierAsync("api/agent/sessions", sessions, annulation);

    public Task<InfosAdministration> AdminAsync(CancellationToken annulation = default) =>
        LireAsync<InfosAdministration>("api/admin", annulation);

    public Task SetAdminAsync(ReglagesAdministration reglages, CancellationToken annulation = default) =>
        PublierAsync("api/admin", reglages, annulation, HttpMethod.Put);

    public Task<List<EntreeJournal>> AdminLogAsync(CancellationToken annulation = default) =>
        LireAsync<List<EntreeJournal>>("api/admin/log", annulation);

    public Task SetRoleAsync(string id, string role, CancellationToken annulation = default) =>
        PublierAsync(
            $"api/admin/users/{Uri.EscapeDataString(id)}/role",
            new DemandeRole(role),
            annulation,
            HttpMethod.Put
        );

    public Task RemoveUserAsync(string id, CancellationToken annulation = default) =>
        SupprimerAsync("api/admin/users/" + Uri.EscapeDataString(id), annulation);

    public Task ModerateCaptureAsync(string id, string media, CancellationToken annulation = default) =>
        SupprimerAsync($"api/users/{Uri.EscapeDataString(id)}/captures/{Uri.EscapeDataString(media)}", annulation);

    public Task ModerateProfileAsync(string id, string partie, CancellationToken annulation = default) =>
        SupprimerAsync($"api/users/{Uri.EscapeDataString(id)}/profile/{partie}", annulation);

    public Task SuspendAsync(string id, int? heures, CancellationToken annulation = default) =>
        PublierAsync(
            $"api/users/{Uri.EscapeDataString(id)}/suspension",
            new DemandeSuspension(heures),
            annulation,
            HttpMethod.Put
        );

    public Task UnsuspendAsync(string id, CancellationToken annulation = default) =>
        SupprimerAsync($"api/users/{Uri.EscapeDataString(id)}/suspension", annulation);

    public Task<InfosAdministration> RenewInviteAsync(CancellationToken annulation = default) =>
        PublierAsync<InfosAdministration>("api/admin/invite", JsonContent.Create(new { }), annulation);

    public Task<byte[]> CoverAsync(string id, CancellationToken annulation = default) =>
        LireOctetsAsync($"api/games/{Uri.EscapeDataString(id)}/cover", annulation);

    public Task<byte[]> ArtAsync(string id, string nom, CancellationToken annulation = default) =>
        LireOctetsAsync($"api/games/{Uri.EscapeDataString(id)}/art/{nom}", annulation);

    public Task<byte[]> MediaAsync(string nom, CancellationToken annulation = default) =>
        LireOctetsAsync("api/media/" + Uri.EscapeDataString(nom), annulation);

    /// <summary>
    /// Télécharge l'installateur du launcher publié par le serveur. L'avancement est donné à chaque pour cent.
    /// </summary>
    public async Task DownloadInstallerAsync(
        string fichier,
        IProgress<AvancementTelechargement>? avancement = null,
        CancellationToken annulation = default
    )
    {
        var tampon = new byte[1 << 17];
        long recus = 0;
        long annonces = 0;
        long taille;
        int lus;

        using var requete = new HttpRequestMessage(HttpMethod.Get, "download/launcher.msi");
        using var reponse = await EnvoyerAsync(requete, null, annulation);
        await using var source = await reponse.Content.ReadAsStreamAsync(annulation);
        await using var sortie = File.Create(fichier);

        taille = reponse.Content.Headers.ContentLength ?? 0;
        avancement?.Report(new(0, taille));

        while ((lus = await source.ReadAsync(tampon, annulation)) > 0)
        {
            await sortie.WriteAsync(tampon.AsMemory(0, lus), annulation);
            recus += lus;

            if (recus - annonces >= taille / 100 || recus == taille)
            {
                annonces = recus;
                avancement?.Report(new(recus, taille));
            }
        }
    }

    /// <summary>
    /// Ouvre un fichier à partir de <paramref name="decalage"/>. Resumed est faux si le serveur renvoie tout le
    /// fichier.
    /// </summary>
    public async Task<(HttpResponseMessage Response, bool Resumed)> OpenFileAsync(
        string chemin,
        long decalage,
        CancellationToken annulation
    )
    {
        using var requete = new HttpRequestMessage(HttpMethod.Get, "api/files?path=" + Uri.EscapeDataString(chemin));

        if (decalage > 0)
        {
            requete.Headers.Range = new RangeHeaderValue(decalage, null);
        }

        var reponse = await EnvoyerAsync(requete, null, annulation);
        return (reponse, reponse.StatusCode == HttpStatusCode.PartialContent);
    }

    public void Dispose() => _http.Dispose();
}
