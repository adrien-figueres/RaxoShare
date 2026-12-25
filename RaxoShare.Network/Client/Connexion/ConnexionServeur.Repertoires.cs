using System.Net.Http.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>Répertoires partagés du serveur.</summary>
public sealed partial class ConnexionServeur
{
    static string CheminPartage(string id) => "api/shares/" + Uri.EscapeDataString(id);

    static string Echapper(string? texte) => Uri.EscapeDataString(texte ?? "");

    public Task<List<InfosRepertoire>> SharesAsync(CancellationToken annulation = default) =>
        LireAsync<List<InfosRepertoire>>("api/shares", annulation);

    public Task<ContenuRepertoire> ShareItemsAsync(string id, string chemin, CancellationToken annulation = default) =>
        LireAsync<ContenuRepertoire>(
            $"{CheminPartage(id)}/items?path={Echapper(chemin)}",
            annulation,
            TimeSpan.FromMinutes(1)
        );

    public Task<byte[]> ShareThumbAsync(
        string id,
        string chemin,
        int largeur,
        CancellationToken annulation = default
    ) => LireOctetsAsync($"{CheminPartage(id)}/thumb?path={Echapper(chemin)}&w={largeur}", annulation);

    /// <summary>
    /// Copie un fichier, ou un dossier sous forme de .zip, sans jamais remplacer un fichier existant. Renvoie son
    /// chemin.
    /// </summary>
    public async Task<string> DownloadShareAsync(
        string id,
        ElementRepertoire element,
        string dossier,
        IProgress<long>? progression = null,
        CancellationToken annulation = default
    )
    {
        var zip = element.Type == TypesElement.Folder;

        using var requete = new HttpRequestMessage(
            HttpMethod.Get,
            $"{CheminPartage(id)}/{(zip ? "zip" : "file")}?path={Echapper(element.Path)}"
        );

        using var reponse = await EnvoyerAsync(requete, TimeSpan.FromMinutes(1), annulation);
        Directory.CreateDirectory(dossier);

        // Le nom vient du serveur : seule sa dernière partie est gardée, sans caractère interdit.
        var nom = string.Concat(
                Path.GetFileName(element.Name.Replace('\\', '/'))
                    .Select(caractere => Path.GetInvalidFileNameChars().Contains(caractere) ? '_' : caractere)
            )
            .Trim(' ', '.');

        if (nom == "")
        {
            nom = "fichier";
        }

        if (zip)
        {
            nom += ".zip";
        }

        var partie = Path.Combine(dossier, $"{Guid.NewGuid():n}.raxopart");

        try
        {
            await using (var sortie = File.Create(partie))
            {
                await using (var entree = await reponse.Content.ReadAsStreamAsync(annulation))
                {
                    var tampon = new byte[1 << 17];
                    long termine = 0;

                    for (int lus; (lus = await entree.ReadAsync(tampon, annulation)) > 0; )
                    {
                        await sortie.WriteAsync(tampon.AsMemory(0, lus), annulation);
                        progression?.Report(termine += lus);
                    }
                }
            }

            string racineNom = Path.GetFileNameWithoutExtension(nom);
            string extension = Path.GetExtension(nom);
            string destination = Path.Combine(dossier, nom);

            for (var i = 2; Path.Exists(destination); i++)
            {
                destination = Path.Combine(dossier, $"{racineNom} ({i}){extension}");
            }

            File.Move(partie, destination);
            return destination;
        }
        finally
        {
            File.Delete(partie);
        }
    }

    public async Task<string> UploadShareAsync(
        string id,
        string chemin,
        string fichier,
        CancellationToken annulation = default
    )
    {
        await using var entree = File.OpenRead(fichier);

        using var requete = new HttpRequestMessage(
            HttpMethod.Put,
            $"{CheminPartage(id)}/file?path={Echapper(chemin)}&name={Echapper(Path.GetFileName(fichier))}"
        )
        {
            Content = new StreamContent(entree, 1 << 17),
        };

        using var reponse = await EnvoyerAsync(requete, TimeSpan.FromHours(12), annulation);
        return (await reponse.Content.ReadFromJsonAsync<ReponseElement>(annulation))!.Path;
    }

    public Task<ReponseElement> NewShareFolderAsync(
        string id,
        string chemin,
        string nom,
        CancellationToken annulation = default
    ) =>
        PublierAsync<ReponseElement>(
            $"{CheminPartage(id)}/folder?path={Echapper(chemin)}",
            JsonContent.Create(new DemandeNom(nom)),
            annulation
        );

    public Task<ReponseElement> RenameShareItemAsync(
        string id,
        string chemin,
        string nom,
        CancellationToken annulation = default
    ) =>
        PublierAsync<ReponseElement>(
            $"{CheminPartage(id)}/rename?path={Echapper(chemin)}",
            JsonContent.Create(new DemandeNom(nom)),
            annulation
        );

    public Task DeleteShareItemAsync(string id, string chemin, CancellationToken annulation = default) =>
        SupprimerAsync($"{CheminPartage(id)}/item?path={Echapper(chemin)}", annulation);

    public Task<List<AdministrationRepertoire>> AdminSharesAsync(CancellationToken annulation = default) =>
        LireAsync<List<AdministrationRepertoire>>("api/admin/shares", annulation);

    public Task<ReponseElement> CreateShareAsync(
        ModificationRepertoire modification,
        CancellationToken annulation = default
    ) => PublierAsync<ReponseElement>("api/admin/shares", JsonContent.Create(modification), annulation);

    public Task RemoveShareAsync(string id, CancellationToken annulation = default) =>
        SupprimerAsync("api/admin/shares/" + Uri.EscapeDataString(id), annulation);
}
