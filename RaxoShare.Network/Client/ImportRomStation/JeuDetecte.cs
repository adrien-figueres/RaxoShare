namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Console reconnue pour un jeu. Les deux noms sont vides si elle ne l'est pas.</summary>
public sealed record JeuDetecte(string Fichier, string Console, string Emulateur);
