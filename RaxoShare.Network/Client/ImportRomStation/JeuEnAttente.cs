namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Un jeu téléchargé par RomStation et pas encore rangé. Fichiers : le jeu, sans ses images.</summary>
public sealed record JeuEnAttente(string Titre, string Dossier, string? Jaquette, List<string> Fichiers, long Taille);
