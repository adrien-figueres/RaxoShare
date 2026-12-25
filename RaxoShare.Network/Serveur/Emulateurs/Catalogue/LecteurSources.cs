using System.Globalization;
using System.IO.Enumeration;
using System.Text.Json;
using System.Text.RegularExpressions;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Cherche la dernière version d'un émulateur chez sa source, et la télécharge.</summary>
public sealed partial class LecteurSources : IDisposable
{
    const int TailleReponseMaximale = 8 << 20;
    const string AdresseDolphin = "https://dolphin-emu.org/update/latest/beta/";

    static readonly string[] HotesGitHub =
    [
        "api.github.com",
        "github.com",
        "release-assets.githubusercontent.com",
        "objects.githubusercontent.com",
    ];

    /// <summary>Un paquet pour autre chose que Windows 64 bits, ou qui n'est pas l'émulateur lui-même.</summary>
    static readonly string[] MotsExclus =
    [
        "linux",
        "ubuntu",
        "macos",
        "darwin",
        "android",
        "arm64",
        "aarch64",
        "installer",
        "setup",
        "symbols",
        "pdb",
        "debug",
        "libretro",
        "source",
    ];

    /// <summary>Fichier publié avec une version. Taille et Sha valent 0 et « » s'ils sont inconnus.</summary>
    sealed record FichierPublie(string Nom, string Adresse, long Taille, string Sha, string Date);

    readonly ClientHttpRestreint _gitHub;
    readonly ClientHttpRestreint _autres;

    public LecteurSources(HttpMessageHandler? gestionnaire = null)
    {
        var rythme = TimeSpan.FromMilliseconds(200);

        _gitHub = new ClientHttpRestreint("GitHub", HotesGitHub, rythme, gestionnaire);
        _autres = new ClientHttpRestreint("Cette source", null, rythme, gestionnaire);
    }

    /// <summary>« v2.8.2 », « 1.63 » ou « v.0.22.0 ». Le nom d'une compilation (« latest ») n'est pas un numéro.</summary>
    [GeneratedRegex(@"^\D{0,12}?([0-9]+(?:[._][0-9]+)*[a-z]?)\z")]
    private static partial Regex Numero();

    [GeneratedRegex(@"[0-9]+(?:\.[0-9]+)+")]
    private static partial Regex NumeroDansUnNom();

    [GeneratedRegex(@"^sha256:([0-9a-fA-F]{64})\z")]
    private static partial Regex Empreinte();

    public async Task<VersionDisponible> LatestAsync(SourceEmulateur source, CancellationToken annulation)
    {
        JsonElement reponse;

        try
        {
            if (source.Kind == TypesSource.Direct)
            {
                return LireLienDirect(source);
            }

            if (source.Kind == TypesSource.Dolphin)
            {
                reponse = await _autres.JsonAsync(AdresseDolphin, annulation, TailleReponseMaximale);

                return LireDolphin(source, reponse);
            }

            reponse = await LireDerniereAsync(source, annulation);

            return LireVersion(source, reponse);
        }
        catch (Exception erreur) when (erreur is KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new RefusException("La réponse de cette source est illisible. Vérifiez son type et son adresse.", 502);
        }
    }

    // ---------- dernière version ----------
    async Task<JsonElement> LireDerniereAsync(SourceEmulateur source, CancellationToken annulation)
    {
        var adresse = new Uri(source.Address);
        var projet = adresse.AbsolutePath.Trim('/');
        var client = _autres;
        string versions;

        if (source.Kind == TypesSource.GitLab)
        {
            versions = $"https://{adresse.Host}/api/v4/projects/{Uri.EscapeDataString(projet)}/releases?per_page=5";

            return PremiereVersion(await client.JsonAsync(versions, annulation, TailleReponseMaximale));
        }

        if (source.Kind == TypesSource.GitHub)
        {
            client = _gitHub;
            versions = $"https://api.github.com/repos/{projet}/releases";
        }
        else
        {
            versions = $"https://{adresse.Host}/api/v1/repos/{projet}/releases";
        }

        try
        {
            return await client.JsonAsync(versions + "/latest", annulation, TailleReponseMaximale);
        }
        catch (RefusException erreur) when (erreur.Status == 404)
        {
            // Projet qui ne publie que des préversions : elles ne sont pas dans « latest ».
        }

        return PremiereVersion(await client.JsonAsync(versions, annulation, TailleReponseMaximale));
    }

