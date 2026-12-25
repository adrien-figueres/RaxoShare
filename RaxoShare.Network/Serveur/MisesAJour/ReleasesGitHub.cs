using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RaxoShare.Network.Serveur;

/// <summary>Lit la dernière release de RaxoShare et télécharge le paquet du serveur, contrôlé par son empreinte.</summary>
public sealed partial class ReleasesGitHub(HttpMessageHandler? gestionnaire = null) : IDisposable
{
    public const string Depot = "adrien-figueres/RaxoShare";
    public const string NomPaquet = "RaxoShare-Serveur.msi";

    const long TailleMaximale = 600L << 20;
    const int TailleReponseMaximale = 4 << 20;

    static readonly string[] Hotes =
    [
        "api.github.com",
        "github.com",
        "release-assets.githubusercontent.com",
        "objects.githubusercontent.com",
    ];

    readonly ClientHttpRestreint _http = new("GitHub", Hotes, TimeSpan.FromMilliseconds(200), gestionnaire);

    /// <summary>Étiquette posée par Publier.ps1 : « v1.000.02 ». La première release, « v01.000.01 », a un zéro de plus.</summary>
    [GeneratedRegex(@"^v(0?[0-9]\.[0-9]{3}\.[0-9]{2})\z")]
    private static partial Regex Etiquette();

    [GeneratedRegex(@"^sha256:([0-9a-fA-F]{64})\z")]
    private static partial Regex EmpreinteSha();

    /// <summary>Dernière version publiée. GitHub écarte de lui-même les brouillons et les préversions.</summary>
    public async Task<VersionPubliee> LatestAsync(CancellationToken annulation)
    {
        JsonElement reponse;

        try
        {
            reponse = await _http.JsonAsync(
                $"https://api.github.com/repos/{Depot}/releases/latest",
                annulation,
                TailleReponseMaximale
            );
        }
        catch (RefusException erreur) when (erreur.Status == 404)
        {
            throw new RefusException("Aucune version de RaxoShare n'est publiée sur GitHub, ou le dépôt est privé.", 502);
        }

        try
        {
            return Lire(reponse);
        }
        catch (Exception erreur) when (erreur is KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new RefusException("Réponse inattendue de GitHub.", 502);
        }
    }

    static VersionPubliee Lire(JsonElement reponse)
    {
        var etiquette = reponse.GetProperty("tag_name").GetString() ?? "";
        var correspondance = Etiquette().Match(etiquette);

        if (!correspondance.Success)
        {
            throw new RefusException("Le numéro de la dernière version publiée est illisible.", 502);
        }

        foreach (var fichier in reponse.GetProperty("assets").EnumerateArray())
        {
            if (fichier.GetProperty("name").GetString() != NomPaquet)
            {
                continue;
            }

            return new VersionPubliee(
                Version.Parse(correspondance.Groups[1].Value),
                $"https://github.com/{Depot}/releases/tag/{etiquette}",
                $"https://github.com/{Depot}/releases/download/{etiquette}/{NomPaquet}",
                fichier.GetProperty("size").GetInt64(),
                LireEmpreinte(fichier)
            );
        }

        throw new RefusException($"La version {etiquette} ne contient pas {NomPaquet}.", 502);
    }

    static string LireEmpreinte(JsonElement fichier)
    {
        JsonElement valeur;
        Match correspondance;

        if (fichier.TryGetProperty("digest", out valeur))
        {
            correspondance = EmpreinteSha().Match(valeur.GetString() ?? "");

            if (correspondance.Success)
            {
                return correspondance.Groups[1].Value.ToLowerInvariant();
            }
        }

        throw new RefusException($"GitHub ne donne pas l'empreinte de {NomPaquet} : mise à jour refusée.", 502);
    }

    /// <summary>
    /// Télécharge le paquet. Un fichier incomplet ou modifié est effacé. L'avancement, en pourcentage, n'est donné que
    /// lorsqu'il change.
    /// </summary>
    public async Task DownloadAsync(
        VersionPubliee version,
        string destination,
        CancellationToken annulation,
        Action<int>? avancement = null
    )
    {
        var correct = false;
        var pourcentageAnnonce = 0;
        using var empreinte = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        if (version.Taille is <= 0 or > TailleMaximale)
        {
            throw new RefusException("La taille du paquet publié est anormale : mise à jour refusée.", 502);
        }

        try
        {
            await using (var sortie = File.Create(destination))
            {
                await _http.ReadAsync(
                    version.Adresse,
                    version.Taille,
                    async (octets, recus) =>
                    {
                        var pourcentage = (int)(recus * 100 / version.Taille);

                        await sortie.WriteAsync(octets, annulation);
                        empreinte.AppendData(octets.Span);

                        if (pourcentage > pourcentageAnnonce)
                        {
                            pourcentageAnnonce = pourcentage;
                            avancement?.Invoke(pourcentage);
                        }
                    },
                    annulation
                );
            }

            correct =
                new FileInfo(destination).Length == version.Taille
                && Convert.ToHexStringLower(empreinte.GetHashAndReset()) == version.Sha;
        }
        finally
        {
            if (!correct)
            {
                File.Delete(destination);
            }
        }

        if (!correct)
        {
            throw new RefusException("L'empreinte du paquet ne correspond pas : la mise à jour a été rejetée.", 502);
        }
    }

    public void Dispose()
    {
        _http.Dispose();
    }
}
