using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Recherche et téléchargement des visuels. Rien n'est contacté tant qu'un fondateur n'a pas activé un service ; seul
/// le titre cherché est envoyé.
/// </summary>
public sealed partial class ServiceVisuels : IDisposable
{
    const int MaxJson = 8 << 20;
    const int MaxImage = 25 << 20;

    static readonly TimeSpan Rythme = TimeSpan.FromMilliseconds(300);
    static readonly TimeSpan Garder = TimeSpan.FromMinutes(20);

    public static readonly FournisseurVisuels[] All =
    [
        new SteamGridDb(),
        new Igdb(),
        new TheGamesDb(),
        new EmuMovies(),
        new Tmdb(),
    ];

    sealed record Saved(bool Enabled, Dictionary<string, string> Keys);

    readonly string _fichier;
    readonly HttpClient _http;
    readonly MagasinVisuels _media;
    readonly GestionnaireRepertoires _partages;
    readonly Bibliotheque _bibliotheque;
    readonly ILogger<ServiceVisuels> _journal;
    readonly Lock _verrou = new();
    readonly SemaphoreSlim _tour = new(1);
    readonly ConcurrentDictionary<string, (VisuelTrouve Found, DateTime At)> _vu = [];
    Dictionary<string, Saved> _enregistre;
    DateTime _dernier;
    CancellationTokenSource? _arreter;
    EtatVisuels _etat = new(false, 0, 0, 0, "", null, 0);

    public ServiceVisuels(
        string donnees,
        MagasinVisuels media,
        GestionnaireRepertoires partages,
        Bibliotheque bibliotheque,
        ILogger<ServiceVisuels> journal,
        HttpMessageHandler? gestionnaire = null
    )
    {
        _media = media;
        _partages = partages;
        _bibliotheque = bibliotheque;
        _journal = journal;
        // Hors des sauvegardes : les clés ne quittent pas ce serveur.
        _fichier = Path.Combine(donnees, "services-visuels.json");

        try
        {
            if (File.Exists(_fichier))
            {
                _enregistre = JsonSerializer.Deserialize<Dictionary<string, Saved>>(File.ReadAllText(_fichier)) ?? [];
            }
            else
            {
                _enregistre = [];
            }
        }
        catch (JsonException)
        {
            _enregistre = [];
        }

        _http = new(
            gestionnaire
                ?? new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(10) }
        )
        {
            Timeout = TimeSpan.FromSeconds(40),
        };