    static JsonElement PremiereVersion(JsonElement versions)
    {
        foreach (var version in versions.EnumerateArray())
        {
            if (!EstVrai(version, "draft") && !EstVrai(version, "upcoming_release"))
            {
                return version;
            }
        }

        throw new RefusException("Ce projet n'a publié aucune version.", 404);
    }

    static bool EstVrai(JsonElement element, string nom)
    {
        JsonElement valeur;

        return element.TryGetProperty(nom, out valeur) && valeur.ValueKind == JsonValueKind.True;
    }

    static string LireTexte(JsonElement element, string nom)
    {
        JsonElement valeur;

        if (element.TryGetProperty(nom, out valeur) && valeur.ValueKind == JsonValueKind.String)
        {
            return valeur.GetString() ?? "";
        }

        return "";
    }

    static VersionDisponible LireVersion(SourceEmulateur source, JsonElement version)
    {
        var numero = Numero().Match(LireTexte(version, "tag_name"));
        FichierPublie paquet;
        string nomVersion;
        string adresse;

        if (source.Template != "")
        {
            if (!numero.Success)
            {
                throw new RefusException("Le numéro de la dernière version est illisible.", 502);
            }

            nomVersion = numero.Groups[1].Value;
            adresse = source.Template.Replace("{version}", nomVersion);

            return new VersionDisponible(nomVersion, NomDuLien(adresse), adresse, 0, "", false);
        }

        paquet = Choisir(source, ListerFichiers(source, version));

        if (numero.Success)
        {
            nomVersion = numero.Groups[1].Value;
        }
        else
        {
            // Une compilation continue garde la même étiquette : seule sa date change.
            nomVersion = LireJour(paquet.Date, version);
        }

        return new VersionDisponible(
            nomVersion,
            paquet.Nom,
            paquet.Adresse,
            paquet.Taille,
            paquet.Sha,
            source.Kind == TypesSource.GitHub
        );
    }

