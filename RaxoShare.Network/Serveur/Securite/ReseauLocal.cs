using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Dit si une adresse est sur le réseau local : adresses privées, ou même réseau qu'une carte de ce PC (un VPN entre
/// amis, par exemple).
/// </summary>
public static class ReseauLocal
{
    static (DateTime At, List<IPNetwork> Networks) _cartes = (default, []);

    static readonly IPNetwork[] Private =
    [
        IPNetwork.Parse("10.0.0.0/8"),
        IPNetwork.Parse("172.16.0.0/12"),
        IPNetwork.Parse("192.168.0.0/16"),
        IPNetwork.Parse("169.254.0.0/16"),
        IPNetwork.Parse("fc00::/7"),
        IPNetwork.Parse("fe80::/10"),
    ];

    public static bool Contains(IPAddress? adresse)
    {
        if (adresse is null)
        {
            return false;
        }

        if (adresse.IsIPv4MappedToIPv6)
        {
            adresse = adresse.MapToIPv4();
        }

        if (IPAddress.IsLoopback(adresse))
        {
            return true;
        }

        if (adresse.AddressFamily == AddressFamily.InterNetworkV6)
        {
            adresse = new(adresse.GetAddressBytes()); // sans numéro de carte
        }

        return Private.Any(reseau => reseau.Contains(adresse)) || Cartes().Any(reseau => reseau.Contains(adresse));
    }

    /// <summary>Adresses qui ne désignent aucun site d'internet, sans être celles d'un réseau local.</summary>
    static readonly IPNetwork[] Reservees =
    [
        IPNetwork.Parse("0.0.0.0/8"),
        IPNetwork.Parse("100.64.0.0/10"),
        IPNetwork.Parse("192.0.0.0/24"),
        IPNetwork.Parse("198.18.0.0/15"),
        IPNetwork.Parse("224.0.0.0/3"),
        IPNetwork.Parse("::/96"),
        IPNetwork.Parse("64:ff9b::/96"),
        IPNetwork.Parse("2002::/16"),
        IPNetwork.Parse("ff00::/8"),
    ];

    /// <summary>Vrai si cette adresse peut être celle d'un site public.</summary>
    public static bool EstPublique(IPAddress adresse)
    {
        if (adresse.IsIPv4MappedToIPv6)
        {
            adresse = adresse.MapToIPv4();
        }

        return !Contains(adresse) && !Reservees.Any(reseau => reseau.Contains(adresse));
    }

    static List<IPNetwork> Cartes()
    {
        var cartes = _cartes;

        if (DateTime.UtcNow - cartes.At < TimeSpan.FromMinutes(1))
        {
            return cartes.Networks;
        }

        var liste = new List<IPNetwork>();

        try
        {
            foreach (
                var adresse in NetworkInterface
                    .GetAllNetworkInterfaces()
                    .Where(carte => carte.OperationalStatus == OperationalStatus.Up)
                    .SelectMany(carte => carte.GetIPProperties().UnicastAddresses)
            )
            {
                // Un préfixe trop large (ou nul) prendrait tout internet pour le réseau local.
                if (adresse.PrefixLength < (adresse.Address.AddressFamily == AddressFamily.InterNetwork ? 8 : 48))
                {
                    continue;
                }

                var octets = adresse.Address.GetAddressBytes();

                for (var bit = adresse.PrefixLength; bit < octets.Length * 8; bit++)
                {
                    octets[bit / 8] &= (byte)~(0x80 >> (bit % 8));
                }

                liste.Add(new(new IPAddress(octets), adresse.PrefixLength));
            }
        }
        catch (NetworkInformationException) { }

        _cartes = (DateTime.UtcNow, liste);
        return liste;
    }
}
