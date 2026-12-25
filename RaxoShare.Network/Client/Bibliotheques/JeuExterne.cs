namespace RaxoShare.Network.Client;

/// <summary>Jeu possédé dans une boutique, sans lien avec le catalogue du serveur.</summary>
/// <param name="LaunchId">Identifiant attendu par le logiciel de la boutique pour lancer le jeu.</param>
/// <param name="Seconds">Temps de jeu connu de la boutique ; 0 si elle ne le donne pas.</param>
public sealed record JeuExterne(string Store, string Id, string Title, string LaunchId, string? Cover, long Seconds)
{
    /// <summary>Identifiant unique, toutes boutiques confondues.</summary>
    public string Key => Store + ":" + Id;
}
