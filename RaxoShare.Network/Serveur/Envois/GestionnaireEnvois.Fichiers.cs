using System.Collections.Concurrent;
using System.IO.Compression;
using System.Security.Cryptography;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Fichiers des envois : réception, décompression et rangement.</summary>
public sealed partial class GestionnaireEnvois
{
    const string SuffixePartiel = ".part";
    const int MaxFichiers = 20_000;
    const int MaxCheminAffiche = 120;
    const long Marge = 1L << 30;
    const long PasControle = 256L << 20;

    /// <summary>Un dossier envoyé contient des milliers de fichiers : la fiche n'est pas réécrite à chacun.</summary>
    static readonly TimeSpan DelaiEcriture = TimeSpan.FromSeconds(2);

    readonly Dictionary<string, DateTime> _ecritures = [];

    /// <summary>Nombre de fichiers en cours de réception, par envoi : il ne peut pas partir incomplet.</summary>
    readonly ConcurrentDictionary<string, int> _receptions = new();

    /// <summary>Reçoit un fichier. Decompresser : ouvrir un .zip et garder ce qu'il contient.</summary>
    public async Task AddFileAsync(
        string id,
        string chemin,
        bool decompresser,
        Stream corps,
        long? longueur,
        CancellationToken annulation
    )
    {
        var partie = Path.Combine(DossierDe(id), Guid.NewGuid().ToString("n") + SuffixePartiel);

        VerifierChemin(chemin);
        OuvrirEnEcriture(id);
        _receptions.AddOrUpdate(id, 1, (_, nombre) => nombre + 1);

        try
        {
            var recu = await EcrireAsync(corps, partie, longueur ?? 0, annulation);

            // Une connexion coupée ne doit pas laisser un fichier tronqué.
            if (longueur is not null && longueur != recu.Taille)
            {
                throw new RefusException("Envoi interrompu.");
            }

            if (decompresser)
            {
                await DecompresserAsync(id, partie, annulation);
            }
            else
            {
                Ranger(id, chemin, partie, recu.Taille, recu.Empreinte);
            }
        }
        catch (UnauthorizedAccessException)
        {
            throw new RefusException("Le serveur n'a pas le droit d'écrire dans son dossier de données.");
        }
        finally
        {
            _receptions.AddOrUpdate(id, 0, (_, nombre) => nombre - 1);
            EffacerPartie(partie);
        }
    }

    /// <summary>L'envoi redevient un brouillon dès qu'un de ses fichiers change.</summary>
    void OuvrirEnEcriture(string id)
    {
        lock (_verrou)
        {
            var envoi = Trouver(id);

            if (envoi.Kind == TypesEnvoi.Settings)
            {
                throw new RefusException("Cet envoi ne contient que des réglages.");
            }

            if (envoi.Published)
            {
                envoi.Published = false;
                Enregistrer(envoi);
            }
        }
    }

    static void VerifierChemin(string chemin)
    {
        var affiche = chemin;

        if (CheminsEnvoi.IsValid(chemin))
        {
            return;
        }

        if (affiche.Length > MaxCheminAffiche)
        {
            affiche = affiche[..MaxCheminAffiche] + "…";
        }

        throw new RefusException($"Nom de fichier refusé : {affiche}");
    }

    void VerifierPlace(long besoin)
    {
        if (ServiceSauvegardes.Free(_racine) < besoin + Marge)
        {
            throw new RefusException("Le disque du serveur est presque plein.", 507);
        }
    }

    async Task<(long Taille, string Empreinte)> EcrireAsync(
        Stream source,
        string destination,
        long annoncee,
        CancellationToken annulation
    )
    {
        var tampon = new byte[1 << 17];
        long taille = 0;
        long controle = 0;
        int lus;

        VerifierPlace(annoncee);

        using var empreinte = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        await using var sortie = new FileStream(
            destination,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            1,
            true
        );

        while ((lus = await source.ReadAsync(tampon, annulation)) > 0)
        {
            await sortie.WriteAsync(tampon.AsMemory(0, lus), annulation);
            empreinte.AppendData(tampon, 0, lus);
            taille += lus;

            if (taille - controle >= PasControle)
            {
                VerifierPlace(0);
                controle = taille;
            }
        }

        return (taille, Convert.ToHexStringLower(empreinte.GetHashAndReset()));
    }

