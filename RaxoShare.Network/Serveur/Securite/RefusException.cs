namespace RaxoShare.Network.Serveur;

public sealed class RefusException(string message, int etat = 400) : Exception(message)
{
    public int Status { get; } = etat;
}
