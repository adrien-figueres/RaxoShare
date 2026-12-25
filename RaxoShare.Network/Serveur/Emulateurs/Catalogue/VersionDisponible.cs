namespace RaxoShare.Network.Serveur;

/// <summary>
/// Paquet proposé par une source. Taille vaut 0 et Sha est vide quand la source ne les donne pas. SurGitHub : le paquet
/// ne peut venir que des hôtes de GitHub.
/// </summary>
public sealed record VersionDisponible(
    string Version,
    string NomFichier,
    string Adresse,
    long Taille,
    string Sha,
    bool SurGitHub
);
