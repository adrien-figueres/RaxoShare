using System.Text.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Résultat d'une recherche. Les adresses viennent du service et sont revérifiées avant tout téléchargement.
/// </summary>
public sealed record VisuelTrouve(
    string Provider,
    string Id,
    string Title,
    string? Year,
    string? Notes,
    string? Cover,
    string? Background = null,
    string? Logo = null,
    IReadOnlyList<string>? Shots = null
);

/// <summary>
/// Ce qu'on cherche. Rom : nom de fichier d'un jeu d'arcade, que certains services utilisent à la place du titre.
/// </summary>
public sealed record RechercheVisuel(string Title, string? Platform = null, string? Rom = null);

/// <summary>Service externe de visuels. Seuls ses propres hôtes, en HTTPS, peuvent être contactés.</summary>
public abstract class FournisseurVisuels(
    string id,
    string nom,
    string description,
    string siteWeb,
    string[] genres,
    ChampFournisseur[] champs,
    string[] hotes
)
{
    public string Id => id;
    public string Name => nom;
    public string[] Kinds => genres;
    public ChampFournisseur[] Fields => champs;
    public string[] Hosts => hotes;

    public InfosFournisseur Info(bool actif, bool pret) =>
        new(id, nom, description, siteWeb, [.. genres], [.. champs], actif, pret);

    public delegate Task<JsonElement> Call(HttpRequestMessage requete);

    public abstract Task TestAsync(Call appel, IReadOnlyDictionary<string, string> cles);

    public abstract Task<List<VisuelTrouve>> SearchAsync(
        Call appel,
        IReadOnlyDictionary<string, string> cles,
        RechercheVisuel voulu
    );

    /// <summary>Complète un résultat choisi, quand ses images demandent d'autres requêtes.</summary>
    public virtual Task<VisuelTrouve> CompleteAsync(
        Call appel,
        IReadOnlyDictionary<string, string> cles,
        VisuelTrouve visuel
    ) => Task.FromResult(visuel);

    /// <summary>Vrai si la jaquette arrive avec la recherche, mais pas les autres images.</summary>
    public virtual bool NeedsCompletion => false;

    /// <summary>Requête d'une image ; certains services y demandent aussi une clé.</summary>
    public virtual Task<HttpRequestMessage> ImageRequestAsync(
        Call appel,
        IReadOnlyDictionary<string, string> cles,
        Uri adresse
    ) => Task.FromResult(new HttpRequestMessage(HttpMethod.Get, adresse));

    protected static string Q(string texte) => Uri.EscapeDataString(texte);

    protected static HttpRequestMessage Get(string adresse, string? jeton = null)
    {
        var requete = new HttpRequestMessage(HttpMethod.Get, adresse);

        if (jeton is not null)
        {
            requete.Headers.Authorization = new("Bearer", jeton);
        }

        return requete;
    }

    protected static JsonElement? At(JsonElement element, params string[] chemin)
    {
        foreach (var nomChamp in chemin)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(nomChamp, out element))
            {
                return null;
            }
        }

        return element.ValueKind == JsonValueKind.Null ? null : element;
    }

    protected static string? Str(JsonElement element, params string[] chemin)
    {
        if (At(element, chemin) is { } valeur)
        {
            if (valeur.ValueKind == JsonValueKind.String)
            {
                if (valeur.GetString() is { Length: > 0 } texte)
                {
                    return texte;
                }

                return null;
            }

            return valeur.ToString();
        }

        return null;
    }

    protected static IEnumerable<JsonElement> List(JsonElement element, params string[] chemin) =>
        At(element, chemin) is { ValueKind: JsonValueKind.Array } elementCourant ? elementCourant.EnumerateArray() : [];

    protected static string? YearOf(string? date) => date is { Length: >= 4 } ? date[..4] : null;

    protected static string? UnixYear(JsonElement element, string nomCourant)
    {
        if (
            At(element, nomCourant) is { ValueKind: JsonValueKind.Number } valeur
            && valeur.TryGetInt64(out var secondes)
            && secondes is > -3_000_000_000 and < 100_000_000_000
        )
        {
            return DateTimeOffset.FromUnixTimeSeconds(secondes).Year.ToString();
        }

        return null;
    }
}
