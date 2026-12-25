using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Succès de RetroAchievements. Le serveur interroge le site avec la clé d'un fondateur ; chaque membre indique
/// seulement son pseudo public.
/// </summary>
public sealed partial class ServiceRetroAchievements : IDisposable
{
    const string Api = "https://retroachievements.org/API/API_";
    const string RacineBadges = "https://media.retroachievements.org/Badge/";

    static readonly TimeSpan AgeListe = TimeSpan.FromDays(7);
    static readonly TimeSpan AgeProgression = TimeSpan.FromMinutes(3);

    sealed class Data
    {
        public string User { get; set; } = "";
        public string Key { get; set; } = "";
        public Dictionary<string, string> Members { get; set; } = [];
    }

    sealed record Entry(int Id, string Title);

    readonly string _fichier;
    readonly string _cache;

    readonly ClientHttpRestreint _http;
    readonly Lock _verrou = new();
    readonly SemaphoreSlim _listes = new(1);
    readonly ConcurrentDictionary<string, (DateTime At, JeuRetro Game)> _progression = [];
    readonly ConcurrentDictionary<string, List<Entry>> _jeux = [];
    Data _donnees;

    public ServiceRetroAchievements(string donnees, HttpMessageHandler? gestionnaire = null)
    {
        donnees = Path.GetFullPath(donnees);
        _fichier = Path.Combine(donnees, "retroachievements.json"); // hors des sauvegardes, comme les autres clés
        _cache = Path.Combine(donnees, "succes");
        Directory.CreateDirectory(_cache);

        _http = new(
            "RetroAchievements",
            ["retroachievements.org", "media.retroachievements.org"],
            TimeSpan.FromMilliseconds(400),
            gestionnaire
        );

        try
        {
            if (File.Exists(_fichier))
            {
                _donnees = JsonSerializer.Deserialize<Data>(File.ReadAllText(_fichier)) ?? new();
            }
            else
            {
                _donnees = new();
            }
        }
        catch (JsonException)
        {
            _donnees = new();
        }
    }

    public void Dispose() => _http.Dispose();

    void Enregistrer()
    {
        File.WriteAllText(_fichier + ".tmp", JsonSerializer.Serialize(_donnees));

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_fichier + ".tmp", UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Move(_fichier + ".tmp", _fichier, true);
    }

    [GeneratedRegex(@"^[A-Za-z0-9]{2,40}$")]
    private static partial Regex UserName();

    [GeneratedRegex(@"^[A-Za-z0-9]{10,100}$")]
    private static partial Regex KeyFormat();

    [GeneratedRegex(@"^\d{1,9}(_lock)?$")]
    private static partial Regex BadgeName();

    static string VerifierUtilisateur(string? utilisateur)
    {
        if ((utilisateur ?? "").Trim() is var utilisateurCourant && UserName().IsMatch(utilisateurCourant))
        {
            return utilisateurCourant;
        }

        throw new RefusException("Ce pseudo RetroAchievements n'est pas valable.");
    }

    string Cle
    {
        get
        {
            lock (_verrou)
            {
                return _donnees.Key;
            }
        }
    }

    bool Pret => Cle != "";

    Task<JsonElement> Demander(string nom, string requete, string cle, CancellationToken annulation) =>
        _http.JsonAsync($"{Api}{nom}.php?{requete}&y={cle}", annulation);

    static string Texte(JsonElement element, string nom)
    {
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(nom, out var valeur))
        {
            if (valeur.ValueKind == JsonValueKind.String)
            {
                return valeur.GetString()!;
            }

            if (valeur.ValueKind == JsonValueKind.Null)
            {
                return "";
            }

            return valeur.ToString();
        }

