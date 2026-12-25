using System.Text.RegularExpressions;

namespace RaxoShare.Commun;

/// <summary>
/// BIOS de console partagé avec les réglages d'un émulateur. Name : nom du fichier, sans dossier. Sha256 : empreinte en
/// minuscules, qui sert aussi à le télécharger.
/// </summary>
public sealed partial record BiosPartage(string Name, long Size, string Sha256)
{
    public const int MaxFichiers = 64;
    public const long MaxTaille = 8 << 20;

    [GeneratedRegex(@"^[^\\/:*?""<>|\x00-\x1f]{1,100}\.(bin|rom|rom0|rom1|rom2|erom)\z", RegexOptions.IgnoreCase)]
    private static partial Regex NomAccepte();

    [GeneratedRegex(@"^[0-9a-f]{64}\z")]
    private static partial Regex EmpreinteAcceptee();

    public static bool IsHash(string? empreinte)
    {
        return empreinte is not null && EmpreinteAcceptee().IsMatch(empreinte);
    }

    public static bool IsAccepted(string? nom, long taille)
    {
        return nom is not null && NomAccepte().IsMatch(nom) && taille > 0 && taille <= MaxTaille;
    }

    /// <summary>Vrai si ce fichier peut être écrit sans risque dans un dossier de BIOS.</summary>
    public bool IsValid()
    {
        return IsAccepted(Name, Size) && IsHash(Sha256);
    }
}
