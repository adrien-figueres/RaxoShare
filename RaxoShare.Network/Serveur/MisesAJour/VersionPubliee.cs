namespace RaxoShare.Network.Serveur;

/// <summary>Release GitHub de RaxoShare. Sha : empreinte SHA-256 du paquet du serveur, donnée par GitHub.</summary>
public sealed record VersionPubliee(Version Numero, string Page, string Adresse, long Taille, string Sha);
