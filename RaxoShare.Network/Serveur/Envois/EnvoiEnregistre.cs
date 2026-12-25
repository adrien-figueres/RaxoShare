using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Envoi tel qu'il est gardé sur le serveur, dans son propre fichier envoi.json.</summary>
public sealed class EnvoiEnregistre
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Kind { get; set; } = TypesEnvoi.Files;
    public string Destination { get; set; } = DestinationsEnvoi.Documents;
    public string? Program { get; set; }
    public bool Replace { get; set; }
    public ReglagesEnvoi? Settings { get; set; }

    /// <summary>Comptes visés ; null pour tout le monde.</summary>
    public List<string>? Users { get; set; }
    public bool Published { get; set; }
    public int Version { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? Sent { get; set; }

    /// <summary>Fichiers, par chemin. Leur contenu est rangé sous son empreinte.</summary>
    public Dictionary<string, FichierEnvoi> Files { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Réponses, par identifiant de PC.</summary>
    public Dictionary<string, ReponseAppareil> Answers { get; set; } = [];

    public bool Targets(string idMembre)
    {
        return Users is null || Users.Contains(idMembre);
    }
}
