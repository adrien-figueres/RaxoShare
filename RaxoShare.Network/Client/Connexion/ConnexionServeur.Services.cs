using System.Net.Http.Headers;
using System.Net.Http.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>Émulateurs du serveur, lancement depuis un répertoire et succès RetroAchievements.</summary>
public sealed partial class ConnexionServeur
{
    public Task<PlanPartie> PlayPlanAsync(string partage, string chemin, CancellationToken annulation = default) =>
        LireAsync<PlanPartie>(
            $"{CheminPartage(partage)}/plan?path={Echapper(chemin)}",
            annulation,
            TimeSpan.FromMinutes(1)
        );

    /// <summary>Ouvre un fichier de répertoire, ou l'archive d'un émulateur, à partir de offset.</summary>
    public async Task<(HttpResponseMessage Response, bool Resumed)> OpenAsync(
        string adresse,
        long decalage,
        CancellationToken annulation
    )
    {
        using var requete = new HttpRequestMessage(HttpMethod.Get, adresse);

        if (decalage > 0)
        {
            requete.Headers.Range = new RangeHeaderValue(decalage, null);
        }

        var reponse = await EnvoyerAsync(requete, TimeSpan.FromMinutes(1), annulation);
        return (reponse, reponse.StatusCode == System.Net.HttpStatusCode.PartialContent);
    }

    public static string ShareFileAddress(string partage, string chemin) =>
        $"{CheminPartage(partage)}/file?path={Echapper(chemin)}";

    public static string ToolAddress(string id) => $"api/tools/{Uri.EscapeDataString(id)}/file";

    public Task<ProgressionRetro> RetroMeAsync(CancellationToken annulation = default) =>
        LireAsync<ProgressionRetro>("api/retro/me", annulation, TimeSpan.FromMinutes(1));

    public Task LinkRetroAsync(string utilisateur, CancellationToken annulation = default) =>
        PublierAsync("api/retro/me", new LienRetro(utilisateur), annulation, HttpMethod.Put);

    /// <summary>Succès d'un jeu, ou null si RetroAchievements ne le connaît pas ou n'est pas connecté.</summary>
    public async Task<JeuRetro?> RetroGameAsync(string id, CancellationToken annulation = default)
    {
        using var requete = new HttpRequestMessage(HttpMethod.Get, "api/retro/games/" + Uri.EscapeDataString(id));
        using var reponse = await EnvoyerAsync(requete, TimeSpan.FromMinutes(1), annulation);

        if (reponse.StatusCode == System.Net.HttpStatusCode.NoContent)
        {
            return null;
        }

        return await reponse.Content.ReadFromJsonAsync<JeuRetro>(annulation);
    }

    public Task<byte[]> RetroBadgeAsync(string nom, CancellationToken annulation = default) =>
        LireOctetsAsync("api/retro/badges/" + Uri.EscapeDataString(nom), annulation);

    static string CheminReglages(string id) => "api/emulator-settings/" + Uri.EscapeDataString(id);

    public Task<List<InfosReglagesEmulateur>> EmulatorSettingsListAsync(CancellationToken annulation = default) =>
        LireAsync<List<InfosReglagesEmulateur>>("api/emulator-settings", annulation);

    /// <summary>Réglages partagés d'un émulateur ; null s'il n'y en a pas, ou si le serveur est trop ancien.</summary>
    public async Task<ReglagesEmulateur?> EmulatorSettingsAsync(string id, CancellationToken annulation = default)
    {
        try
        {
            return await LireAsync<ReglagesEmulateur>(CheminReglages(id), annulation);
        }
        catch (ErreurServeurException erreur) when (erreur.Status == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public Task ShareEmulatorSettingsAsync(
        string id,
        List<FichierReglages> fichiers,
        bool automatique = false,
        CancellationToken annulation = default,
        List<BiosPartage>? bios = null
    ) =>
        PublierAsync(
            CheminReglages(id) + (automatique ? "?auto=true" : ""),
            new DemandeReglagesEmulateur(fichiers, bios),
            annulation,
            HttpMethod.Put
        );

    static string CheminDuBios(string id, string empreinte) =>
        $"{CheminReglages(id)}/bios/{Uri.EscapeDataString(empreinte)}";

    public Task<byte[]> EmulatorBiosAsync(string id, string empreinte, CancellationToken annulation = default) =>
        LireOctetsAsync(CheminDuBios(id, empreinte), annulation);

    /// <summary>Envoie un BIOS. Il n'est distribué qu'une fois cité par ShareEmulatorSettingsAsync.</summary>
    public async Task SendEmulatorBiosAsync(
        string id,
        string empreinte,
        byte[] contenu,
        CancellationToken annulation = default
    )
    {
        using var requete = new HttpRequestMessage(HttpMethod.Put, CheminDuBios(id, empreinte))
        {
            Content = new ByteArrayContent(contenu),
        };

        using var reponse = await EnvoyerAsync(requete, TimeSpan.FromMinutes(2), annulation);
    }

    public Task RemoveEmulatorSettingsAsync(string id, CancellationToken annulation = default) =>
        SupprimerAsync(CheminReglages(id), annulation);

    public Task<List<AdministrationEmulateur>> ToolsAsync(CancellationToken annulation = default) =>
        LireAsync<List<AdministrationEmulateur>>("api/admin/tools", annulation);

    public Task InstallToolAsync(string id, CancellationToken annulation = default) =>
        PublierAsync($"api/admin/tools/{Uri.EscapeDataString(id)}/install", new { }, annulation);
}
