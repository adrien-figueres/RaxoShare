using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>DOSBox Staging et MAME : téléchargés chez GitHub, contrôlés par empreinte SHA-256, puis proposés tels quels aux launchers, qui refont ce contrôle.
/// Le serveur n'exécute jamais ces programmes. Aucun jeu n'est fourni.</summary>
public sealed partial class GestionnaireEmulateurs : IDisposable
{
    sealed record Definition(
        string Id,
        string Name,
        string Description,
        string Website,
        string Repo,
        Regex Asset,
        string Exe
    );

    sealed class Work
    {
        public bool Running;

        public string Step = "";
        public string Id = "";

        public int Percent;
        public string? Error;
        public CancellationTokenSource? Cancel;
    }

    sealed record Asset(string Name, long Size, string Sha, string Url);

    static readonly Definition[] Tous =
    [
        new(
            IdentifiantsEmulateurs.DosBox,
            "DOSBox Staging",
            "Fait tourner les jeux MS-DOS. Version moderne de DOSBox, libre (GPL).",
            "https://www.dosbox-staging.org/",
            "dosbox-staging/dosbox-staging",
            DosBoxAsset(),
            "dosbox.exe"
        ),
        new(
            IdentifiantsEmulateurs.Mame,
            "MAME",
            "Fait tourner les jeux d'arcade, et donne leur vrai titre à partir du nom des fichiers. Libre (GPL).",
            "https://www.mamedev.org/",
            "mamedev/mame",
            MameAsset(),
            "mame.exe"
        ),
    ];

    [GeneratedRegex(@"^dosbox-staging-windows-x64-v[\d.]+\.zip$")]
    private static partial Regex DosBoxAsset();

    [GeneratedRegex(@"^mame\d+b_x64\.exe$")]
    private static partial Regex MameAsset();

    [GeneratedRegex(@"^mame\d+lx\.zip$")]
    private static partial Regex MameList();

    [GeneratedRegex(@"^v?[\w.-]{1,40}$")]
    private static partial Regex Tag();

    static readonly string[] Hotes =
    [
        "api.github.com",
        "github.com",
        "release-assets.githubusercontent.com",
        "objects.githubusercontent.com",
    ];

    const long MaxTelechargement = 600L << 20;
    const long MaxDecompresse = 3L << 30;
    const long Marge = 2L << 30;

    readonly string _dossier;
    readonly string _index;
    readonly string _machines;

    readonly ClientHttpRestreint _http;
    readonly ILogger<GestionnaireEmulateurs> _journal;
    readonly Lock _verrou = new();
    readonly Dictionary<string, Work> _travail = IdentifiantsEmulateurs.All.ToDictionary(id => id, _ => new Work());
    readonly Dictionary<string, string> _dernieres = [];
    Dictionary<string, EmulateurInstalle> _installes;
    Dictionary<string, JeuArcade>? _connus;

    public GestionnaireEmulateurs(
        string donnees,
        ILogger<GestionnaireEmulateurs> journal,
        HttpMessageHandler? gestionnaire = null
    )
    {
        _journal = journal;
        _http = new("GitHub", Hotes, TimeSpan.FromMilliseconds(200), gestionnaire);
        _dossier = Path.Combine(Path.GetFullPath(donnees), "emulateurs");
        Directory.CreateDirectory(_dossier);
        _index = Path.Combine(_dossier, "index.json");
        _machines = Path.Combine(_dossier, "mame-jeux.json");

        try
        {
            if (File.Exists(_index))
            {
                _installes = JsonSerializer.Deserialize<Dictionary<string, EmulateurInstalle>>(File.ReadAllText(_index))
                    ?? [];
            }
            else
            {
                _installes = [];
            }
        }
        catch (JsonException)
        {
            _installes = [];
        }

        // Restes d'une installation interrompue.
        foreach (var fichier in Directory.EnumerateFiles(_dossier, "*.tmp"))
        {
            try
            {
                File.Delete(fichier);
            }
            catch (IOException) { }
        }
    }

