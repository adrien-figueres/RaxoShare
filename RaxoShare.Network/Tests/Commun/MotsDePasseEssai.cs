using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace RaxoShare.Network.Tests;

/// <summary>
/// Mots de passe des comptes fictifs, tirés au hasard à chaque lancement des tests : aucun n'est écrit dans le dépôt.
/// </summary>
public static class MotsDePasseEssai
{
    const int NombreOctets = 16;

    static readonly ConcurrentDictionary<string, string> MotsDePasse = new();

    /// <summary>Donne toujours le même mot de passe pour un même nom, pendant toute la durée des tests.</summary>
    public static string Pour(string nom)
    {
        var nouveauMotDePasse = Convert.ToHexString(RandomNumberGenerator.GetBytes(NombreOctets));

        return MotsDePasse.GetOrAdd(nom, nouveauMotDePasse);
    }
}
