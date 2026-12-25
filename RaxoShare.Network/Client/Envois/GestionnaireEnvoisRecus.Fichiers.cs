using System.Security.Cryptography;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>
/// Fichiers des envois. Chaque envoi a son propre dossier : il ne touche jamais à ce qui se trouvait déjà sur le PC.
/// </summary>
public sealed partial class GestionnaireEnvoisRecus
{
    const string SuffixePartiel = ".raxopart";
    const string SuffixeCopie = ".raxo-avant";
    const string DossierLogiciels = "Logiciels";
    const int TelechargementsSimultanes = 4;

    /// <summary>Un transfert sans aucune donnée pendant ce temps est considéré comme coupé.</summary>
    static readonly TimeSpan DelaiSansDonnees = TimeSpan.FromSeconds(30);

    async Task PoserFichiersAsync(EnvoiLocal envoi, EnvoiRecu recu, CancellationToken annulation)
    {
        var connus = EmpreintesConnues(envoi);
        var aRecevoir = new List<FichierEnvoi>();
        long besoin;
        long libre;

        if (envoi.Folder is null)
        {
            envoi.Folder = ChoisirDossier(recu);
        }

        VerifierDisque(envoi.Folder);
        Directory.CreateDirectory(envoi.Folder);

        // Noté avant d'écrire : après une coupure, ces fichiers ne passeront pas pour ceux de l'utilisateur.
        envoi.Partial = envoi.Partial.Concat(recu.Files).Distinct().ToList();
        Enregistrer();

        foreach (var fichier in recu.Files)
        {
            annulation.ThrowIfCancellationRequested();

            if (EstAPoser(envoi.Folder, fichier, connus, recu.Replace))
            {
                aRecevoir.Add(fichier);
            }
        }

        besoin = aRecevoir.Sum(fichier => fichier.Size);
        libre = RepertoiresLocaux.Space(envoi.Folder).Free;

        if (besoin > libre)
        {
            throw new IOException(
                $"Espace disque insuffisant : {besoin / 1e9:0.0} Go nécessaires, {libre / 1e9:0.0} Go libres."
            );
        }

        Interlocked.Exchange(ref _total, besoin);

        await Parallel.ForEachAsync(
            aRecevoir,
            new ParallelOptions { MaxDegreeOfParallelism = TelechargementsSimultanes, CancellationToken = annulation },
            async (fichier, jeton) => await PoserAsync(envoi, fichier, connus, jeton)
        );

        EffacerAnciens(envoi, recu, connus);
        envoi.Files = recu.Files;
        envoi.Partial = [];
        envoi.Program = recu.Program;
    }

    /// <summary>Empreintes de tout ce que cet envoi a posé ici, par chemin : le reste appartient à l'utilisateur.</summary>
    static Dictionary<string, HashSet<string>> EmpreintesConnues(EnvoiLocal envoi)
    {
        var connus = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var fichier in envoi.Files.Concat(envoi.Partial))
        {
            if (!connus.TryGetValue(fichier.Path, out var empreintes))
            {
                empreintes = [];
                connus[fichier.Path] = empreintes;
            }

            empreintes.Add(fichier.Sha256);
        }