    public void Dispose()
    {
        foreach (var travail in _travail.Values)
        {
            travail.Cancel?.Cancel();
        }

        _http.Dispose();
    }

    static Definition Trouver(string id) =>
        Tous.FirstOrDefault(definition => definition.Id == id) ?? throw new RefusException("Émulateur inconnu.", 404);

    string ZipDe(EmulateurInstalle emulateur) => Path.Combine(_dossier, $"{emulateur.Id}-{emulateur.Version}.paquet");

    public EmulateurInstalle? Installed(string id)
    {
        lock (_verrou)
        {
            if (_installes.GetValueOrDefault(id) is { } emulateur && File.Exists(ZipDe(emulateur)))
            {
                return emulateur;
            }

            return null;
        }
    }

    public string File_(string id)
    {
        if (Installed(id) is { } emulateur)
        {
            return ZipDe(emulateur);
        }

        throw new RefusException("Cet émulateur n'est pas installé sur le serveur.", 404);
    }

    public List<AdministrationEmulateur> List() =>
        [
            .. Tous.Select(definition =>
            {
                lock (_verrou)
                {
                    var travail = _travail[definition.Id];

                    return new AdministrationEmulateur(
                        definition.Id,
                        definition.Name,
                        definition.Description,
                        definition.Website,
                        "https://github.com/" + definition.Repo,
                        Installed(definition.Id),
                        _dernieres.GetValueOrDefault(definition.Id),
                        travail.Running,
                        travail.Step,
                        travail.Percent,
                        travail.Error
                    );
                }
            }),
        ];

    // ---------- installation ----------
    async Task<(string Version, List<Asset> Assets)> DerniereVersionAsync(
        Definition definition,
        CancellationToken annulation
    )
    {
        var resultat = await _http.JsonAsync(
            $"https://api.github.com/repos/{definition.Repo}/releases/latest",
            annulation
        );

        var etiquette = resultat.TryGetProperty("tag_name", out var valeur) ? valeur.GetString() ?? "" : "";

        if (!Tag().IsMatch(etiquette))
        {
            throw new RefusException("Réponse inattendue de GitHub.", 502);
        }

        string version;

        if (definition.Id == IdentifiantsEmulateurs.Mame && etiquette.StartsWith("mame0"))
        {
            version = "0." + etiquette[5..];
        }
        else
        {
            version = etiquette.TrimStart('v');
        }

        var fichiersPublies = resultat
            .GetProperty("assets")
            .EnumerateArray()
            .Select(element =>
            {
                string empreinte;

                if (
                    element.TryGetProperty("digest", out var signature)
                    && signature.GetString() is { } signatureCourante
                    && signatureCourante.StartsWith("sha256:")
                )
                {
                    empreinte = signatureCourante[7..].ToLowerInvariant();
                }
                else
                {
                    empreinte = "";
                }

                return new Asset(
                    element.GetProperty("name").GetString() ?? "",
                    element.GetProperty("size").GetInt64(),
                    empreinte,
                    $"https://github.com/{definition.Repo}/releases/download/{etiquette}/{element.GetProperty("name").GetString()}"
                );
            })
            .ToList();

        lock (_verrou)
        {
            _dernieres[definition.Id] = version;
        }

        return (version, fichiersPublies);
    }

    public Task CheckAsync(string id, CancellationToken annulation) => DerniereVersionAsync(Trouver(id), annulation);

    public void Install(string id)
    {
        var definition = Trouver(id);
        var travail = _travail[id];

        lock (_verrou)
        {
            if (travail.Running)
            {
                throw new RefusException("Une installation est déjà en cours.", 409);
            }

            travail.Running = true;
            travail.Step = "Recherche de la dernière version";
            travail.Percent = 0;
            travail.Error = null;
            travail.Cancel = new();
        }

        _ = Task.Run(async () =>
        {
            string? erreur = null;

            try
            {
                await InstallerAsync(definition, travail, travail.Cancel!.Token);
            }
            catch (OperationCanceledException)
            {
                erreur = "Installation interrompue.";
            }
            catch (RefusException erreurCourante)
            {
                erreur = erreurCourante.Message;
            }
            catch (Exception erreurCourante)
            {
                erreur = "L'installation a échoué. Le détail est dans le journal du serveur.";
                _journal.LogError(erreurCourante, "Installation de {Tool}", definition.Name);
            }

            lock (_verrou)
            {
                travail.Running = false;
                travail.Step = "";
                travail.Error = erreur;
            }
        });
    }

