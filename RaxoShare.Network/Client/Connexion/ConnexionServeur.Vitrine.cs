using System.Net;
using System.Net.Http.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>Accueil et Store composés dans le backoffice.</summary>
public sealed partial class ConnexionServeur
{
    /// <summary>Pages à afficher. Avec une version connue, attend un changement ; null si rien n'a changé.</summary>
    public async Task<VitrineAffichee?> VitrineAsync(string? connus, CancellationToken annulation = default)
    {
        using var requete = new HttpRequestMessage(HttpMethod.Get, "api/vitrine?known=" + Echapper(connus));
        using var reponse = await EnvoyerAsync(requete, TimeSpan.FromSeconds(40), annulation);

        if (reponse.StatusCode == HttpStatusCode.NoContent)
        {
            return null;
        }

        return await reponse.Content.ReadFromJsonAsync<VitrineAffichee>(annulation);
    }

    /// <summary>Image d'un bloc. L'adresse vient du serveur : elle doit rester sur ce serveur.</summary>
    public Task<byte[]> PictureAsync(string adresse, int largeur, CancellationToken annulation = default)
    {
        if (adresse.StartsWith("/api/"))
        {
            return LireOctetsAsync($"{adresse[1..]}&w={largeur}", annulation);
        }

        throw new ArgumentException("Adresse d'image incorrecte.");
    }

    public Task<ElementAffiche> ArticleAsync(string id, CancellationToken annulation = default) =>
        LireAsync<ElementAffiche>("api/vitrine/articles/" + Echapper(id), annulation);

    public Task<AdministrationVitrine> AdminVitrineAsync(CancellationToken annulation = default) =>
        LireAsync<AdministrationVitrine>("api/admin/vitrine", annulation);

    public Task<AdministrationVitrine> SetVitrineAsync(
        EnregistrementVitrine vitrine,
        CancellationToken annulation = default
    ) =>
        PublierAsync<AdministrationVitrine>(
            "api/admin/vitrine",
            JsonContent.Create(vitrine),
            annulation,
            HttpMethod.Put
        );

    public Task<ReponseApercu> PreviewVitrineAsync(DemandeApercu demande, CancellationToken annulation = default) =>
        PublierAsync<ReponseApercu>("api/admin/vitrine/preview", JsonContent.Create(demande), annulation);

    public Task<ReponseMedia> AddVitrineImageAsync(byte[] image, CancellationToken annulation = default) =>
        PublierAsync<ReponseMedia>("api/admin/vitrine/images", new ByteArrayContent(image), annulation, HttpMethod.Put);

    public Task<Article> AddArticleAsync(Article article, CancellationToken annulation = default) =>
        PublierAsync<Article>("api/admin/articles", JsonContent.Create(article), annulation);

    public Task DeleteArticleAsync(string id, CancellationToken annulation = default) =>
        SupprimerAsync("api/admin/articles/" + Echapper(id), annulation);

    public Task SetTrendsAsync(ReglagesTendances tendances, CancellationToken annulation = default) =>
        PublierAsync("api/admin/trends", tendances, annulation, HttpMethod.Put);
}
