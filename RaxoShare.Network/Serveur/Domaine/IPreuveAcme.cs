namespace RaxoShare.Network.Serveur;

/// <summary>Épreuve à réussir pour prouver que le domaine est à nous.</summary>
public interface IPreuveAcme : IAsyncDisposable
{
    /// <summary>« dns-01 » ou « http-01 ».</summary>
    string Kind { get; }

    /// <summary>Publie la réponse et attend qu'elle soit visible.</summary>
    Task PublishAsync(string hote, string jeton, string reponse, CancellationToken annulation);
}