    static string LireJour(string dateDuPaquet, JsonElement version)
    {
        string[] textes =
        [
            dateDuPaquet,
            LireTexte(version, "published_at"),
            LireTexte(version, "released_at"),
            LireTexte(version, "created_at"),
        ];

        foreach (var texte in textes)
        {
            DateTimeOffset date;

            if (DateTimeOffset.TryParse(texte, CultureInfo.InvariantCulture, out date))
            {
                return date.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
        }

        throw new RefusException("Le numéro de la dernière version est illisible.", 502);
    }

    // ---------- paquets ----------
    static List<FichierPublie> ListerFichiers(SourceEmulateur source, JsonElement version)
    {
        var fichiers = new List<FichierPublie>();
        var publies = version.GetProperty("assets");

        if (source.Kind == TypesSource.GitLab)
        {
            foreach (var lien in publies.GetProperty("links").EnumerateArray())
            {
                fichiers.Add(LireLienGitLab(lien));
            }

            return fichiers;
        }

        foreach (var publie in publies.EnumerateArray())
        {
            var empreinte = Empreinte().Match(LireTexte(publie, "digest"));
            var sha = "";

            if (empreinte.Success)
            {
                sha = empreinte.Groups[1].Value.ToLowerInvariant();
            }

            fichiers.Add(
                new FichierPublie(
                    LireTexte(publie, "name"),
                    LireTexte(publie, "browser_download_url"),
                    publie.GetProperty("size").GetInt64(),
                    sha,
                    LireTexte(publie, "updated_at")
                )
            );
        }

        return fichiers;
    }

    static FichierPublie LireLienGitLab(JsonElement lien)
    {
        var nom = LireTexte(lien, "name");
        var adresse = LireTexte(lien, "direct_asset_url");

        if (adresse == "")
        {
            adresse = LireTexte(lien, "url");
        }

        // Le nom d'un lien est libre : celui du fichier est à la fin de l'adresse.
        if (!OuvreurPaquet.EstPaquet(nom))
        {
            nom = NomDuLien(LireTexte(lien, "url"));
        }

        return new FichierPublie(nom, adresse, 0, "", "");
    }

    static FichierPublie Choisir(SourceEmulateur source, List<FichierPublie> fichiers)
    {
        FichierPublie? meilleur = null;
        var meilleurRang = -1;

        foreach (var fichier in fichiers)
        {
            var rang = RangDuPaquet(source.Filter, fichier.Nom);

            if (rang > meilleurRang)
            {
                meilleur = fichier;
                meilleurRang = rang;
            }
        }

        if (meilleur is not null)
        {
            return meilleur;
        }

        if (source.Filter != "")
        {
            throw new RefusException(
                $"Aucun fichier .zip ou .7z de la dernière version ne correspond à « {source.Filter} »."
            );
        }

        throw new RefusException(
            "Aucun paquet .zip ou .7z pour Windows dans la dernière version. Précisez le nom du paquet dans la source."
        );
    }

    /// <summary>-1 : ce fichier ne convient pas. Sinon, le plus grand rang l'emporte.</summary>
    static int RangDuPaquet(string filtre, string nom)
    {
        var minuscules = nom.ToLowerInvariant();

        if (!OuvreurPaquet.EstPaquet(nom))
        {
            return -1;
        }

        if (filtre != "")
        {
            if (FileSystemName.MatchesSimpleExpression(filtre, nom, ignoreCase: true))
            {
                return 0;
            }

            return -1;
        }

        if (MotsExclus.Any(minuscules.Contains) || !minuscules.Contains("win"))
        {
            return -1;
        }

        if (minuscules.Contains("64"))
        {
            return 1;
        }

        return 0;
    }

    static VersionDisponible LireDolphin(SourceEmulateur source, JsonElement reponse)
    {
        var version = LireTexte(reponse, "shortrev");

        foreach (var paquet in reponse.GetProperty("artifacts").EnumerateArray())
        {
            var adresse = LireTexte(paquet, "url");
            var nom = NomDuLien(adresse);

            if (version != "" && RangDuPaquet(source.Filter, nom) >= 0)
            {
                return new VersionDisponible(version, nom, adresse, 0, "", false);
            }
        }

        throw new RefusException("Le site de Dolphin ne propose pas de paquet pour Windows.", 502);
    }

    /// <summary>Un lien direct n'annonce pas de version : elle est lue dans le nom du fichier, si elle y est.</summary>
    static VersionDisponible LireLienDirect(SourceEmulateur source)
    {
        var nom = NomDuLien(source.Address);
        var numero = NumeroDansUnNom().Match(nom);

        return new VersionDisponible(numero.Value, nom, source.Address, 0, "", false);
    }

    static string NomDuLien(string adresse)
    {
        Uri? lien;

        if (!Uri.TryCreate(adresse, UriKind.Absolute, out lien))
        {
            return "";
        }

        return Uri.UnescapeDataString(lien.Segments[^1]);
    }

    // ---------- téléchargement ----------
    public Task ReadAsync(
        VersionDisponible version,
        long maximum,
        Func<ReadOnlyMemory<byte>, long, Task> ecrire,
        CancellationToken annulation
    )
    {
        var client = _autres;
        Uri? adresse;

        if (!Uri.TryCreate(version.Adresse, UriKind.Absolute, out adresse))
        {
            throw new RefusException("Cette source a donné une adresse inattendue.", 502);
        }

        if (version.SurGitHub)
        {
            client = _gitHub;
        }

        return client.ReadAsync(adresse.AbsoluteUri, maximum, ecrire, annulation);
    }

    public void Dispose()
    {
        _gitHub.Dispose();
        _autres.Dispose();
    }
}