        _http.DefaultRequestHeaders.UserAgent.ParseAdd("MediaClient/1.0");
    }

    public void Dispose()
    {
        _arreter?.Cancel();
        _http.Dispose();
    }

    // ---------- réglages ----------
    static FournisseurVisuels Trouver(string id) =>
        All.FirstOrDefault(fournisseur => fournisseur.Id == id) ?? throw new RefusException("Service inconnu.", 404);

    static bool EstPret(FournisseurVisuels fournisseur, Saved? enregistre) =>
        enregistre is not null
        && fournisseur.Fields.All(champ => enregistre.Keys.GetValueOrDefault(champ.Id) is { Length: > 0 });

    public List<InfosFournisseur> List()
    {
        lock (_verrou)
        {
            return
            [
                .. All.Select(fournisseur =>
                    fournisseur.Info(
                        _enregistre.GetValueOrDefault(fournisseur.Id)?.Enabled == true,
                        EstPret(fournisseur, _enregistre.GetValueOrDefault(fournisseur.Id))
                    )
                ),
            ];
        }
    }

    IEnumerable<(FournisseurVisuels Provider, Dictionary<string, string> Keys)> FournisseursActifs(string genre)
    {
        lock (_verrou)
        {
            return
            [
                .. All.Where(fournisseur =>
                        fournisseur.Kinds.Contains(genre)
                        && _enregistre.GetValueOrDefault(fournisseur.Id) is { Enabled: true } enregistre
                        && EstPret(fournisseur, enregistre)
                    )
                    .Select(fournisseur => (p: fournisseur, _enregistre[fournisseur.Id].Keys)),
            ];
        }
    }

    public void Set(string id, ModificationFournisseur modification)
    {
        var fournisseur = Trouver(id);

        lock (_verrou)
        {
            var cles = new Dictionary<string, string>(_enregistre.GetValueOrDefault(id)?.Keys ?? []);

            // Un champ laissé vide garde la clé déjà enregistrée.
            foreach (var champ in fournisseur.Fields)
            {
                if (modification.Keys?.GetValueOrDefault(champ.Id)?.Trim() is { Length: > 0 } valeur)
                {
                    if (valeur.Length <= 2000 && valeur.All(caractere => caractere is > ' ' and < (char)127))
                    {
                        cles[champ.Id] = valeur;
                    }
                    else
                    {
                        throw new RefusException("Cette clé contient des caractères impossibles.");
                    }
                }
            }

            var suivant = new Saved(modification.Enabled, cles);

            if (modification.Enabled && !EstPret(fournisseur, suivant))
            {
                throw new RefusException("Renseignez d'abord les clés de ce service.");
            }

            _enregistre[id] = suivant;
            Enregistrer();
        }
    }

    public void Forget(string id)
    {
        var fournisseur = Trouver(id);

        lock (_verrou)
        {
            _enregistre.Remove(fournisseur.Id);
            Enregistrer();
        }
    }

    void Enregistrer()
    {
        File.WriteAllText(_fichier + ".tmp", JsonSerializer.Serialize(_enregistre));

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_fichier + ".tmp", UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Move(_fichier + ".tmp", _fichier, true);
    }

    public async Task TestAsync(string id, CancellationToken annulation)
    {
        var fournisseur = Trouver(id);
        Saved? enregistre;

        lock (_verrou)
        {
            enregistre = _enregistre.GetValueOrDefault(id);
        }

        if (!EstPret(fournisseur, enregistre))
        {
            throw new RefusException("Renseignez d'abord les clés de ce service.");
        }

        await fournisseur.TestAsync(AppelPour(fournisseur, annulation), enregistre!.Keys);
    }

    // ---------- réseau ----------
    static bool EstAutorise(FournisseurVisuels fournisseur, Uri adresse) =>
        adresse.Scheme == Uri.UriSchemeHttps
        && adresse.IsDefaultPort
        && fournisseur.Hosts.Any(hote =>
        {
            if (hote.StartsWith("*."))
            {
                return adresse.Host.EndsWith(hote[1..], StringComparison.OrdinalIgnoreCase);
            }

            return adresse.Host.Equals(hote, StringComparison.OrdinalIgnoreCase);
        });

    async Task<byte[]> EnvoyerAsync(
        FournisseurVisuels fournisseur,
        HttpRequestMessage requete,
        int maximum,
        CancellationToken annulation
    )
    {
        using var _ = requete;

        if (requete.RequestUri is not { } adresse || !EstAutorise(fournisseur, adresse))
        {
            throw new RefusException($"{fournisseur.Name} a donné une adresse inattendue.", 502);
        }

        await _tour.WaitAsync(annulation);

        try
        {
            // Les services limitent le rythme : au plus trois requêtes par seconde.
            if (_dernier + Rythme - DateTime.UtcNow is { Ticks: > 0 } attente)
            {
                await Task.Delay(attente, annulation);
            }

            _dernier = DateTime.UtcNow;
        }
        finally
        {
            _tour.Release();
        }

        try
        {
            using var reponse = await _http.SendAsync(requete, HttpCompletionOption.ResponseHeadersRead, annulation);

            if (!reponse.IsSuccessStatusCode)
            {
                throw reponse.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest =>
                        new RefusException(
                            $"{fournisseur.Name} a refusé la demande. Vérifiez les clés, ou la limite d'utilisation du service.",
                            502
                        ),
                    HttpStatusCode.TooManyRequests => new RefusException(
                        $"{fournisseur.Name} demande de patienter : trop de requêtes.",
                        502
                    ),
                    HttpStatusCode.NotFound => new RefusException($"{fournisseur.Name} n'a rien trouvé.", 404),
                    _ => new RefusException(
                        $"{fournisseur.Name} ne fonctionne pas pour le moment ({(int)reponse.StatusCode}).",
                        502
                    ),
                };
            }

            await using var flux = await reponse.Content.ReadAsStreamAsync(annulation);
            var donnees = new MemoryStream();
            var tampon = new byte[1 << 16];

            for (int lus; (lus = await flux.ReadAsync(tampon, annulation)) > 0; )
            {
                if (donnees.Length + lus > maximum)
                {
                    throw new RefusException($"Réponse trop lourde de {fournisseur.Name}.", 502);
                }

                donnees.Write(tampon, 0, lus);
            }

            return donnees.ToArray();
        }
        catch (Exception erreur)
            when (erreur is HttpRequestException or IOException
                || erreur is OperationCanceledException && !annulation.IsCancellationRequested
            )
        {
            // Le message d'origine peut contenir l'adresse, donc une clé : il n'est pas repris.
            throw new RefusException(
                $"{fournisseur.Name} est injoignable. Vérifiez que le serveur a accès à internet.",
                502
            );
        }
    }

    FournisseurVisuels.Call AppelPour(FournisseurVisuels fournisseur, CancellationToken annulation) =>
        async requete =>
        {
            try
            {
                using var document = JsonDocument.Parse(await EnvoyerAsync(fournisseur, requete, MaxJson, annulation));
                return document.RootElement.Clone();
            }
            catch (JsonException)
            {
                throw new RefusException($"Réponse illisible de {fournisseur.Name}.", 502);
            }
        };

    /// <summary>Télécharge puis redessine une image : seul un vrai fichier d'image est gardé.</summary>
    async Task<byte[]?> ImageAsync(
        FournisseurVisuels fournisseur,
        string? adresse,
        int largeur,
        bool png,
        CancellationToken annulation
    )
    {
        if (adresse is null || !Uri.TryCreate(adresse, UriKind.Absolute, out var adresseCourante))
        {
            return null;
        }

        if (!EstAutorise(fournisseur, adresseCourante))
        {
            throw new RefusException($"{fournisseur.Name} a donné une adresse inattendue.", 502);
        }

        var brut = await EnvoyerAsync(
            fournisseur,
            await fournisseur.ImageRequestAsync(
                AppelPour(fournisseur, annulation),
                ClesDe(fournisseur),
                adresseCourante
            ),
            MaxImage,
            annulation
        );

        return Miniatures.Redraw(new MemoryStream(brut), largeur, png);
    }

    Dictionary<string, string> ClesDe(FournisseurVisuels fournisseur)
    {
        lock (_verrou)
        {
            return _enregistre.GetValueOrDefault(fournisseur.Id)?.Keys
                ?? throw new RefusException("Ce service n'est plus connecté.");
        }
    }

    // ---------- recherche à la main ----------
    public async Task<List<CandidatVisuel>> SearchAsync(
        string genre,
        string titre,
        CancellationToken annulation,
        string? plateforme = null,
        string? rom = null
    )
    {
        titre = titre.Trim();

        if (titre.Length is 0 or > 200)
        {
            throw new RefusException("Indiquez un titre.");
        }

        var active = FournisseursActifs(genre).ToList();

        if (active.Count == 0)
        {
            throw new RefusException("Aucun service n'est activé pour ce type de contenu.");
        }

        foreach (var ancien in _vu.Where(paire => paire.Value.At < DateTime.UtcNow - Garder))
        {
            _vu.TryRemove(ancien.Key, out _);
        }

        var liste = new List<CandidatVisuel>();
        RefusException? echec = null;

        foreach (var (fournisseur, cles) in active)
        {
            try
            {
                foreach (
                    var visuel in await fournisseur.SearchAsync(
                        AppelPour(fournisseur, annulation),
                        cles,
                        new(titre, plateforme, rom)
                    )
                )
                {
                    var jeton = Guid.NewGuid().ToString("n");
                    _vu[jeton] = (visuel, DateTime.UtcNow);

                    liste.Add(
                        new(
                            jeton,
                            fournisseur.Name,
                            visuel.Title,
                            visuel.Year,
                            visuel.Notes,
                            visuel.Cover is not null || fournisseur is SteamGridDb
                        )
                    );
                }
            }
            catch (RefusException erreur)
            {
                echec = erreur;
            }
        }

        return liste.Count == 0 && echec is not null ? throw echec : liste;
    }

    async Task<(FournisseurVisuels, VisuelTrouve)> Chosen(string jeton, CancellationToken annulation)
    {
        if (!_vu.TryGetValue(jeton, out var releve))
        {
            throw new RefusException("Ce résultat a expiré. Relancez la recherche.", 404);
        }

        var fournisseur = Trouver(releve.Found.Provider);

        if (releve.Found.Cover is not null)
        {
            return (fournisseur, releve.Found);
        }

        if (
            FournisseursActifs(fournisseur.Kinds[0]).FirstOrDefault(actif => actif.Provider == fournisseur).Keys
            is not { } cles
        )
        {
            throw new RefusException("Ce service n'est plus activé.");
        }

        var entier = await fournisseur.CompleteAsync(AppelPour(fournisseur, annulation), cles, releve.Found);
        _vu[jeton] = (entier, releve.At);
        return (fournisseur, entier);
    }

    /// <summary>Aperçu relayé par le serveur : le navigateur ne contacte jamais le service.</summary>
    public async Task<byte[]?> PreviewAsync(string jeton, CancellationToken annulation)
    {
        var (fournisseur, visuel) = await Chosen(jeton, annulation);
        return await ImageAsync(fournisseur, visuel.Cover, 320, false, annulation);
    }

    public async Task ApplyAsync(string cle, string jeton, CancellationToken annulation)
    {
        if (cle is null || jeton is null || (!cle.StartsWith("game:") && !cle.StartsWith("share:")))
        {
            throw new RefusException("Élément inconnu.", 404);
        }

        var (fournisseur, visuel) = await Chosen(jeton, annulation);

        if (await RangerAsync(cle, fournisseur, visuel, annulation) is null)
        {
            throw new RefusException($"{fournisseur.Name} n'a pas d'image utilisable pour ce titre.");
        }
    }

    async Task<FicheVisuels?> RangerAsync(
        string cle,
        FournisseurVisuels fournisseur,
        VisuelTrouve visuel,
        CancellationToken annulation
    )
    {
        async Task<string?> Prendre(string? adresse, int largeur, bool png = false)
        {
            try
            {
                if (await ImageAsync(fournisseur, adresse, largeur, png, annulation) is { } donnees)
                {
                    return _media.Add(donnees, png);
                }

                return null;
            }
            catch (RefusException erreur) when (erreur.Status is 404 or 502)
            {
                _journal.LogWarning("Image non téléchargée : {Message}", erreur.Message);
                return null;
            }
        }

        var jaquette = await Prendre(visuel.Cover, 900);

        if (jaquette is null)
        {
            return null;
        }

        if (fournisseur.NeedsCompletion)
        {
            try
            {
                visuel = await fournisseur.CompleteAsync(
                    AppelPour(fournisseur, annulation),
                    ClesDe(fournisseur),
                    visuel
                );
            }
            catch (RefusException erreur)
            {
                _journal.LogWarning("Images complémentaires absentes : {Message}", erreur.Message);
            }
        }

        var fond = await Prendre(visuel.Background, 1600);
        var logo = await Prendre(visuel.Logo, 800, true);
        var captures = new List<string>();

        foreach (var texte in visuel.Shots ?? [])
        {
            if (await Prendre(texte, 1600) is { } capture)
            {
                captures.Add(capture);
            }
        }

        var fiche = new FicheVisuels(
            visuel.Title,
            visuel.Year,
            visuel.Notes is { Length: > 3000 } notes ? notes[..3000] : visuel.Notes,
            fournisseur.Name,
            jaquette,
            fond,
            logo,
            captures
        );

        _media.Set(cle, fiche);
        return fiche;
    }

    // ---------- remplissage automatique ----------
    public EtatVisuels Status
    {
        get
        {
            lock (_verrou)
            {
                return _etat with { Stored = _media.Count };
            }
        }
    }

    void ChangerEtat(Func<EtatVisuels, EtatVisuels> changement)
    {
        lock (_verrou)
        {
            _etat = changement(_etat);
        }
    }

    /// <summary>Jeux LaunchBox sans jaquette, puis films et jeux des répertoires sans affiche.</summary>
    public List<CibleVisuel> Missing()
    {
        List<CibleVisuel> liste = [];

        try
        {
            IEnumerable<InfosJeu> jeuxSansJaquette;

            if (_bibliotheque.Get() is var instantane)
            {
                jeuxSansJaquette = instantane.Catalog.Games.Where(jeu =>
                    !jeu.HasCover || instantane.Drawn.Contains(jeu.Id)
                );
            }
            else
            {
                jeuxSansJaquette = [];
            }

            liste.AddRange(
                jeuxSansJaquette.Select(jeu => new CibleVisuel(
                    MagasinVisuels.GameKey(jeu.Id),
                    jeu.Title,
                    jeu.Platform,
                    TypesRepertoire.Games
                ))
            );
        }
        catch (Exception erreur)
            when (erreur is RefusException or IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            // pas de bibliothèque LaunchBox : les répertoires suffisent
        }

        try
        {
            liste.AddRange(_partages.Missing());
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException) { }

        return liste;
    }

    public void Start()
    {
        if (!FournisseursActifs(TypesRepertoire.Games).Any() && !FournisseursActifs(TypesRepertoire.Videos).Any())
        {
            throw new RefusException("Activez d'abord un service.");
        }

        lock (_verrou)
        {
            if (_etat.Running)
            {
                throw new RefusException("Une recherche est déjà en cours.", 409);
            }

            _etat = new(true, 0, 0, 0, "", null, 0);
            _arreter = new();
        }

        var annulation = _arreter.Token;

        _ = Task.Run(async () =>
        {
            string? erreur = null;

            try
            {
                await RemplirAsync(annulation);
            }
            catch (OperationCanceledException)
            {
                erreur = "Recherche interrompue.";
            }
            catch (Exception erreurCourante)
            {
                if (erreurCourante is RefusException)
                {
                    erreur = erreurCourante.Message;
                }
                else
                {
                    erreur = "La recherche s'est arrêtée sur une erreur.";
                }

                _journal.LogError("Visuels : {Message}", erreurCourante.Message);
            }

            ChangerEtat(etat => etat with { Running = false, Current = "", Error = erreur });
        });
    }

    public void Cancel()
    {
        lock (_verrou)
        {
            _arreter?.Cancel();
        }
    }

    async Task RemplirAsync(CancellationToken annulation)
    {
        var cibles = Missing().Where(cible => FournisseursActifs(cible.Kind).Any()).ToList();
        ChangerEtat(etat => etat with { Total = cibles.Count });
        var echecs = 0;

        foreach (var cibleCourante in cibles)
        {
            annulation.ThrowIfCancellationRequested();
            ChangerEtat(etat => etat with { Current = cibleCourante.Title });
            var (titre, annee) = Clean(cibleCourante.Title, cibleCourante.Kind == TypesRepertoire.Videos);

            foreach (var (fournisseur, cles) in FournisseursActifs(cibleCourante.Kind))
            {
                try
                {
                    // Sans titre identique, on ne devine pas : le choix se fait à la main.
                    var correspondance = Best(
                        await fournisseur.SearchAsync(
                            AppelPour(fournisseur, annulation),
                            cles,
                            new(titre, cibleCourante.Group, cibleCourante.Rom)
                        ),
                        titre,
                        annee
                    );

                    echecs = 0;

                    if (correspondance is null)
                    {
                        continue;
                    }

                    var visuel = correspondance;

                    if (correspondance.Cover is null)
                    {
                        visuel = await fournisseur.CompleteAsync(
                            AppelPour(fournisseur, annulation),
                            cles,
                            correspondance
                        );
                    }

                    if (await RangerAsync(cibleCourante.Key, fournisseur, visuel, annulation) is null)
                    {
                        continue;
                    }

                    ChangerEtat(etat => etat with { Found = etat.Found + 1 });
                    break;
                }
                catch (RefusException erreur) when (erreur.Status == 404) { }
                // Clé refusée ou panne : inutile d'insister sur toute la bibliothèque.
                catch (RefusException) when (++echecs < 4) { }
            }

            ChangerEtat(etat => etat with { Done = etat.Done + 1 });
        }
    }

    public static VisuelTrouve? Best(IEnumerable<VisuelTrouve> liste, string titre, string? annee)
    {
        var identiques = liste.Where(visuel => TitleKey(visuel.Title) == TitleKey(titre)).ToList();

        if (annee is null)
        {
            return identiques.FirstOrDefault();
        }

        return identiques.FirstOrDefault(visuel => visuel.Year == annee)
            ?? identiques.FirstOrDefault(visuel => visuel.Year is null);
    }

    /// <summary>« Le.Film.1999.1080p » devient « Le Film » (1999) ; « Jeu (Europe) [FR] » devient « Jeu ».</summary>
    public static (string Title, string? Year) Clean(string nom, bool pellicule)
    {
        var texte = nom.Contains(' ') ? nom : nom.Replace('.', ' ').Replace('_', ' ');
        string? annee = null;

        // « FIFA 2005 » : hors parenthèses, l'année d'un jeu fait partie de son titre.
        if (
            YearPart()
                .Matches(texte)
                .LastOrDefault(correspondance =>
                    correspondance.Index > 0
                    && (pellicule || texte[correspondance.Index] is '(' or '[')
                )
                is { } correspondanceCourante
            && int.Parse(correspondanceCourante.Groups[1].Value) <= DateTime.UtcNow.Year + 2
        )
        {
            annee = correspondanceCourante.Groups[1].Value;
            texte = texte[..correspondanceCourante.Index];
        }

        texte = Spaces()
            .Replace((pellicule ? Tags() : Nothing()).Replace(Brackets().Replace(texte, " "), " "), " ")
            .Trim(' ', '-', '.');

        return (texte == "" ? nom : texte, annee);
    }

    /// <summary>Titre comparable : « Big Deal, The » vaut « The Big Deal », et « & » vaut « and ».</summary>
    public static string TitleKey(string titre) => Plain(Article().Replace(titre, " ").Replace("&", " and "));

    [GeneratedRegex(@"^(the|le|la|les)\s+|,\s*(the|le|la|les)(?=$|\s*[:(-])", RegexOptions.IgnoreCase)]
    private static partial Regex Article();

    public static string Plain(string texte) =>
        string.Concat(
                texte
                    .Normalize(NormalizationForm.FormD)
                    .Where(caractere =>
                        CharUnicodeInfo.GetUnicodeCategory(caractere) != UnicodeCategory.NonSpacingMark
                        && char.IsLetterOrDigit(caractere)
                    )
            )
            .ToLowerInvariant();

    [GeneratedRegex(@"[\s(\[]((?:19|20)\d{2})(?=$|[\s)\]])")]
    private static partial Regex YearPart();

    [GeneratedRegex(@"\([^)]*\)|\[[^\]]*\]")]
    private static partial Regex Brackets();

    [GeneratedRegex(
        @"\b(2160p|1080p|720p|480p|4k|uhd|bluray|blu-ray|brrip|bdrip|dvdrip|webrip|web-dl|hdtv|x264|x265|h264|h265|hevc|multi|vostfr|vff|truefrench|french)\b.*$",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex Tags();

    [GeneratedRegex("(?!)")]
    private static partial Regex Nothing();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
