namespace RaxoShare.Network.Serveur;

/// <summary>
/// Ce que le serveur sait d'un jeu de console, qu'il l'ait lu dans une fiche LaunchBox ou trouvé sur le disque.
/// Emulateur et Arguments : null pour laisser choisir selon la console.
/// </summary>
public sealed record FicheJeu(
    string Id,
    string Titre,
    string Plateforme,
    string? Emulateur = null,
    string? Arguments = null,
    string? DateSortie = null,
    string? Developpeur = null,
    string? Genre = null,
    string? Notes = null,
    DateTimeOffset? DateAjout = null,
    bool ExtraireArchive = false
);
