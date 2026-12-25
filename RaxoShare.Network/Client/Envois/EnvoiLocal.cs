using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>Envoi du backoffice connu de ce PC, gardé dans envois.json.</summary>
public sealed class EnvoiLocal
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Kind { get; set; } = TypesEnvoi.Files;

    /// <summary>Version dont parle State (voir EtatsEnvoi).</summary>
    public int Version { get; set; }
    public string State { get; set; } = EtatsEnvoi.Pending;
    public string? Error { get; set; }
    public DateTimeOffset Date { get; set; }

    /// <summary>Dernière version acceptée à la main par l'utilisateur.</summary>
    public int Accepted { get; set; }

    /// <summary>Dossier de l'envoi sur ce PC ; null tant que rien n'y a été posé.</summary>
    public string? Folder { get; set; }
    public string? Program { get; set; }

    /// <summary>Fichiers posés par la dernière version complète.</summary>
    public List<FichierEnvoi> Files { get; set; } = [];

    /// <summary>Fichiers de versions interrompues : eux aussi viennent du serveur, et non de l'utilisateur.</summary>
    public List<FichierEnvoi> Partial { get; set; } = [];

    public EnvoiLocal Copy()
    {
        return (EnvoiLocal)MemberwiseClone();
    }
}