    public void Cancel(string id)
    {
        Trouver(id);
        _travail[id].Cancel?.Cancel();
    }

    public void Remove(string id)
    {
        Trouver(id);
        EmulateurInstalle? emulateur;

        lock (_verrou)
        {
            if (_travail[id].Running)
            {
                throw new RefusException("Une installation est en cours.", 409);
            }

            if (!_installes.Remove(id, out emulateur))
            {
                return;
            }

            EnregistrerIndex();

            if (id == IdentifiantsEmulateurs.Mame)
            {
                _connus = [];
            }
        }

        Deposer(ZipDe(emulateur));

        if (id == IdentifiantsEmulateurs.Mame)
        {
            Deposer(_machines);
        }
    }

    static void Deposer(string fichier)
    {
        try
        {
            File.Delete(fichier);
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            // en cours d'envoi : effacé à la prochaine installation
        }
    }

    void EnregistrerIndex()
    {
        File.WriteAllText(_index + ".tmp", JsonSerializer.Serialize(_installes));
        File.Move(_index + ".tmp", _index, true);
    }

    async Task InstallerAsync(Definition definition, Work travail, CancellationToken annulation)
    {
        void NoterEtape(string texte, long termine = 0, long total = 0)
        {
            lock (_verrou)
            {
                travail.Step = texte;
                travail.Percent = total > 0 ? (int)(termine * 100 / total) : 0;
            }
        }

        var (version, fichiersPublies) = await DerniereVersionAsync(definition, annulation);
        var principal = fichiersPublies.FirstOrDefault(fichierPublie => definition.Asset.IsMatch(fichierPublie.Name))
            ?? throw new RefusException($"La version {version} n'a pas de paquet pour Windows.");
        Asset? liste;

        if (definition.Id == IdentifiantsEmulateurs.Mame)
        {
            liste = fichiersPublies.FirstOrDefault(fichierPublie => MameList().IsMatch(fichierPublie.Name))
                ?? throw new RefusException("La liste des jeux de MAME est absente de cette version.");
        }
        else
        {
            liste = null;
        }

        if (ServiceSauvegardes.Free(_dossier) < principal.Size * 2 + Marge)
        {
            throw new RefusException("Le disque du serveur est presque plein.", 507);
        }

        string brut = Path.Combine(_dossier, $"{definition.Id}-paquet.tmp");
        string noms = Path.Combine(_dossier, $"{definition.Id}-liste.tmp");
        string index = _machines + ".tmp";

        try
        {
            await RecupererAsync(
                principal,
                brut,
                octets => NoterEtape($"Téléchargement de {definition.Name} {version}", octets, principal.Size),
                annulation
            );

            // MAME est livré dans un extracteur : son programme est à la racine.
            var executable =
                definition.Id == IdentifiantsEmulateurs.Mame ? definition.Exe : TrouverExecutable(brut, definition.Exe);
            Dictionary<string, JeuArcade>? machines = null;

            if (liste is not null)
            {
                await RecupererAsync(
                    liste,
                    noms,
                    octets => NoterEtape("Téléchargement des titres", octets, liste.Size),
                    annulation
                );

                NoterEtape("Lecture des titres");
                machines = await Task.Run(() => LireMachines(noms, annulation), annulation);
                await File.WriteAllBytesAsync(index, JsonSerializer.SerializeToUtf8Bytes(machines), annulation);
            }

            var outil = new EmulateurInstalle(
                definition.Id,
                definition.Name,
                version,
                principal.Size,
                principal.Sha,
                executable
            );

            EmulateurInstalle? ancien;

            lock (_verrou)
            {
                ancien = _installes.GetValueOrDefault(definition.Id);
                File.Move(brut, ZipDe(outil), true);

                if (machines is not null)
                {
                    File.Move(index, _machines, true);
                    _connus = machines;
                }

                _installes[definition.Id] = outil;
                EnregistrerIndex();
            }

            if (ancien is not null && ZipDe(ancien) != ZipDe(outil))
            {
                Deposer(ZipDe(ancien));
            }

            _journal.LogInformation("{Tool} {Version} installé", definition.Name, version);
        }
        finally
        {
            foreach (var fichier in new[] { brut, noms, index })
            {
                Deposer(fichier);
            }
        }
    }

