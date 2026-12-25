namespace RaxoShare.Network.Client;

/// <summary>Compte d'une boutique lié sur ce PC, avec la dernière liste de jeux reçue.</summary>
/// <param name="Secret">Clé d'API (Steam) ou jeton de renouvellement (GOG, Epic Games).</param>
public sealed record CompteExterne(string Store, string AccountId, string Name, string Secret)
{
    public List<JeuExterne> Games { get; init; } = [];

    /// <summary>Dernière lecture réussie de la bibliothèque.</summary>
    public DateTimeOffset Updated { get; init; }

    /// <summary>La boutique refuse l'accès enregistré : le compte est à lier de nouveau.</summary>
    public bool Expired { get; init; }
}
