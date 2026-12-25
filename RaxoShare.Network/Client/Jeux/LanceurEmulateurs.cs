using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>
/// Copie et lance les jeux DOS et d'arcade des répertoires, avec l'émulateur installé par le serveur.
/// </summary>
public sealed partial class LanceurEmulateurs
{
    readonly ConnexionServeur _serveur;

    readonly string _racine;
    readonly string _fichier;

    readonly Lock _verrou = new();
    readonly Dictionary<string, JeuRepertoireLocal> _jeux;

    public LanceurEmulateurs(ConnexionServeur serveur, string racine)
    {
        _serveur = serveur;
        _racine = Path.GetFullPath(racine);
        _fichier = Path.Combine(_racine, "repertoires.json");

        try
        {
            if (File.Exists(_fichier))
            {
                _jeux = JsonSerializer.Deserialize<Dictionary<string, JeuRepertoireLocal>>(File.ReadAllText(_fichier))
                    ?? [];
            }
            else
            {
                _jeux = [];
            }
        }
        catch (JsonException)
        {
            _jeux = [];
        }
    }

    void Enregistrer()
    {
        File.WriteAllText(_fichier + ".tmp", JsonSerializer.Serialize(_jeux));
        File.Move(_fichier + ".tmp", _fichier, true);
    }

    [GeneratedRegex(@"^[\w-]{1,40}$")]
    private static partial Regex Id();

    [GeneratedRegex(@"^[\w.-]{1,40}$")]
    private static partial Regex VersionName();

    /// <summary>Nom court de DOS, sans caractère que sa ligne de commande interpréterait.</summary>
    [GeneratedRegex(@"^[A-Za-z0-9_~!@#-]{1,8}(\.[A-Za-z0-9]{1,3})?$")]
    private static partial Regex DosName();

    [GeneratedRegex(@"^[a-z0-9_]{1,40}$")]
    private static partial Regex RomName();

    public static string Key(string partage, string chemin) => $"share:{partage}/{chemin}";

    public JeuRepertoireLocal? Local(string cle)
    {
        lock (_verrou)
        {
            return _jeux.GetValueOrDefault(cle);
        }
    }

    string DossierDuPartage(string partage)
    {
        if (Id().IsMatch(partage))
        {
            return Path.Combine(_racine, "Repertoires", partage);
        }

        throw new InvalidDataException("Répertoire refusé.");
    }

    string DossierEmulateur(EmulateurInstalle emulateur)
    {
        if (
            IdentifiantsEmulateurs.All.Contains(emulateur.Id)
            && VersionName().IsMatch(emulateur.Version)
            && !emulateur.Version.Contains("..")
        )
        {
            return Path.Combine(_racine, "Outils", emulateur.Id, emulateur.Version);
        }

        throw new InvalidDataException("Émulateur refusé.");
    }

    string Exe(EmulateurInstalle emulateur) => GestionnaireJeux.SafePath(DossierEmulateur(emulateur), emulateur.Exe);

