using System.Net.Http.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>Forums, messages privés, machines du compte et administration.</summary>
public sealed partial class ConnexionServeur
{
    static string E(string id) => Uri.EscapeDataString(id);

    // ---------- forums ----------
    public Task<List<InfosForum>> ForumsAsync(CancellationToken annulation = default) =>
        LireAsync<List<InfosForum>>("api/forums", annulation);

    public Task<ListeSujets> TopicsAsync(string forum, int page = 1, CancellationToken annulation = default) =>
        LireAsync<ListeSujets>($"api/forums/{E(forum)}?page={page}", annulation);

    /// <summary>Page 0 : la dernière.</summary>
    public Task<ContenuSujet> TopicAsync(string id, int page = 0, CancellationToken annulation = default) =>
        LireAsync<ContenuSujet>($"api/topics/{E(id)}?page={page}", annulation);

    public Task<ReponseCreation> CreateTopicAsync(
        string forum,
        DemandeSujet demande,
        CancellationToken annulation = default
    ) => PublierAsync<ReponseCreation>($"api/forums/{E(forum)}/topics", JsonContent.Create(demande), annulation);

    public Task<ReponseCreation> ReplyAsync(string sujet, string texte, CancellationToken annulation = default) =>
        PublierAsync<ReponseCreation>(
            $"api/topics/{E(sujet)}/posts",
            JsonContent.Create(new DemandeTexte(texte)),
            annulation
        );

    public Task EditTopicAsync(string id, ModificationSujet modification, CancellationToken annulation = default) =>
        PublierAsync($"api/topics/{E(id)}", modification, annulation, HttpMethod.Put);

    public Task EditPostAsync(string id, string texte, CancellationToken annulation = default) =>
        PublierAsync($"api/posts/{E(id)}", new DemandeTexte(texte), annulation, HttpMethod.Put);

    public Task DeletePostAsync(string id, CancellationToken annulation = default) =>
        SupprimerAsync($"api/posts/{E(id)}", annulation);

    // ---------- messages privés ----------
    public Task<List<InfosConversation>> ConversationsAsync(CancellationToken annulation = default) =>
        LireAsync<List<InfosConversation>>("api/messages", annulation);

    public Task<Conversation> ConversationAsync(string utilisateur, CancellationToken annulation = default) =>
        LireAsync<Conversation>("api/messages/" + E(utilisateur), annulation);

    public Task<ReponseCreation> SendMessageAsync(
        string utilisateur,
        string texte,
        CancellationToken annulation = default
    ) =>
        PublierAsync<ReponseCreation>(
            "api/messages/" + E(utilisateur),
            JsonContent.Create(new DemandeTexte(texte)),
            annulation
        );

    public Task ReportContentAsync(string genre, string id, string motif, CancellationToken annulation = default) =>
        PublierAsync("api/reports", new DemandeSignalement(genre, id, motif), annulation);

    public Task<List<InfosSignalement>> ReportsAsync(CancellationToken annulation = default) =>
        LireAsync<List<InfosSignalement>>("api/reports", annulation);

    public Task CloseReportAsync(string id, bool retirer, CancellationToken annulation = default) =>
        SupprimerAsync($"api/reports/{E(id)}?remove={(retirer ? "true" : "false")}", annulation);

    // ---------- compte ----------
    public Task ChangePasswordAsync(string courant, string suivant, CancellationToken annulation = default) =>
        PublierAsync("api/me/password", new DemandeMotDePasse(courant, suivant), annulation);

    public Task<List<InfosAppareil>> DevicesAsync(CancellationToken annulation = default) =>
        LireAsync<List<InfosAppareil>>("api/devices", annulation);

    public Task RemoveDeviceAsync(string id, CancellationToken annulation = default) =>
        SupprimerAsync("api/devices/" + E(id), annulation);

    // ---------- administration ----------
    public Task SetupAsync(DemandeInstallation demande, CancellationToken annulation = default) =>
        PublierAsync("api/setup", demande, annulation);

    public Task<EtatServeur> StatusAsync(CancellationToken annulation = default) =>
        LireAsync<EtatServeur>("api/admin/status", annulation);

    public Task<List<InfosEmplacement>> SetPlaceAsync(
        string id,
        string? chemin,
        CancellationToken annulation = default
    ) =>
        PublierAsync<List<InfosEmplacement>>(
            "api/admin/places/" + E(id),
            JsonContent.Create(new DemandeEmplacement(chemin)),
            annulation,
            HttpMethod.Put
        );

    public Task<InfosSauvegardes> BackupsAsync(CancellationToken annulation = default) =>
        LireAsync<InfosSauvegardes>("api/admin/backups", annulation);

    public Task SetBackupPlanAsync(PlanSauvegarde plan, CancellationToken annulation = default) =>
        PublierAsync("api/admin/backups", plan, annulation, HttpMethod.Put);

    public Task SetCommunityAsync(ReglagesCommunaute reglages, CancellationToken annulation = default) =>
        PublierAsync("api/admin/community", reglages, annulation, HttpMethod.Put);

    /// <summary>
    /// Télécharge la vidéo ou la notice d'un jeu dans folder et renvoie son chemin. L'extension vient d'une liste
    /// fermée : le fichier sera ouvert par Windows.
    /// </summary>
    public async Task<string> DownloadExtraAsync(
        string jeu,
        string genre,
        string dossier,
        CancellationToken annulation = default
    )
    {
        using var requete = new HttpRequestMessage(HttpMethod.Get, $"api/games/{E(jeu)}/{genre}");
        using var reponse = await EnvoyerAsync(requete, null, annulation);
        var extension = Path.GetExtension(reponse.Content.Headers.ContentDisposition?.FileName?.Trim('"') ?? "")
            .ToLowerInvariant();

        if (extension is not (".mp4" or ".webm" or ".mkv" or ".avi" or ".wmv" or ".mov" or ".pdf"))
        {
            throw new InvalidDataException("Type de fichier refusé.");
        }

        Directory.CreateDirectory(dossier);
        var fichier = Path.Combine(dossier, $"{Guid.NewGuid():n}{extension}");
        await using var sortie = File.Create(fichier);
        await reponse.Content.CopyToAsync(sortie, annulation);
        return fichier;
    }
}
