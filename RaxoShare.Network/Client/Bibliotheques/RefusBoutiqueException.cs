namespace RaxoShare.Network.Client;

/// <summary>La boutique a répondu, mais refuse la clé, le code ou le jeton.</summary>
public sealed class RefusBoutiqueException(string message) : InvalidOperationException(message);