    /// <summary>Dossier du jeu DOS : le sien, ou celui où son .zip a été ouvert.</summary>
    string DossierDuJeu(JeuRepertoireLocal jeu)
    {
        var chemin = GestionnaireJeux.SafePath(DossierDuPartage(jeu.Share), jeu.Path);

        if (Path.GetExtension(chemin).Equals(".zip", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(chemin))
        {
            return Path.ChangeExtension(chemin, null) + " (jeu)";
        }

        if (Directory.Exists(chemin))
        {
            return chemin;
        }

        return Path.GetDirectoryName(chemin)!;
    }

    // ---------- copie ----------
    public async Task<JeuRepertoireLocal> InstallAsync(
        string partage,
        string chemin,
        IProgress<EtapeCopie> progression,
        CancellationToken annulation
    )
    {
        var plan = await _serveur.PlayPlanAsync(partage, chemin, annulation);
        await InstallerEmulateurAsync(plan.Tool, progression, annulation);
        var dossier = DossierDuPartage(partage);
        var arcade = plan.Tool.Id == IdentifiantsEmulateurs.Mame;

        var aFaire = plan
            .Files.Where(fichier =>
            {
                var local = new FileInfo(GestionnaireJeux.SafePath(dossier, fichier.Path));

                // Un jeu DOS écrit ses sauvegardes dans son propre dossier : ce qui est déjà là n'est jamais remplacé.
                return !local.Exists
                    || arcade
                        && (
                            local.Length != fichier.Size
                            || Math.Abs(
                                new DateTimeOffset(local.LastWriteTimeUtc).ToUnixTimeMilliseconds() - fichier.Mtime
                            ) > 2000
                        );
            })
            .ToList();

        long termine = 0;
        long total = aFaire.Sum(fichier => fichier.Size);
        VerifierPlace(total);

        foreach (var fichierCourant in aFaire)
        {
            var destination = GestionnaireJeux.SafePath(dossier, fichierCourant.Path);

            await TelechargerAsync(
                ConnexionServeur.ShareFileAddress(partage, fichierCourant.Path),
                destination,
                fichierCourant.Size,
                octets => progression.Report(new("Copie du jeu", termine + octets, total)),
                null,
                annulation
            );

            File.SetLastWriteTimeUtc(
                destination,
                DateTimeOffset.FromUnixTimeMilliseconds(fichierCourant.Mtime).UtcDateTime
            );

            termine += fichierCourant.Size;
        }

        var jeu = new JeuRepertoireLocal(partage, chemin, plan, Local(Key(partage, chemin))?.Program);

        if (
            !arcade
            && Path.GetExtension(chemin).Equals(".zip", StringComparison.OrdinalIgnoreCase)
            && DossierDuJeu(jeu) is var ouvrir
            && !Directory.Exists(ouvrir)
        )
        {
            progression.Report(new("Ouverture de l'archive", 0, 0));
            await Task.Run(() => Decompresser(GestionnaireJeux.SafePath(dossier, chemin), ouvrir), annulation);
        }

        if (
            !arcade
            && (jeu.Program is null || !Programs(jeu).Contains(jeu.Program))
        )
        {
            jeu = jeu with { Program = Programs(jeu).FirstOrDefault() };
        }

        lock (_verrou)
        {
            _jeux[Key(partage, chemin)] = jeu;
            Enregistrer();
        }

        return jeu;
    }

    async Task InstallerEmulateurAsync(
        EmulateurInstalle emulateur,
        IProgress<EtapeCopie> progression,
        CancellationToken annulation
    )
    {
        if (File.Exists(Exe(emulateur)))
        {
            return;
        }

        VerifierPlace(emulateur.Size * 5);
        var dossier = DossierEmulateur(emulateur);
        var zip = dossier + (emulateur.Id == IdentifiantsEmulateurs.Mame ? ".exe" : ".zip");

        try
        {
            await TelechargerAsync(
                ConnexionServeur.ToolAddress(emulateur.Id),
                zip,
                emulateur.Size,
                octets => progression.Report(new($"Copie de {emulateur.Name}", octets, emulateur.Size)),
                emulateur.Sha256,
                annulation
            );

            progression.Report(new($"Préparation de {emulateur.Name}", 0, 0));

            if (emulateur.Id == IdentifiantsEmulateurs.Mame)
            {
                await ExtraireAsync(zip, dossier, annulation);
            }
            else
            {
                await Task.Run(() => Decompresser(zip, dossier), annulation);
            }
        }
        finally
        {
            File.Delete(zip);
        }

        if (!File.Exists(Exe(emulateur)))
        {
            throw new InvalidDataException("L'émulateur reçu est incomplet.");
        }

        // Les versions précédentes ne servent plus.
        foreach (
            var ancien in Directory
                .EnumerateDirectories(Path.GetDirectoryName(dossier)!)
                .Where(dossierCourant =>
                    dossierCourant != dossier && !Path.GetFileName(dossierCourant).Equals("donnees")
                )
        )
        {
            try
            {
                Directory.Delete(ancien, true);
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
            {
                // encore ouverte
            }
        }
    }

    /// <summary>
    /// MAME est livré dans un extracteur 7-Zip. Son empreinte vient d'être contrôlée : c'est bien le fichier publié par
    /// MAMEdev.
    /// </summary>
    static async Task ExtraireAsync(string paquet, string destination, CancellationToken annulation)
    {
        var temporaire = destination + ".tmp";

        if (Directory.Exists(temporaire))
        {
            Directory.Delete(temporaire, true);
        }

        using (
            var processus = Process.Start(
                new ProcessStartInfo(paquet, $"-y \"-o{temporaire}\"")
                {
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(paquet),
                }
            ) ?? throw new InvalidOperationException("Le paquet de MAME ne s'ouvre pas.")
        )
        {
            try
            {
                await processus.WaitForExitAsync(annulation);
            }
            catch (OperationCanceledException)
            {
                processus.Kill();
                throw;
            }

            if (processus.ExitCode != 0)
            {
                throw new InvalidDataException($"Le paquet de MAME ne s'est pas ouvert (code {processus.ExitCode}).");
            }
        }

        Directory.Move(temporaire, destination);
    }

    static void Decompresser(string zip, string destination)
    {
        var temporaire = destination + ".tmp";

        if (Directory.Exists(temporaire))
        {
            Directory.Delete(temporaire, true);
        }

        ZipFile.ExtractToDirectory(zip, temporaire); // refuse de lui-même les chemins qui sortent du dossier
        Directory.Move(temporaire, destination);
    }

    void VerifierPlace(long besoin)
    {
        var libre = new DriveInfo(Path.GetPathRoot(_racine)!).AvailableFreeSpace;

        if (besoin > libre)
        {
            throw new IOException(
                $"Espace disque insuffisant : {besoin / 1e9:0.0} Go nécessaires, {libre / 1e9:0.0} Go libres."
            );
        }
    }

    async Task TelechargerAsync(
        string adresse,
        string destination,
        long taille,
        Action<long> progression,
        string? empreinteSha,
        CancellationToken annulation
    )
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var partie = destination + ".raxopart";

        try
        {
            var (reponse, _) = await _serveur.OpenAsync(adresse, 0, annulation);
            using var empreinte = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            using (reponse)
            {
                await using (var entree = await reponse.Content.ReadAsStreamAsync(annulation))
                {
                    await using (var sortie = File.Create(partie))
                    {
                        var tampon = new byte[1 << 17];
                        long termine = 0;

                        for (int lus; (lus = await entree.ReadAsync(tampon, annulation)) > 0; )
                        {
                            await sortie.WriteAsync(tampon.AsMemory(0, lus), annulation);
                            empreinte.AppendData(tampon, 0, lus);
                            progression(termine += lus);
                        }

                        if (termine != taille)
                        {
                            throw new HttpRequestException("Transfert incomplet.");
                        }
                    }
                }
            }

            if (empreinteSha is not null && Convert.ToHexStringLower(empreinte.GetHashAndReset()) != empreinteSha)
            {
                throw new InvalidDataException("Le fichier reçu ne correspond pas à celui du serveur.");
            }

            File.Move(partie, destination, true);
        }
        finally
        {
            File.Delete(partie);
        }
    }

    // ---------- lancement ----------
    /// <summary>Programmes DOS du jeu, le plus probable en premier. Les programmes Windows sont écartés.</summary>
    public List<string> Programs(JeuRepertoireLocal jeu)
    {
        var dossier = DossierDuJeu(jeu);

        if (!Directory.Exists(dossier))
        {
            return [];
        }

        if (Path.GetExtension(jeu.Path).ToLowerInvariant() is ".exe" or ".com" or ".bat")
        {
            return DosName().IsMatch(Path.GetFileName(jeu.Path)) ? [Path.GetFileName(jeu.Path)] : [];
        }

        var titre = string.Concat(jeu.Plan.Title.Where(char.IsLetterOrDigit)).ToLowerInvariant();

        return
        [
            .. new DirectoryInfo(dossier)
                .EnumerateFiles(
                    "*",
                    new EnumerationOptions
                    {
                        RecurseSubdirectories = true,
                        MaxRecursionDepth = 3,
                        IgnoreInaccessible = true,
                        AttributesToSkip = FileAttributes.ReparsePoint,
                    }
                )
                .Where(fichier =>
                    fichier.Extension.ToLowerInvariant() is ".exe" or ".com" or ".bat"
                    && DosName().IsMatch(fichier.Name)
                    && !EstPourWindows(fichier)
                )
                .Take(300)
                .Select(fichier =>
                    (
                        Path: Path.GetRelativePath(dossier, fichier.FullName).Replace('\\', '/'),
                        Stem: Path.GetFileNameWithoutExtension(fichier.Name).ToLowerInvariant()
                    )
                )
                .OrderBy(programme => Tool().IsMatch(programme.Stem))
                .ThenBy(programme => programme.Path.Count(caractere => caractere == '/'))
                .ThenBy(programme => !titre.StartsWith(programme.Stem))
                .ThenBy(programme => !programme.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                .ThenBy(programme => programme.Path)
                .Select(programme => programme.Path),
        ];
    }

    [GeneratedRegex(
        @"setup|install|config|uninst|dos4gw|dos32a|readme|register|order|help|patch|sound|cwsdpmi|^set|unzip|^go32"
    )]
    private static partial Regex Tool();

    static bool EstPourWindows(FileInfo fichier)
    {
        if (!fichier.Extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            using var flux = fichier.OpenRead();
            Span<byte> entete = stackalloc byte[64];
            Span<byte> signature = stackalloc byte[2];

            if (
                flux.ReadAtLeast(entete, 64, false) < 64
                || entete[0] != 'M'
                || entete[1] != 'Z'
            )
            {
                return false;
            }

            var position = BitConverter.ToInt32(entete[60..]);

            if (position < 64 || position > flux.Length - 2)
            {
                return false;
            }

            flux.Position = position;
            return flux.Read(signature) == 2
                && (signature[0], signature[1]) is ((byte)'P', (byte)'E') or ((byte)'N', (byte)'E');
        }
        catch (IOException)
        {
            return false;
        }
    }

    public void Choose(string cle, string programme)
    {
        lock (_verrou)
        {
            if (_jeux.TryGetValue(cle, out var jeu))
            {
                _jeux[cle] = jeu with { Program = programme };
                Enregistrer();
            }
        }
    }

    public ProcessStartInfo Prepare(string cle)
    {
        var jeu = Local(cle) ?? throw new InvalidOperationException("Ce jeu n'est pas copié sur ce PC.");
        var executable = Exe(jeu.Plan.Tool);

        if (!File.Exists(executable))
        {
            throw new FileNotFoundException("L'émulateur est introuvable. Copiez de nouveau le jeu.");
        }

        var infos = new ProcessStartInfo(executable)
        {
            WorkingDirectory = Path.GetDirectoryName(executable),
            UseShellExecute = false,
        };

        if (jeu.Plan.Tool.Id == IdentifiantsEmulateurs.Mame)
        {
            if (!RomName().IsMatch(jeu.Plan.Rom))
            {
                throw new InvalidDataException("Nom de jeu refusé.");
            }

            // Réglages et sauvegardes à part : ils survivent aux nouvelles versions de MAME.
            var donnees = Path.Combine(_racine, "Outils", IdentifiantsEmulateurs.Mame, "donnees");

            string[] args =
            [
                jeu.Plan.Rom,
                "-rompath",
                Path.GetDirectoryName(GestionnaireJeux.SafePath(DossierDuPartage(jeu.Share), jeu.Path))!,
                "-skip_gameinfo",
            ];

            foreach (var argument in args)
            {
                infos.ArgumentList.Add(argument);
            }

            foreach (var genre in new[] { "cfg", "nvram", "state", "input", "diff", "snapshot" })
            {
                infos.ArgumentList.Add($"-{genre}_directory");
                infos.ArgumentList.Add(Path.Combine(donnees, genre));
            }

            return infos;
        }

        string programme;

        if (jeu.Program is { } programmeCourant && Programs(jeu).Contains(programmeCourant))
        {
            programme = programmeCourant;
        }
        else
        {
            throw new InvalidOperationException(
                "Aucun programme DOS n'a été trouvé dans ce jeu. S'il est prévu pour Windows, DOSBox ne peut pas le lancer."
            );
        }

        var dossier = DossierDuJeu(jeu);
        var parties = programme.Split('/');

        // Un sous-dossier au nom trop long pour DOS devient lui-même le lecteur C.
        if (!parties[..^1].All(valeur => DosName().IsMatch(valeur)))
        {
            dossier = GestionnaireJeux.SafePath(dossier, string.Join('/', parties[..^1]));
            parties = parties[^1..];
        }

        List<string> commandes = [$"mount c \"{dossier}\"", "config -securemode", "c:"];
        // Après « config -securemode », le jeu ne peut plus atteindre aucun autre dossier de ce PC. Les dosbox.conf
        // fournis avec le jeu sont ignorés pour la même raison.
        commandes.AddRange(parties[..^1].Select(valeur => "cd " + valeur));
        commandes.Add((parties[^1].EndsWith(".bat", StringComparison.OrdinalIgnoreCase) ? "call " : "") + parties[^1]);

        foreach (var argumentCourant in new[] { "--noprimaryconf", "--nolocalconf", "--fullscreen", "--exit" })
        {
            infos.ArgumentList.Add(argumentCourant);
        }

        foreach (var commande in commandes)
        {
            infos.ArgumentList.Add("-c");
            infos.ArgumentList.Add(commande);
        }

        return infos;
    }

    /// <summary>Retire un jeu de ce PC, avec ses sauvegardes. Les fichiers utiles à un autre jeu restent.</summary>
    public void Remove(string cle)
    {
        lock (_verrou)
        {
            if (!_jeux.Remove(cle, out var jeu))
            {
                return;
            }

            var dossier = DossierDuPartage(jeu.Share);

            var gardes = _jeux
                .Values
                .Where(jeuCourant => jeuCourant.Share == jeu.Share)
                .SelectMany(jeuCourant => jeuCourant.Plan.Files)
                .Select(fichier => fichier.Path)
                .ToHashSet();

            foreach (var fichierCourant in jeu.Plan.Files.Where(fichier => !gardes.Contains(fichier.Path)))
            {
                if (GestionnaireJeux.SafePath(dossier, fichierCourant.Path) is var fichier && File.Exists(fichier))
                {
                    File.Delete(fichier);
                }
            }

            var propre = GestionnaireJeux.SafePath(dossier, jeu.Path);

            if (jeu.Plan.Tool.Id == IdentifiantsEmulateurs.DosBox)
            {
                string[] dossiers = [propre, Path.ChangeExtension(propre, null) + " (jeu)"];

                foreach (var dossierCourant in dossiers.Where(Directory.Exists))
                {
                    Directory.Delete(dossierCourant, true);
                }
            }

            Enregistrer();
        }
    }
}