    /// <summary>Télécharge un fichier et compare son empreinte à celle que GitHub publie pour lui.</summary>
    async Task RecupererAsync(
        Asset fichierPublie,
        string destination,
        Action<long> progression,
        CancellationToken annulation
    )
    {
        if (fichierPublie.Sha.Length != 64 || fichierPublie.Size is <= 0 or > MaxTelechargement)
        {
            throw new RefusException(
                $"GitHub ne donne pas d'empreinte pour {fichierPublie.Name} : installation refusée."
            );
        }

        using var empreinte = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        await using (var sortie = File.Create(destination))
        {
            await _http.ReadAsync(
                fichierPublie.Url,
                MaxTelechargement,
                async (octets, termine) =>
                {
                    await sortie.WriteAsync(octets, annulation);
                    empreinte.AppendData(octets.Span);
                    progression(termine);
                },
                annulation
            );
        }

        if (
            new FileInfo(destination).Length != fichierPublie.Size
            || Convert.ToHexStringLower(empreinte.GetHashAndReset()) != fichierPublie.Sha
        )
        {
            throw new RefusException(
                $"L'empreinte de {fichierPublie.Name} ne correspond pas : le fichier a été rejeté."
            );
        }
    }

    /// <summary>Chemin du programme dans le .zip, dont tous les chemins sont contrôlés.</summary>
    static string TrouverExecutable(string zip, string executable)
    {
        using var archive = ZipFile.OpenRead(zip);

        if (
            archive.Entries.Any(entree =>
                entree
                    .FullName
                    .TrimEnd('/')
                    .Split('/', '\\')
                    .Any(partie => partie is "" or "." or ".." || partie.Contains(':'))
            )
        )
        {
            throw new RefusException("Le paquet contient un chemin anormal : installation refusée.");
        }

        if (archive.Entries.Sum(entree => entree.Length) > MaxDecompresse)
        {
            throw new RefusException("Le paquet est anormalement gros : installation refusée.");
        }

        return archive
            .Entries.Where(entree => entree.Name.Equals(executable, StringComparison.OrdinalIgnoreCase))
            .MinBy(entree => entree.FullName.Length)
            ?.FullName
            ?? throw new RefusException($"{executable} est absent du paquet officiel.");
    }

