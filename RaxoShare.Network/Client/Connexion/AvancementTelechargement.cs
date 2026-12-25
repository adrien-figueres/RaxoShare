namespace RaxoShare.Network.Client;

/// <summary>Octets reçus et taille du fichier ; Total vaut 0 si le serveur ne la donne pas.</summary>
public sealed record AvancementTelechargement(long Done, long Total);
