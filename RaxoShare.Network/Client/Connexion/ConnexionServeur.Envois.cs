using System.Net;
using System.Net.Http.Headers;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>Envois du backoffice destinés à ce PC.</summary>
public sealed partial class ConnexionServeur
{
    public Task<List<EnvoiRecu>> DeploymentsAsync(CancellationToken annulation = default)
    {
        return LireAsync<List<EnvoiRecu>>("api/agent/deployments", annulation);
    }

    public Task ReportDeploymentAsync(string id, CompteRenduEnvoi compteRendu, CancellationToken annulation = default)
    {
        return PublierAsync($"api/agent/deployments/{Uri.EscapeDataString(id)}/report", compteRendu, annulation);
    }

    /// <summary>
    /// Ouvre un fichier d'un envoi à partir de <paramref name="decalage"/>. Resumed est faux si le serveur renvoie tout
    /// le fichier.
    /// </summary>
    public async Task<(HttpResponseMessage Response, bool Resumed)> OpenDeploymentFileAsync(
        string id,
        string empreinte,
        long decalage,
        CancellationToken annulation
    )
    {
        using var requete = new HttpRequestMessage(
            HttpMethod.Get,
            $"api/agent/deployments/{Uri.EscapeDataString(id)}/files/{Uri.EscapeDataString(empreinte)}"
        );

        if (decalage > 0)
        {
            requete.Headers.Range = new RangeHeaderValue(decalage, null);
        }

        var reponse = await EnvoyerAsync(requete, null, annulation);
        return (reponse, reponse.StatusCode == HttpStatusCode.PartialContent);
    }
}
