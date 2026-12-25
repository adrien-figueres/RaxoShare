namespace RaxoShare.Network.Serveur;

/// <summary>
/// Un jeu de console trouvé sur le disque. DossierPropre : le dossier qui ne contient que ce jeu, ou null s'il est
/// rangé parmi d'autres.
/// </summary>
public sealed record RomTrouvee(string Titre, string Console, FileInfo Principal, DirectoryInfo? DossierPropre);
