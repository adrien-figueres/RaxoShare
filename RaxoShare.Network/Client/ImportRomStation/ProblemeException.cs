namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Problème à expliquer à l'utilisateur, avec un message écrit pour lui.</summary>
public sealed class ProblemeException(string message) : InvalidOperationException(message);
