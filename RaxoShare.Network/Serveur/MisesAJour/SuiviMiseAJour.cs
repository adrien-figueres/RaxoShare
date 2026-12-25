using System.Text.Json;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Suivi des mises à jour, dans « mise-a-jour.json » des données. Le serveur l'écrit ; le service d'installation le lit
/// seulement, pour savoir si une installation est demandée.
/// </summary>
public sealed record SuiviMiseAJour
{
    const string NomFichier = "mise-a-jour.json";

    /// <summary>Dernière version vue sur GitHub, même si le serveur l'a déjà.</summary>
    public Version? Latest { get; init; }
    public string? Page { get; init; }
    public DateTimeOffset? Since { get; init; }
    public DateTimeOffset? Checked { get; init; }
    public string? CheckError { get; init; }

    /// <summary>Version dont l'installation est demandée ; null : rien à installer.</summary>
    public Version? Requested { get; init; }
    public DateTimeOffset? RequestedAt { get; init; }
    public int Attempts { get; init; }
    public string? InstallError { get; init; }

    public static SuiviMiseAJour Load(string donnees)
    {
        var fichier = Path.Combine(donnees, NomFichier);

        try
        {
            if (File.Exists(fichier))
            {
                return JsonSerializer.Deserialize<SuiviMiseAJour>(File.ReadAllText(fichier)) ?? new();
            }
        }
        catch (Exception erreur) when (erreur is JsonException or IOException or UnauthorizedAccessException)
        {
            // Fichier abîmé : la prochaine vérification le remplace.
        }

        return new();
    }

    public void Save(string donnees)
    {
        var fichier = Path.Combine(donnees, NomFichier);

        File.WriteAllText(fichier + ".tmp", JsonSerializer.Serialize(this));
        File.Move(fichier + ".tmp", fichier, true);
    }
}
