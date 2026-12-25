namespace RaxoShare.Network.Serveur;

/// <summary>
/// Une console que le serveur sait reconnaître. Dossiers : autres noms acceptés pour son dossier de jeux. Extensions :
/// de la préférée à la moins bonne, quand un jeu a plusieurs fichiers.
/// </summary>
public sealed record ConsoleReconnue(string Nom, string[] Dossiers, string[] Extensions);
