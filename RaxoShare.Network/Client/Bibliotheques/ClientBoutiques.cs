using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace RaxoShare.Network.Client;

/// <summary>
/// Échanges avec les boutiques, directement depuis ce PC. Les messages d'erreur ne citent jamais l'adresse appelée,
/// car elle peut contenir une clé.
/// </summary>
public sealed class ClientBoutiques
{
    const long TailleMaximale = 32 * 1024 * 1024;

    readonly HttpClient _http;

    /// <param name="transport">Remplaçable pour les essais.</param>
    public ClientBoutiques(HttpMessageHandler? transport = null)
    {
        // Une redirection est un refus : la boutique renvoie vers sa page de connexion.
        transport ??= new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.All,
        };

        _http = new HttpClient(transport)
        {
            Timeout = TimeSpan.FromSeconds(30),
            MaxResponseContentBufferSize = TailleMaximale,
        };

        _http.DefaultRequestHeaders.UserAgent.ParseAdd("RaxoShare");
    }

    public Task<JsonElement> GetAsync(string boutique, string adresse, string? jeton = null)
    {
        var demande = new HttpRequestMessage(HttpMethod.Get, adresse);

        if (jeton is not null)
        {
            demande.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jeton);
        }

        return SendAsync(boutique, demande);
    }

    public async Task<JsonElement> SendAsync(string boutique, HttpRequestMessage demande)
    {
        var octets = await LireAsync(boutique, demande);

        try
        {
            using var document = JsonDocument.Parse(octets);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new InvalidOperationException($"La réponse de {boutique} est illisible. Réessayez plus tard.");
        }
    }

    public Task<byte[]> ImageAsync(string boutique, string adresse) =>
        LireAsync(boutique, new HttpRequestMessage(HttpMethod.Get, adresse));

    async Task<byte[]> LireAsync(string boutique, HttpRequestMessage demande)
    {
        using (demande)
        {
            if (demande.RequestUri?.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidOperationException($"{boutique} a donné une adresse qui n'est pas sécurisée.");
            }

            try
            {
                using var reponse = await _http.SendAsync(demande);
                Verifier(boutique, reponse.StatusCode);
                return await reponse.Content.ReadAsByteArrayAsync();
            }
            catch (Exception erreur) when (erreur is HttpRequestException or OperationCanceledException)
            {
                throw new InvalidOperationException($"{boutique} ne répond pas. Vérifiez la connexion à Internet.");
            }
        }
    }

    static void Verifier(string boutique, HttpStatusCode etat)
    {
        var numero = (int)etat;

        if (numero is >= 200 and < 300)
        {
            return;
        }

        if (numero is 302 or 400 or 401 or 403)
        {
            throw new RefusBoutiqueException($"{boutique} refuse l'accès.");
        }

        if (etat == HttpStatusCode.TooManyRequests)
        {
            throw new InvalidOperationException(
                $"{boutique} a reçu trop de demandes. Réessayez dans quelques minutes."
            );
        }

        throw new InvalidOperationException($"{boutique} a répondu par une erreur ({numero}). Réessayez plus tard.");
    }
}