        return connus;
    }

    string ChoisirDossier(EnvoiRecu recu)
    {
        var destination = recu.Destination;
        string parent;
        string nom;
        string dossier;

        if (!DestinationsEnvoi.All.Contains(destination))
        {
            destination = DestinationsEnvoi.Documents;
        }

        if (recu.Kind == TypesEnvoi.Software)
        {
            parent = Path.Combine(_jeux.Folders.For(RepertoiresLocaux.Games), DossierLogiciels);
        }
        else
        {
            parent = _jeux.Folders.For(destination);
        }

        nom = CheminsEnvoi.FolderName(recu.Title);
        dossier = Path.Combine(parent, nom);

        for (var numero = 2; Path.Exists(dossier); numero++)
        {
            dossier = Path.Combine(parent, $"{nom} ({numero})");
        }

        return dossier;
    }

    static void VerifierDisque(string dossier)
    {
        if (!Directory.Exists(Path.GetPathRoot(dossier)))
        {
            throw new IOException($"« {dossier} » est inaccessible. Vérifiez que le disque est branché.");
        }
    }

    static string CheminLocal(string dossier, string relatif)
    {
        if (!CheminsEnvoi.IsValid(relatif))
        {
            throw new InvalidDataException($"Chemin refusé : {relatif}");
        }

        return GestionnaireJeux.SafePath(dossier, relatif);
    }

    static bool EstAPoser(
        string dossier,
        FichierEnvoi fichier,
        Dictionary<string, HashSet<string>> connus,
        bool remplacer
    )
    {
        var chemin = CheminLocal(dossier, fichier.Path);
        string actuelle;

        if (!File.Exists(chemin))
        {
            return true;
        }

        actuelle = Empreinte(chemin);

        if (actuelle == fichier.Sha256)
        {
            return false;
        }

        return remplacer || VientDuServeur(fichier.Path, actuelle, connus);
    }

    static bool VientDuServeur(string chemin, string empreinte, Dictionary<string, HashSet<string>> connus)
    {
        return connus.TryGetValue(chemin, out var empreintes) && empreintes.Contains(empreinte);
    }

    static string Empreinte(string fichier)
    {
        using var contenu = new FileStream(fichier, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Convert.ToHexStringLower(SHA256.HashData(contenu));
    }

    async Task PoserAsync(
        EnvoiLocal envoi,
        FichierEnvoi fichier,
        Dictionary<string, HashSet<string>> connus,
        CancellationToken annulation
    )
    {
        var destination = CheminLocal(envoi.Folder!, fichier.Path);
        var partie = CheminPartiel(destination, fichier.Sha256);

        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        await TelechargerAsync(envoi.Id, fichier, partie, annulation);

        if (Empreinte(partie) != fichier.Sha256)
        {
            File.Delete(partie);
            throw new IOException($"{fichier.Path} a été abîmé pendant le transfert.");
        }

        try
        {
            if (File.Exists(destination) && !VientDuServeur(fichier.Path, Empreinte(destination), connus))
            {
                File.Copy(destination, destination + SuffixeCopie, true);
            }

            File.Move(partie, destination, true);
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"{fichier.Path} est utilisé ou protégé. Fermez le logiciel, puis réessayez.");
        }
    }

    /// <summary>L'empreinte fait partie du nom : le reste d'une autre version n'est jamais complété.</summary>
    static string CheminPartiel(string destination, string empreinte)
    {
        return $"{destination}.{empreinte[..8]}{SuffixePartiel}";
    }

    async Task TelechargerAsync(string id, FichierEnvoi fichier, string partie, CancellationToken annulation)
    {
        var tampon = new byte[1 << 17];
        long decalage = 0;
        int lus;

        if (File.Exists(partie))
        {
            decalage = new FileInfo(partie).Length;
        }

        if (decalage >= fichier.Size)
        {
            decalage = 0;
        }

        var (reponse, repris) = await _serveur.OpenDeploymentFileAsync(id, fichier.Sha256, decalage, annulation);

        using (reponse)
        {
            var mode = FileMode.Create;

            if (repris)
            {
                mode = FileMode.Append;
                Interlocked.Add(ref _recus, decalage);
            }

            await using var entree = await reponse.Content.ReadAsStreamAsync(annulation);
            await using var sortie = new FileStream(partie, mode, FileAccess.Write, FileShare.None, 1);

            while ((lus = await LireAsync(entree, tampon, annulation)) > 0)
            {
                await sortie.WriteAsync(tampon.AsMemory(0, lus), annulation);
                Interlocked.Add(ref _recus, lus);
            }
        }
    }

    static async Task<int> LireAsync(Stream entree, byte[] tampon, CancellationToken annulation)
    {
        using var attente = CancellationTokenSource.CreateLinkedTokenSource(annulation);
        attente.CancelAfter(DelaiSansDonnees);

        try
        {
            return await entree.ReadAsync(tampon, attente.Token);
        }
        catch (OperationCanceledException) when (!annulation.IsCancellationRequested)
        {
            throw new HttpRequestException("Le transfert ne progresse plus.");
        }
    }

    /// <summary>Efface ce que la nouvelle version ne contient plus, sauf si l'utilisateur l'a modifié.</summary>
    static void EffacerAnciens(EnvoiLocal envoi, EnvoiRecu recu, Dictionary<string, HashSet<string>> connus)
    {
        var actuels = recu.Files.Select(fichier => fichier.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var chemin in connus.Keys)
        {
            if (!actuels.Contains(chemin))
            {
                EffacerSiIntact(envoi.Folder!, chemin, connus);
            }
        }
    }

    static void EffacerSiIntact(string dossier, string relatif, Dictionary<string, HashSet<string>> connus)
    {
        var chemin = CheminLocal(dossier, relatif);

        // Son dossier a pu être effacé à la main.
        if (!Directory.Exists(Path.GetDirectoryName(chemin)))
        {
            return;
        }

        foreach (var empreinte in connus[relatif])
        {
            File.Delete(CheminPartiel(chemin, empreinte));
        }

        if (File.Exists(chemin) && VientDuServeur(relatif, Empreinte(chemin), connus))
        {
            File.Delete(chemin);
        }

        EffacerDossiersVides(Path.GetDirectoryName(chemin)!, dossier);
    }

    /// <summary>Remonte les dossiers devenus vides, sans dépasser celui de l'envoi.</summary>
    static void EffacerDossiersVides(string depart, string sommet)
    {
        var dossier = depart;

        while (
            dossier.Length > sommet.Length
            && Directory.Exists(dossier)
            && !Directory.EnumerateFileSystemEntries(dossier).Any()
        )
        {
            Directory.Delete(dossier);
            dossier = Path.GetDirectoryName(dossier)!;
        }
    }

    static int RetirerFichiers(EnvoiLocal envoi)
    {
        var dossier = envoi.Folder!;
        var connus = EmpreintesConnues(envoi);
        int gardes;

        VerifierDisque(dossier);

        if (!Directory.Exists(dossier))
        {
            return 0;
        }

        foreach (var chemin in connus.Keys)
        {
            EffacerSiIntact(dossier, chemin, connus);
        }

        gardes = Directory.EnumerateFiles(dossier, "*", SearchOption.AllDirectories).Count();

        if (gardes == 0)
        {
            Directory.Delete(dossier, true);
        }

        return gardes;
    }
}
