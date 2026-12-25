using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Règles propres à un dossier d'un partage, et à tout ce qu'il contient. Path est relatif au partage, avec des « / » ;
/// vide pour le partage lui-même.
/// </summary>
public sealed record ReglesDossier(string Path, List<RegleDroits> Rules);
