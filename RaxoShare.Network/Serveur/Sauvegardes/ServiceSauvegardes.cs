using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Sauvegardes : un .zip des données du serveur, et une copie de la bibliothèque mise à jour fichier par fichier.
/// </summary>
public sealed partial class ServiceSauvegardes(
    ConfigurationServeur config,
    DepotMembres depot,
    ServiceVitrine vitrine,
    ILogger<ServiceSauvegardes> journal,
    FichierSecrets? secrets = null
) : BackgroundService
{
    // Sans mot de passe : .zip ordinaire. Avec : le même .zip, chiffré, en .raxo.
    (byte[] Key, byte[] Salt)? Verrou
    {
        get
        {
            if (
                secrets?.Read() is { } secretsCourants
                && secretsCourants.TryGetValue(FichierSecrets.BackupKey, out var cle)
                && secretsCourants.TryGetValue(FichierSecrets.BackupSalt, out var sel)
            )
            {
                return (Convert.FromBase64String(cle), Convert.FromBase64String(sel));
            }

            return null;
        }
    }

    public const string Auto = "auto";
    public const string Manual = "manuelle";
    public const string Safety = "avant-restauration";

    const string Comptes = "raxoshare.json";
    const string FichierCommunaute = "communaute.json";
    const string FichierReglages = "reglages.json";
    const string FichierVitrine = "vitrine.json";
    const string DossierContenuCourant = "contenu";

    const long Marge = 1L << 30;

    readonly DateTimeOffset _demarrage = DateTimeOffset.Now;
    readonly SemaphoreSlim _un = new(1);
    volatile string _etape = "";
    CancellationTokenSource? _arreter;

    [GeneratedRegex(@"^raxoshare-(\d{8}-\d{6})-(auto|manuelle|avant-restauration)\.(zip|raxo)$")]
    private static partial Regex FileName();

    string Dossier => config.Place(Emplacements.Backups);

    // ---------- planification ----------
    public static DateTimeOffset? Next(PlanSauvegarde plan, DateTimeOffset? dernier, DateTimeOffset demarrage)
    {
        if (!plan.Enabled)
        {
            return null;
        }

        var depart = (dernier ?? demarrage).ToLocalTime();
        var moment = new DateTimeOffset(DateTime.SpecifyKind(depart.Date.AddHours(plan.Hour), DateTimeKind.Local));

        if (dernier is null)
        {
            if (moment > depart)
            {
                return moment;
            }

            return moment.AddDays(1);
        }

        return moment.AddDays(plan.EveryDays);
    }

    DateTimeOffset? Prochaine => Next(config.Current.Backup, config.Current.LastBackup, _demarrage);

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var minuterie = new PeriodicTimer(TimeSpan.FromMinutes(1));

        try
        {
            while (await minuterie.WaitForNextTickAsync(stop))
            {
                try
                {
                    depot.Purge();

                    if (Prochaine <= DateTimeOffset.Now)
                    {
                        await Task.Run(() => Run(Auto, stop), stop);
                    }
                }
                catch (Exception erreur) when (erreur is not OperationCanceledException)
                {
                    journal.LogError(erreur, "Sauvegarde automatique");
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    // ---------- état ----------
    public EtatSauvegarde Status =>
        new(_un.CurrentCount == 0, _etape, config.Current.LastBackup, config.Current.BackupError, Prochaine);

    public InfosSauvegardes Info() =>
        new(config.Current.Backup, Status, config.CheminsHote.VersHote(Dossier), Fichiers());

    List<FichierSauvegarde> Fichiers()
    {
        try
        {
            return
            [
                .. new DirectoryInfo(Dossier)
                    .EnumerateFiles("raxoshare-*")
                    .Select(fichier => (File: fichier, Match: FileName().Match(fichier.Name)))
                    .Where(candidat => candidat.Match.Success)
                    .Select(candidat => new FichierSauvegarde(
                        candidat.File.Name,
                        candidat.Match.Groups[2].Value,
                        candidat.File.LastWriteTimeUtc,
                        candidat.File.Length,
                        candidat.File.Extension == ".raxo",
                        candidat.File.Extension == ".raxo" && !EstOuvrable(candidat.File.FullName)
                    ))
                    .OrderByDescending(sauvegarde => sauvegarde.Name),
            ];
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Vrai si le mot de passe actuel ouvre ce fichier.</summary>
    bool EstOuvrable(string fichier)
    {
        try
        {
            return Verrou is { } verrou && FichierChiffre.ReadSalt(fichier).SequenceEqual(verrou.Salt);
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Chemin d'une sauvegarde de la liste ; le nom ne peut pas désigner un autre fichier.</summary>
    public string Find(string nom)
    {
        if (
            FileName().IsMatch(nom)
            && Path.Combine(Dossier, nom) is var chemin
            && File.Exists(chemin)
        )
        {
            return chemin;
        }

        throw new RefusException("Sauvegarde inconnue.", 404);
    }

    public void Delete(string nom) => File.Delete(Find(nom));

    public void SetPlan(PlanSauvegarde plan)
    {
        if (
            plan.Hour is < 0 or > 23
            || plan.EveryDays is not (1 or 7 or 30)
            || plan.Keep is < 1 or > 100
            || plan.Content is null
            || plan.Content.Except(Emplacements.Content).Any()
        )
        {
            throw new RefusException("Réglage de sauvegarde incorrect.");
        }

        config.Update(donnees => donnees with { Backup = plan with { Content = [.. plan.Content.Distinct()] } });
    }

    // ---------- sauvegarde ----------
    /// <summary>Démarre une sauvegarde sans attendre sa fin.</summary>
    public void Start()
    {
        if (_un.CurrentCount == 0)
        {
            throw new RefusException("Une sauvegarde est déjà en cours.", 409);
        }

        _ = Task.Run(() => Run(Manual, default));
    }

    public void Cancel()
    {
        try
        {
            _arreter?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // elle vient de finir
        }
    }

    public void Run(string genre, CancellationToken arret)
    {
        if (!_un.Wait(0, CancellationToken.None))
        {
            return;
        }

        string? erreur = null;
        using var arreter = CancellationTokenSource.CreateLinkedTokenSource(arret);
        _arreter = arreter;

        try
        {
            Creer(genre);

            foreach (var id in config.Current.Backup.Content)
            {
                Copier(id, arreter.Token);
            }

            journal.LogInformation("Sauvegarde terminée dans {Folder}", Dossier);
        }
        catch (OperationCanceledException)
        {
            erreur = "Copie de la bibliothèque interrompue. Elle reprendra à la prochaine sauvegarde.";
        }
        catch (Exception erreurCourante)
        {
            erreur = erreurCourante.Message;
            journal.LogError(erreurCourante, "Sauvegarde");
        }

        config.Update(donnees => donnees with { LastBackup = DateTimeOffset.Now, BackupError = erreur });
        _arreter = null;
        _etape = "";
        _un.Release();
    }

    void Creer(string genre)
    {
        _etape = "Comptes, communauté et images";
        Directory.CreateDirectory(Dossier);

        var fichier = Path.Combine(
            Dossier,
            $"raxoshare-{DateTime.Now:yyyyMMdd-HHmmss}-{genre}.{(Verrou is null ? "zip" : "raxo")}"
        );

        var (comptes, communaute, images) = depot.Export();
        var (pages, imagesCourantes) = vitrine.Export();

        try
        {
            Stream destination;

            if (Verrou is { } verrou)
            {
                destination = FichierChiffre.Create(File.Create(fichier + ".tmp"), verrou.Key, verrou.Salt);
            }
            else
            {
                destination = File.Create(fichier + ".tmp");
            }

            using (var zip = new ZipArchive(destination, ZipArchiveMode.Create))
            {
                void Ajouter(string nom, byte[] donnees)
                {
                    using var flux = zip.CreateEntry(nom).Open();
                    flux.Write(donnees);
                }

                Ajouter(Comptes, comptes);
                Ajouter(FichierCommunaute, communaute);
                Ajouter(FichierReglages, JsonSerializer.SerializeToUtf8Bytes(config.Current));
                Ajouter(FichierVitrine, pages);

                foreach (
                    var (image, dossier) in images
                        .Select(imageCourante => (i: imageCourante, "media/"))
                        .Concat(imagesCourantes.Select(imageCourante => (i: imageCourante, "vitrine/")))
                )
                {
                    try
                    {
                        zip.CreateEntryFromFile(
                            image,
                            dossier + Path.GetFileName(image),
                            CompressionLevel.NoCompression
                        );
                    }
                    catch (FileNotFoundException)
                    {
                        // retirée pendant la sauvegarde
                    }
                }
            }

            File.Move(fichier + ".tmp", fichier, true);
        }
        finally
        {
            File.Delete(fichier + ".tmp");
        }

        // Seules les sauvegardes automatiques laissent leur place aux plus récentes.
        if (genre == Auto)
        {
            foreach (
                var ancien in Fichiers().Where(sauvegarde => sauvegarde.Kind == Auto).Skip(config.Current.Backup.Keep)
            )
            {
                File.Delete(Path.Combine(Dossier, ancien.Name));
            }
        }
    }

    /// <summary>
    /// Recopie les fichiers nouveaux ou modifiés. Rien n'est supprimé de la copie, même si l'original disparaît.
    /// </summary>
    void Copier(string id, CancellationToken annulation)
    {
        var depart = config.Place(id);

        if (depart == "" || config.EstFacultatifEtAbsent(id))
        {
            return;
        }

        // Fiches : seulement les données de LaunchBox, pas le programme ni ses images.
        if (id == Emplacements.LaunchBox)
        {
            depart = Path.Combine(depart, "Data");
        }

        if (!Directory.Exists(depart))
        {
            throw new RefusException($"Dossier introuvable : {config.CheminsHote.VersHote(depart)}");
        }

        var destination = Path.Combine(Dossier, DossierContenuCourant, id);

        if (ConfigurationServeur.Under(depart, destination) is not null)
        {
            throw new RefusException("Le dossier de sauvegarde est dans la bibliothèque : choisissez-en un autre.");
        }

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };

        var echec = 0;

        foreach (var fichier in new DirectoryInfo(depart).EnumerateFiles("*", options))
        {
            annulation.ThrowIfCancellationRequested();
            var sortie = new FileInfo(Path.Combine(destination, Path.GetRelativePath(depart, fichier.FullName)));

            if (
                sortie.Exists
                && sortie.Length == fichier.Length
                && (sortie.LastWriteTimeUtc - fichier.LastWriteTimeUtc).Duration() < TimeSpan.FromSeconds(3)
            )
            {
                continue;
            }

            Directory.CreateDirectory(sortie.DirectoryName!);

            if (Free(sortie.DirectoryName!) < fichier.Length + Marge)
            {
                throw new RefusException(
                    "Le disque de sauvegarde est plein : la copie de la bibliothèque est incomplète."
                );
            }

            _etape = "Copie de " + fichier.Name;
            var partie = sortie.FullName + ".raxotmp";

            try
            {
                using (
                    var entree = new FileStream(fichier.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                )
                {
                    using (var sortieCourante = File.Create(partie))
                    {
                        var tampon = new byte[1 << 20];

                        for (int lus; (lus = entree.Read(tampon)) > 0; )
                        {
                            annulation.ThrowIfCancellationRequested();
                            sortieCourante.Write(tampon, 0, lus);
                        }
                    }
                }

                File.SetLastWriteTimeUtc(partie, fichier.LastWriteTimeUtc);
                File.Move(partie, sortie.FullName, true);
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
            {
                echec++;
            } // fichier ouvert par un jeu, par exemple
            finally
            {
                File.Delete(partie);
            }
        }

        if (echec > 0)
        {
            throw new RefusException(
                $"{echec} fichier(s) n'ont pas pu être copiés. Ils le seront à la prochaine sauvegarde."
            );
        }
    }

    public static long Free(string dossier)
    {
        try
        {
            return new DriveInfo(OperatingSystem.IsWindows() ? Path.GetPathRoot(dossier)! : dossier).AvailableFreeSpace;
        }
        catch (Exception erreur) when (erreur is IOException or ArgumentException)
        {
            return long.MaxValue;
        } // partage réseau
    }

    // ---------- restauration ----------
    /// <summary>
    /// Ouvre une sauvegarde, en la déchiffrant d'abord dans un fichier temporaire effacé à la fermeture.
    /// </summary>
    Stream Deverrouiller(string fichier, string? motDePasse)
    {
        if (!fichier.EndsWith(".raxo"))
        {
            return File.OpenRead(fichier);
        }

        byte[] cle;

        if (EstOuvrable(fichier))
        {
            cle = Verrou!.Value.Key;
        }
        else if (string.IsNullOrEmpty(motDePasse))
        {
            throw new RefusException(
                "Cette sauvegarde est chiffrée. Entrez le mot de passe utilisé quand elle a été faite."
            );
        }
        else
        {
            cle = FichierChiffre.Derive(motDePasse, FichierChiffre.ReadSalt(fichier));
        }

        var clair = new FileStream(
            Path.Combine(Path.GetDirectoryName(fichier)!, $".raxo-{Guid.NewGuid():n}"),
            FileMode.CreateNew,
            FileAccess.ReadWrite,
            FileShare.None,
            1 << 16,
            FileOptions.DeleteOnClose
        );

        try
        {
            FichierChiffre.Open(fichier, cle, clair);
            clair.Position = 0;
            return clair;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            clair.Dispose();
            throw new RefusException("Mot de passe incorrect, ou sauvegarde abîmée.");
        }
        catch
        {
            clair.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Revient à une sauvegarde, après en avoir fait une de l'état actuel. Les emplacements et le réseau de ce PC ne
    /// changent pas.
    /// </summary>
    public void Restore(string nom, string? motDePasse = null, Action? pret = null)
    {
        var fichier = Find(nom);

        if (!_un.Wait(0))
        {
            throw new RefusException("Une sauvegarde est en cours. Attendez sa fin.", 409);
        }

        try
        {
            using var zip = new ZipArchive(Deverrouiller(fichier, motDePasse), ZipArchiveMode.Read);

            byte[]? Lire(string entree)
            {
                if (zip.GetEntry(entree) is not { } entreeCourante)
                {
                    return null;
                }

                using var flux = entreeCourante.Open();
                var memoire = new MemoryStream();
                flux.CopyTo(memoire);
                return memoire.ToArray();
            }

            var comptes = Lire(Comptes) ?? throw new RefusException("Cette sauvegarde est incomplète.");
            Creer(Safety);
            pret?.Invoke();
            depot.Import(comptes, Lire(FichierCommunaute), nomCourant => Lire("media/" + nomCourant));

            if (Lire(FichierVitrine) is { } pages)
            {
                vitrine.Import(pages, nomCourant => Lire("vitrine/" + nomCourant)); // absente des sauvegardes 0.9 et antérieures
            }

            if (
                Lire(FichierReglages) is { } json
                && JsonSerializer.Deserialize<DonneesConfiguration>(json) is { } ancien
            )
            {
                config.Update(donnees =>
                    ancien with
                    {
                        Places = donnees.Places,
                        Shares = donnees.Shares.Count > 0 ? donnees.Shares : ancien.Shares,
                        Network = donnees.Network,
                        NetworkBase = donnees.NetworkBase,
                        Domain = donnees.Domain,
                        Access = donnees.Access,
                        LastBackup = donnees.LastBackup,
                        BackupError = donnees.BackupError,
                    }
                );
            }
        }
        catch (Exception erreur) when (erreur is InvalidDataException or JsonException)
        {
            throw new RefusException("Cette sauvegarde est illisible.");
        }
        finally
        {
            _etape = "";
            _un.Release();
        }
    }
}
