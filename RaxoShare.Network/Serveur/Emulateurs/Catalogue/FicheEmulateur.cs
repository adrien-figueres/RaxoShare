using System.Text.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Fiche écrite dans le dossier de chaque émulateur téléchargé. Elle suit le dossier s'il est déplacé ou restauré. Un
/// dossier sans fiche appartient à l'utilisateur : le serveur n'y touche jamais.
/// </summary>
public sealed record FicheEmulateur
{
    public const string NomFichier = FichiersPersonnels.FicheEmulateur;

    const long TailleMaximale = 16L << 20;

    public string Id { get; init; } = "";
    public string Name { get; init; } = "";

    /// <summary>Vide une fois l'émulateur retiré, s'il reste des fichiers de l'utilisateur dans son dossier.</summary>
    public string Program { get; init; } = "";
    public string Version { get; init; } = "";
    public long Size { get; init; }
    public string Sha256 { get; init; } = "";
    public bool Verified { get; init; }
    public DateTimeOffset Date { get; init; }

    /// <summary>Fichiers venus du paquet, relatifs au dossier : les seuls que le serveur peut remplacer ou effacer.</summary>
    public List<string> Files { get; init; } = [];

    /// <summary>Fiche d'un dossier, ou null s'il n'en a pas ou si elle est illisible.</summary>
    public static FicheEmulateur? Lire(string dossier)
    {
        var fichier = new FileInfo(Path.Combine(dossier, NomFichier));
        FicheEmulateur? fiche;

        try
        {
            if (!fichier.Exists || fichier.Length > TailleMaximale)
            {
                return null;
            }

            fiche = JsonSerializer.Deserialize<FicheEmulateur>(File.ReadAllText(fichier.FullName));
        }
        catch (Exception erreur) when (erreur is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }

        if (fiche is null || !EstCorrecte(fiche))
        {
            return null;
        }

        return fiche;
    }

    /// <summary>Le dossier est partagé : une fiche modifiée ne doit pas désigner un fichier ailleurs sur le disque.</summary>
    static bool EstCorrecte(FicheEmulateur fiche)
    {
        if (fiche.Id is null or "" || fiche.Name is null || fiche.Version is null || fiche.Files is null)
        {
            return false;
        }

        if (fiche.Program is null || (fiche.Program != "" && !OuvreurPaquet.EstSur(fiche.Program)))
        {
            return false;
        }

        return fiche.Files.All(chemin => chemin is not null && OuvreurPaquet.EstSur(chemin));
    }

    public void Ecrire(string dossier)
    {
        var fichier = Path.Combine(dossier, NomFichier);

        File.WriteAllText(fichier + ".tmp", JsonSerializer.Serialize(this));
        File.Move(fichier + ".tmp", fichier, true);
    }
}