    // ---------- jeux d'arcade ----------
    static Dictionary<string, JeuArcade> LireMachines(string zip, CancellationToken annulation)
    {
        using var archive = ZipFile.OpenRead(zip);
        var entree = archive.Entries.FirstOrDefault(entreeCourante => entreeCourante.Name.EndsWith(".xml"))
            ?? throw new RefusException("La liste des jeux de MAME est vide.");
        using var flux = entree.Open();

        // La DTD interne du fichier est ignorée : aucune entité n'est lue.
        using var lecteur = XmlReader.Create(
            flux,
            new()
            {
                DtdProcessing = DtdProcessing.Ignore,
                XmlResolver = null,
                IgnoreWhitespace = true,
                IgnoreComments = true,
            }
        );

        var tous =
            new Dictionary<
                string,
                (
                    string Title,
                    string? Year,
                    string? Maker,
                    string? RomOf,
                    bool Device,
                    bool Playable,
                    HashSet<string> Parts,
                    bool Roms
                )
            >();

        while (lecteur.Read())
        {
            if (lecteur.NodeType != XmlNodeType.Element || lecteur.Name != "machine")
            {
                continue;
            }

            annulation.ThrowIfCancellationRequested();
            var nom = lecteur.GetAttribute("name")!;

            var romParente = lecteur.GetAttribute("romof");
            var appareil = lecteur.GetAttribute("isdevice") == "yes";

            var jouable =
                lecteur.GetAttribute("runnable") != "no"
                && lecteur.GetAttribute("isbios") != "yes"
                && lecteur.GetAttribute("isdevice") != "yes";

            string titre = nom;
            string? annee = null;
            string? fabricant = null;
            var parties = new HashSet<string>();
            var roms = false;

            if (!lecteur.IsEmptyElement)
            {
                using var lecteurCourant = lecteur.ReadSubtree();
                lecteurCourant.Read();
                lecteurCourant.Read();

                while (!lecteurCourant.EOF)
                {
                    if (lecteurCourant.NodeType != XmlNodeType.Element || lecteurCourant.Depth != 1)
                    {
                        lecteurCourant.Read();
                        continue;
                    }

                    switch (lecteurCourant.Name)
                    {
                        case "description":
                            titre = lecteurCourant.ReadElementContentAsString();
                            continue;
                        case "year":
                            annee = lecteurCourant.ReadElementContentAsString();
                            continue;
                        case "manufacturer":
                            fabricant = lecteurCourant.ReadElementContentAsString();
                            continue;
                        case "rom":
                            roms = true;
                            break;
                        case "device_ref":
                            if (lecteurCourant.GetAttribute("name") is { } partie)
                            {
                                parties.Add(partie);
                            }

                            break;
                    }

                    lecteurCourant.Read();
                }
            }

            tous[nom] = (
                titre,
                annee?.Contains('?') == true ? null : annee,
                fabricant,
                romParente,
                appareil,
                jouable,
                parties,
                roms
            );
        }

        if (tous.Count == 0)
        {
            throw new RefusException("La liste des jeux de MAME est vide.");
        }

        List<string> Dependances(string nom)
        {
            var trouve = new List<string>();
            var suivant = new Queue<string>([nom]);

            while (suivant.TryDequeue(out var nomCourant))
            {
                if (!tous.TryGetValue(nomCourant, out var machine))
                {
                    continue;
                }

                foreach (var dependance in machine.Parts.Append(machine.RomOf).OfType<string>())
                {
                    if (
                        dependance == nom
                        || trouve.Contains(dependance)
                        || !tous.TryGetValue(dependance, out var machineCourante)
                        || (!machineCourante.Roms && machineCourante.Parts.Count == 0)
                    )
                    {
                        continue;
                    }

                    if (machineCourante.Roms)
                    {
                        trouve.Add(dependance);
                    }

                    if (machineCourante.Roms || machineCourante.RomOf is not null)
                    {
                        suivant.Enqueue(dependance);
                    }
                }
            }

            return trouve;
        }

        return tous.Where(machine => !machine.Value.Device)
            .ToDictionary(
                machine => machine.Key,
                machine => new JeuArcade(
                    machine.Value.Title,
                    machine.Value.Year,
                    machine.Value.Maker,
                    Dependances(machine.Key),
                    machine.Value.Playable
                )
            );
    }

    /// <summary>
    /// Jeu d'arcade d'après le nom de son fichier (« pacman.zip »), ou null si MAME n'est pas installé ou ne le connaît
    /// pas.
    /// </summary>
    public JeuArcade? Arcade(string fichier)
    {
        Dictionary<string, JeuArcade> connus;

        lock (_verrou)
        {
            if (_connus is null)
            {
                try
                {
                    if (File.Exists(_machines))
                    {
                        _connus = JsonSerializer.Deserialize<Dictionary<string, JeuArcade>>(
                            File.ReadAllBytes(_machines)
                        ) ?? [];
                    }
                    else
                    {
                        _connus = [];
                    }
                }
                catch (JsonException)
                {
                    _connus = [];
                }
            }

            connus = _connus;
        }

        return connus.GetValueOrDefault(Path.GetFileNameWithoutExtension(fichier).ToLowerInvariant());
    }
}