        return "";
    }

    static int Numero(JsonElement element, string nom) =>
        int.TryParse(Texte(element, nom), out var numero) ? numero : 0;

    // ---------- réglages ----------
    public AdministrationRetro Admin()
    {
        lock (_verrou)
        {
            return new(_donnees.Key != "", _donnees.User == "" ? null : _donnees.User, _donnees.Members.Count);
        }
    }

    public async Task SetAsync(ClesRetro cles, CancellationToken annulation)
    {
        var utilisateur = VerifierUtilisateur(cles.User);
        var cle = string.IsNullOrWhiteSpace(cles.Key) ? Cle : cles.Key.Trim();

        if (!KeyFormat().IsMatch(cle))
        {
            throw new RefusException(
                "Cette clé n'est pas valable. Copiez la « Web API Key » de vos réglages RetroAchievements."
            );
        }

        // La clé est essayée avant d'être enregistrée.
        if (Texte(await Demander("GetUserProfile", "u=" + utilisateur, cle, annulation), "User") == "")
        {
            throw new RefusException("RetroAchievements ne connaît pas ce pseudo.");
        }

        lock (_verrou)
        {
            _donnees.User = utilisateur;
            _donnees.Key = cle;
            Enregistrer();
        }
    }

    public void Forget()
    {
        lock (_verrou)
        {
            _donnees.User = "";
            _donnees.Key = "";
            Enregistrer();
        }

        _progression.Clear();
    }

    // ---------- membres ----------
    string? UtilisateurLie(string? membre)
    {
        lock (_verrou)
        {
            return membre is null ? null : _donnees.Members.GetValueOrDefault(membre);
        }
    }

    public async Task<ProgressionRetro> MeAsync(string? membre, CancellationToken annulation)
    {
        if (!Pret || UtilisateurLie(membre) is not { } utilisateur)
        {
            return new(Pret && membre is not null, null, 0, 0);
        }

        try
        {
            var profil = await Demander("GetUserProfile", "u=" + utilisateur, Cle, annulation);

            return new(
                true,
                utilisateur,
                Numero(profil, "TotalPoints") + Numero(profil, "TotalSoftcorePoints"),
                Numero(profil, "TotalPoints")
            );
        }
        catch (RefusException)
        {
            return new(true, utilisateur, 0, 0);
        }
    }

    public async Task LinkAsync(string membre, string? utilisateur, CancellationToken annulation)
    {
        if (string.IsNullOrWhiteSpace(utilisateur))
        {
            lock (_verrou)
            {
                _donnees.Members.Remove(membre);
                Enregistrer();
            }

            return;
        }

        if (!Pret)
        {
            throw new RefusException("RetroAchievements n'est pas connecté sur ce serveur.");
        }

        utilisateur = VerifierUtilisateur(utilisateur);
        string nom;

        try
        {
            nom = Texte(await Demander("GetUserProfile", "u=" + utilisateur, Cle, annulation), "User");
        }
        catch (RefusException erreur) when (erreur.Status == 404)
        {
            nom = "";
        }

        if (nom == "")
        {
            throw new RefusException("RetroAchievements ne connaît pas ce pseudo.");
        }

        lock (_verrou)
        {
            _donnees.Members[membre] = VerifierUtilisateur(nom);
            Enregistrer();
        }
    }

    // ---------- jeux ----------
    /// <summary>Listes gardées une semaine sur le disque, comme le demande la documentation du service.</summary>
    async Task<JsonElement> LireAvecCacheAsync(string nom, string appel, string requete, CancellationToken annulation)
    {
        var fichier = new FileInfo(Path.Combine(_cache, nom + ".json"));

        JsonElement? Lire()
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllBytes(fichier.FullName));
                return document.RootElement.Clone();
            }
            catch (Exception erreur) when (erreur is IOException or JsonException)
            {
                return null;
            }
        }

        if (
            fichier.Exists
            && fichier.LastWriteTimeUtc > DateTime.UtcNow - AgeListe
            && Lire() is { } recent
        )
        {
            return recent;
        }

        try
        {
            var resultat = await Demander(appel, requete, Cle, annulation);

            if (resultat.ValueKind != JsonValueKind.Array)
            {
                throw new RefusException("Réponse inattendue de RetroAchievements.", 502);
            }

            await File.WriteAllTextAsync(fichier.FullName + ".tmp", resultat.GetRawText(), annulation);
            File.Move(fichier.FullName + ".tmp", fichier.FullName, true);
            return resultat;
        }
        catch (RefusException) when (fichier.Exists && Lire() is not null)
        {
            return Lire()!.Value;
        } // panne du site : l'ancienne liste suffit
    }

    static readonly Dictionary<string, string> Alias = new()
    {
        ["nintendoentertainmentsystem"] = "nes",
        ["supernintendoentertainmentsystem"] = "snes",
        ["supernintendo"] = "snes",
        ["segagenesis"] = "megadrive",
        ["segamegadrive"] = "megadrive",
        ["sonypsp"] = "playstationportable",
        ["psp"] = "playstationportable",
        ["necturbografx16"] = "turbografx16",
        ["segacd"] = "segacd",
        ["segamegacd"] = "segacd",
        ["mame"] = "arcade",
    };

    static readonly string[] Fabricants = ["nintendo", "sony", "sega", "microsoft", "atari", "nec", "snk", "bandai"];

    static string SansMarque(string texte)
    {
        var nomSimple = ServiceVisuels.Plain(texte);
        return Alias.GetValueOrDefault(nomSimple, nomSimple);
    }

    /// <summary>
    /// « Sony Playstation 2 » correspond à « PlayStation 2 », « SNES/Super Famicom » à « Super Nintendo Entertainment
    /// System ».
    /// </summary>
    public static bool SameConsole(string plateforme, string nom)
    {
        string Raccourcir(string nomSimple)
        {
            if (
                Fabricants.FirstOrDefault(marque =>
                    nomSimple.StartsWith(marque) && nomSimple.Length > marque.Length + 1
                ) is
                { } marqueCourante
            )
            {
                return nomSimple[marqueCourante.Length..];
            }

            return nomSimple;
        }

        var miens = SansMarque(plateforme);

        return nom
            .Split('/')
            .Select(SansMarque)
            .Any(nomCourant => nomCourant == miens || Raccourcir(nomCourant) == Raccourcir(miens));
    }

    async Task<int?> TrouverAsync(string titre, string plateforme, CancellationToken annulation)
    {
        await _listes.WaitAsync(annulation);

        try
        {
            if (!_jeux.TryGetValue(plateforme, out var liste))
            {
                var consoles = await LireAvecCacheAsync("consoles", "GetConsoleIDs", "a=1&g=1", annulation);

                var id = consoles
                    .EnumerateArray()
                    .Where(console => SameConsole(plateforme, Texte(console, "Name")))
                    .Select(console => Numero(console, "ID"))
                    .FirstOrDefault();

                liste = [];

                if (id > 0)
                {
                    foreach (
                        var jeu in (
                            await LireAvecCacheAsync($"jeux-{id}", "GetGameList", $"i={id}&f=1", annulation)
                        ).EnumerateArray()
                    )
                    {
                        if (Numero(jeu, "ID") is > 0 and var numero)
                        {
                            liste.Add(new(numero, Texte(jeu, "Title")));
                        }
                    }
                }

                _jeux[plateforme] = liste;
            }

            return Match(liste.Select(jeu => (jeu.Id, jeu.Title)), titre);
        }
        finally
        {
            _listes.Release();
        }
    }

    /// <summary>
    /// Titre identique seulement. Les variantes (hacks, démos, sous-ensembles) sont écartées ; « A | B » donne deux
    /// titres possibles.
    /// </summary>
    public static int? Match(IEnumerable<(int Id, string Title)> jeux, string titre)
    {
        var (propre, _) = ServiceVisuels.Clean(titre, false);

        foreach (var (id, nom) in jeux)
        {
            if (
                !nom.StartsWith('~')
                && !nom.Contains("[Subset", StringComparison.OrdinalIgnoreCase)
                && nom.Split('|')
                    .Any(nomCourant => ServiceVisuels.TitleKey(nomCourant) == ServiceVisuels.TitleKey(propre))
            )
            {
                return id;
            }
        }

        return null;
    }

    /// <summary>Succès d'un jeu et progression du membre ; null si le site ne connaît pas ce jeu.</summary>
    public async Task<JeuRetro?> GameAsync(InfosJeu jeu, string? membre, CancellationToken annulation)
    {
        if (!Pret || await TrouverAsync(jeu.Title, jeu.Platform, annulation) is not { } id)
        {
            return null;
        }

        var utilisateur = UtilisateurLie(membre);
        var cle = $"{id}/{utilisateur}";

        if (_progression.TryGetValue(cle, out var connus) && connus.At > DateTime.UtcNow - AgeProgression)
        {
            return connus.Game;
        }

        JsonElement resultat;

        if (utilisateur is null)
        {
            resultat = await Demander("GetGameExtended", $"i={id}", Cle, annulation);
        }
        else
        {
            resultat = await Demander("GetGameInfoAndUserProgress", $"g={id}&u={utilisateur}", Cle, annulation);
        }

        var liste = new List<(int Order, SuccesRetro A)>();

        // Sans succès, le site renvoie une liste vide au lieu d'un objet.
        if (resultat.TryGetProperty("Achievements", out var tous) && tous.ValueKind == JsonValueKind.Object)
        {
            foreach (var element in tous.EnumerateObject().Select(propriete => propriete.Value))
            {
                var difficile = Date(Texte(element, "DateEarnedHardcore"));

                liste.Add(
                    (
                        Numero(element, "DisplayOrder"),
                        new(
                            Numero(element, "ID"),
                            Texte(element, "Title"),
                            Texte(element, "Description"),
                            Numero(element, "Points"),
                            Texte(element, "BadgeName") is var badge && BadgeName().IsMatch(badge) ? badge : "",
                            difficile ?? Date(Texte(element, "DateEarned")),
                            difficile is not null
                        )
                    )
                );
            }
        }

        var jeuCourant = new JeuRetro(
            id,
            Texte(resultat, "Title"),
            utilisateur,
            [
                .. liste
                    .OrderBy(succes => succes.A.Earned is null)
                    .ThenBy(succes => succes.Order)
                    .Select(succes => succes.A),
            ]
        );

        if (_progression.Count > 2000)
        {
            _progression.Clear();
        }

        _progression[cle] = (DateTime.UtcNow, jeuCourant);
        return jeuCourant;
    }

    static DateTimeOffset? Date(string texte)
    {
        if (DateTimeOffset.TryParse(texte, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date))
        {
            return date;
        }

        return null;
    }

    /// <summary>Badge relayé par le serveur, et gardé : les launchers ne contactent jamais le site.</summary>
    public async Task<string?> BadgeAsync(string nom, CancellationToken annulation)
    {
        if (!Pret || !BadgeName().IsMatch(nom))
        {
            return null;
        }

        var fichier = Path.Combine(_cache, nom + ".png");

        if (File.Exists(fichier))
        {
            return fichier;
        }

        try
        {
            if (
                Miniatures.Redraw(
                    new MemoryStream(await _http.BytesAsync(RacineBadges + nom + ".png", 1 << 20, annulation)),
                    128,
                    true
                )
                is not { } png
            )
            {
                return null;
            }

            var temporaire = $"{fichier}.{Guid.NewGuid():n}";
            await File.WriteAllBytesAsync(temporaire, png, annulation);
            File.Move(temporaire, fichier, true);
            return fichier;
        }
        catch (RefusException)
        {
            return null;
        }
    }
}