    async Task DecompresserAsync(string id, string archive, CancellationToken annulation)
    {
        var fichiers = new List<(ZipArchiveEntry Entree, string Chemin)>();

        try
        {
            using var zip = ZipFile.OpenRead(archive);

            // Tout est contrôlé avant de ranger quoi que ce soit.
            foreach (var entree in zip.Entries)
            {
                var chemin = entree.FullName.Replace('\\', '/');

                if (!chemin.EndsWith('/'))
                {
                    VerifierChemin(chemin);
                    fichiers.Add((entree, chemin));
                }
            }

            if (fichiers.Count == 0)
            {
                throw new RefusException("Cette archive est vide.");
            }

            if (fichiers.Count > MaxFichiers)
            {
                throw TropDeFichiers();
            }

            VerifierPlace(fichiers.Sum(fichier => fichier.Entree.Length));

            foreach (var fichier in fichiers)
            {
                await ExtraireAsync(id, fichier.Entree, fichier.Chemin, annulation);
            }
        }
        catch (InvalidDataException)
        {
            throw new RefusException("Cette archive .zip est abîmée ou protégée par un mot de passe.");
        }
    }

    async Task ExtraireAsync(string id, ZipArchiveEntry entree, string chemin, CancellationToken annulation)
    {
        var partie = Path.Combine(DossierDe(id), Guid.NewGuid().ToString("n") + SuffixePartiel);

        try
        {
            await using var contenu = entree.Open();
            var recu = await EcrireAsync(contenu, partie, 0, annulation);
            Ranger(id, chemin, partie, recu.Taille, recu.Empreinte);
        }
        finally
        {
            EffacerPartie(partie);
        }
    }

    /// <summary>
    /// Range un fichier reçu sous son empreinte : son nom ne sert jamais de chemin sur le serveur, et un programme
    /// déposé ici ne peut pas y être lancé.
    /// </summary>
    void Ranger(string id, string chemin, string partie, long taille, string empreinte)
    {
        lock (_verrou)
        {
            var envoi = Trouver(id);
            var contenu = CheminContenu(id, empreinte);

            if (envoi.Files.Count >= MaxFichiers && !envoi.Files.ContainsKey(chemin))
            {
                throw TropDeFichiers();
            }

            if (!File.Exists(contenu))
            {
                File.Move(partie, contenu);
            }

            // Retiré d'abord : la casse du nouveau nom l'emporte.
            envoi.Files.Remove(chemin);
            envoi.Files[chemin] = new(chemin, taille, empreinte);
            envoi.Published = false;

            if (DateTime.UtcNow - _ecritures.GetValueOrDefault(id) > DelaiEcriture)
            {
                Enregistrer(envoi);
            }
        }
    }

    static RefusException TropDeFichiers()
    {
        return new($"{MaxFichiers} fichiers au maximum par envoi.");
    }

    /// <summary>Retire un fichier ou un dossier de l'envoi ; sans chemin, tous les fichiers.</summary>
    public void RemoveFiles(string id, string? chemin)
    {
        lock (_verrou)
        {
            var envoi = Trouver(id);

            foreach (var fichier in envoi.Files.Keys.ToList())
            {
                if (EstDans(fichier, chemin))
                {
                    envoi.Files.Remove(fichier);
                }
            }

            envoi.Published = false;
            Enregistrer(envoi);
        }
    }

    static bool EstDans(string fichier, string? chemin)
    {
        return string.IsNullOrEmpty(chemin)
            || fichier.Equals(chemin, StringComparison.OrdinalIgnoreCase)
            || fichier.StartsWith(chemin + "/", StringComparison.OrdinalIgnoreCase);
    }

    string CheminContenu(string id, string empreinte)
    {
        return Path.Combine(DossierDe(id), empreinte);
    }

    static void EffacerPartie(string partie)
    {
        try
        {
            File.Delete(partie);
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            // Envoi supprimé entre-temps, ou fichier retenu : il sera effacé à la prochaine distribution.
        }
    }

    void EffacerContenusInutiles(EnvoiEnregistre envoi)
    {
        var cites = envoi.Files.Values.Select(fichier => fichier.Sha256).ToHashSet();

        foreach (var fichier in Directory.EnumerateFiles(DossierDe(envoi.Id)))
        {
            var nom = Path.GetFileName(fichier);

            if (!nom.StartsWith(NomFiche) && !cites.Contains(nom))
            {
                EffacerPartie(fichier);
            }
        }
    }
}
