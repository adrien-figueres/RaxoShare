using System.Text.Json.Serialization;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

public sealed class Compte
{
    public string Id { get; set; } = Guid.NewGuid().ToString("n");
    public string Login { get; set; } = "";
    public string Name { get; set; } = "";
    public string Salt { get; set; } = "";
    public string Hash { get; set; } = "";
    public string Role { get; set; } = Roles.Member;

    /// <summary>Rôle créé dans le backoffice, ou null. Role garde toujours le niveau de droits correspondant.</summary>
    public string? CustomRole { get; set; }

    /// <summary>Propriétaire unique des versions 0.2, converti en rôle au chargement.</summary>
    public bool? Owner { get; set; }

    /// <summary>DateTimeOffset.MaxValue pour une suspension sans date de fin.</summary>
    public DateTimeOffset? SuspendedUntil { get; set; }
    public DateTimeOffset Created { get; set; } = DateTimeOffset.UtcNow;
    public string Bio { get; set; } = "";
    public string Color { get; set; } = Palette.Colors[0];
    public string? Avatar { get; set; }
    public string? Banner { get; set; }

    /// <summary>Thème du launcher ; null pour celui d'origine.</summary>
    public string? Theme { get; set; }
    public bool Visible { get; set; } = true;
    public bool ShowActivity { get; set; } = true;
    public Dictionary<string, JeuJoue> Games { get; set; } = [];
    public List<Partie> Sessions { get; set; } = [];
    public List<InfosCapture> Captures { get; set; } = [];
    public Dictionary<string, DateTimeOffset> Achievements { get; set; } = [];
    public List<VitrineProfil> Showcases { get; set; } = [];

    [JsonIgnore]
    public long Seconds => Games.Values.Sum(jeuJoue => jeuJoue.Seconds);
}

public sealed class SessionCompte
{
    public string Hash { get; set; } = "";

    /// <summary>Null pour un invité.</summary>
    public string? UserId { get; set; }
    public string? GuestName { get; set; }
    public string? DeviceId { get; set; }
    public DateTimeOffset? Expires { get; set; }

    [JsonIgnore]
    public DateTimeOffset LastSeen { get; set; }
}

public sealed class Appareil
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";

    /// <summary>Null pour la machine d'un invité.</summary>
    public string? UserId { get; set; }
    public DateTimeOffset? LastSeen { get; set; }
    public EtatAppareil? State { get; set; }
    public List<CommandeAppareil> Pending { get; set; } = [];
}
