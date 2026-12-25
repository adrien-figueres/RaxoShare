using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Requêtes vers quelques hôtes choisis, en HTTPS. Une redirection n'est suivie que vers un hôte de la même liste. Sans
/// liste, tout site public est accepté, mais jamais un appareil du réseau local.
/// </summary>
public sealed class ClientHttpRestreint(
    string service,
    string[]? hotes,
    TimeSpan rythme,
    HttpMessageHandler? gestionnaire = null
) : IDisposable
{
    readonly HttpClient _http = Creer(gestionnaire ?? CreerGestionnaire(hotes is null));
    readonly SemaphoreSlim _tour = new(1);
    DateTime _dernier;

    static SocketsHttpHandler CreerGestionnaire(bool toutSitePublic)
    {
        var gestionnaireReseau = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
        };

        if (toutSitePublic)
        {
            // Un proxy se connecterait à la place du serveur, sans ce contrôle.
            gestionnaireReseau.UseProxy = false;
            gestionnaireReseau.ConnectCallback = OuvrirAdressePubliqueAsync;
        }

        return gestionnaireReseau;
    }

    /// <summary>
    /// L'adresse contrôlée est celle qui sert à la connexion : un nom ne peut pas mener ailleurs entre les deux.
    /// </summary>
    static async ValueTask<Stream> OuvrirAdressePubliqueAsync(
        SocketsHttpConnectionContext contexte,
        CancellationToken annulation
    )
    {
        var trouvees = await Dns.GetHostAddressesAsync(contexte.DnsEndPoint.Host, annulation);
        var publiques = trouvees.Where(ReseauLocal.EstPublique).ToArray();
        Socket prise;

        if (publiques.Length == 0)
        {
            throw new RefusException("Cette adresse est sur le réseau local : elle est refusée.");
        }

        prise = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };

        try
        {
            await prise.ConnectAsync(publiques, contexte.DnsEndPoint.Port, annulation);

            return new NetworkStream(prise, ownsSocket: true);
        }
        catch
        {
            prise.Dispose();
            throw;
        }
    }

    static HttpClient Creer(HttpMessageHandler gestionnaireCourant)
    {
        var http = new HttpClient(gestionnaireCourant) { Timeout = Timeout.InfiniteTimeSpan };

        http.DefaultRequestHeaders.UserAgent.ParseAdd("MediaClient/1.0");
        return http;
    }

    bool EstAutorise(Uri adresse) =>
        adresse.Scheme == Uri.UriSchemeHttps
        && adresse.IsDefaultPort
        && (hotes is null || hotes.Contains(adresse.Host, StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// Lit la réponse par morceaux. Le message d'une erreur ne contient jamais l'adresse, qui peut porter une clé.
    /// </summary>
    public async Task ReadAsync(
        string adresse,
        long maximum,
        Func<ReadOnlyMemory<byte>, long, Task> ecrire,
        CancellationToken annulation
    )
    {
        await _tour.WaitAsync(annulation);

        try
        {
            if (_dernier + rythme - DateTime.UtcNow is { Ticks: > 0 } attente)
            {
                await Task.Delay(attente, annulation);
            }

            _dernier = DateTime.UtcNow;
        }
        finally
        {
            _tour.Release();
        }

        var adresseCourante = new Uri(adresse);
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(annulation);

        try
        {
            for (var saut = 0; saut < 4; saut++)
            {
                if (!EstAutorise(adresseCourante))
                {
                    throw new RefusException($"{service} a donné une adresse inattendue.", 502);
                }

                limite.CancelAfter(TimeSpan.FromSeconds(40));

                using var reponse = await _http.GetAsync(
                    adresseCourante,
                    HttpCompletionOption.ResponseHeadersRead,
                    limite.Token
                );

                if (
                    (int)reponse.StatusCode is 301 or 302 or 303 or 307 or 308
                    && reponse.Headers.Location is { } destination
                )
                {
                    adresseCourante = new Uri(adresseCourante, destination);
                    continue;
                }

                if (!reponse.IsSuccessStatusCode)
                {
                    throw reponse.StatusCode switch
                    {
                        HttpStatusCode.Unauthorized => new RefusException($"{service} a refusé la clé.", 502),
                        HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests => new RefusException(
                            $"{service} demande de patienter : trop de requêtes.",
                            502
                        ),
                        HttpStatusCode.NotFound or HttpStatusCode.UnprocessableEntity => new RefusException(
                            $"{service} n'a rien trouvé.",
                            404
                        ),
                        _ => new RefusException(
                            $"{service} ne fonctionne pas pour le moment ({(int)reponse.StatusCode}).",
                            502
                        ),
                    };
                }

                await using var flux = await reponse.Content.ReadAsStreamAsync(limite.Token);
                var tampon = new byte[1 << 17];
                long termine = 0;

                while (true)
                {
                    limite.CancelAfter(TimeSpan.FromSeconds(40)); // seul un transfert bloqué est interrompu
                    var lus = await flux.ReadAsync(tampon, limite.Token);

                    if (lus == 0)
                    {
                        return;
                    }

                    if ((termine += lus) > maximum)
                    {
                        throw new RefusException($"Réponse trop lourde de {service}.", 502);
                    }

                    await ecrire(tampon.AsMemory(0, lus), termine);
                }
            }

            throw new RefusException($"{service} renvoie en boucle.", 502);
        }
        catch (HttpRequestException erreur) when (erreur.InnerException is RefusException refus)
        {
            throw refus;
        }
        catch (Exception erreur)
            when (erreur is HttpRequestException
                || erreur is OperationCanceledException && !annulation.IsCancellationRequested
            )
        {
            throw new RefusException($"{service} est injoignable. Vérifiez que le serveur a accès à internet.", 502);
        }
    }

    public async Task<byte[]> BytesAsync(string adresse, int maximum, CancellationToken annulation)
    {
        var donnees = new MemoryStream();

        await ReadAsync(
            adresse,
            maximum,
            (octets, _) =>
            {
                donnees.Write(octets.Span);
                return Task.CompletedTask;
            },
            annulation
        );

        return donnees.ToArray();
    }

    public async Task<JsonElement> JsonAsync(string adresse, CancellationToken annulation, int maximum = 40 << 20)
    {
        try
        {
            using var document = JsonDocument.Parse(await BytesAsync(adresse, maximum, annulation));
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new RefusException($"Réponse illisible de {service}.", 502);
        }
    }

    public void Dispose() => _http.Dispose();
}
