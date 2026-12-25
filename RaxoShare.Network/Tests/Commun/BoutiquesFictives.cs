using System.Net;
using System.Text;

namespace RaxoShare.Network.Tests;

/// <summary>Remplace Internet : chaque début d'adresse connu a sa réponse, les autres donnent une erreur 404.</summary>
sealed class BoutiquesFictives : HttpMessageHandler
{
    readonly Dictionary<string, (HttpStatusCode Status, string Content)> _reponses = [];

    /// <summary>Adresses demandées, suivies du contenu envoyé.</summary>
    public List<string> Requests { get; } = [];

    public void Answer(string debut, string contenu, HttpStatusCode etat = HttpStatusCode.OK) =>
        _reponses[debut] = (etat, contenu);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        var adresse = request.RequestUri!.AbsoluteUri;
        var envoye = "";

        if (request.Content is not null)
        {
            envoye = await request.Content.ReadAsStringAsync(cancel);
        }

        lock (Requests)
        {
            Requests.Add(adresse + " " + envoye);
        }

        foreach (var (debut, reponse) in _reponses)
        {
            if (adresse.StartsWith(debut, StringComparison.Ordinal))
            {
                return new HttpResponseMessage(reponse.Status)
                {
                    Content = new StringContent(reponse.Content, Encoding.UTF8, "application/json"),
                };
            }
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }
}
