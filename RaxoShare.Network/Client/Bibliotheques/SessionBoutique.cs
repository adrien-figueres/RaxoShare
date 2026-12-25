namespace RaxoShare.Network.Client;

/// <summary>Accès ouvert à une boutique ; AccessToken n'est jamais enregistré.</summary>
public sealed record SessionBoutique(CompteExterne Account, string AccessToken);
