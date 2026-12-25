using System.Net;

namespace RaxoShare.Network.Client;

public sealed class ErreurServeurException(string message, HttpStatusCode etat) : Exception(message)
{
    public HttpStatusCode Status { get; } = etat;
}
