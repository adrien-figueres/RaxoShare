using System.Globalization;
using System.Text.RegularExpressions;

namespace RaxoShare.Commun;

/// <summary>Nom de domaine du serveur. Name vide : réseau local seulement. Certificate : certificat Let's Encrypt obtenu et renouvelé tout seul.
/// Les clés du fournisseur ne sont jamais ici : elles sont dans FichierSecrets.</summary>
public sealed partial record ReglagesDomaine(
    string Name = "",
    string Provider = "",
    bool Certificate = true,
    bool TermsAccepted = false,
    bool Hsts = false
)
{
    /// <summary>
    /// Nom que le launcher annonce au serveur à la place du vrai, car il est visible sur le réseau. « .invalid » est
    /// réservé : ce nom n'existera jamais.
    /// </summary>
    public const string NeutralName = "prive.invalid";

    [GeneratedRegex(@"^(?=.{4,253}$)([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z][a-z0-9-]{0,61}[a-z0-9]$")]
    private static partial Regex HostName();

    /// <summary>
    /// Met un nom saisi à la main sous sa forme réseau : sans https://, sans port, accents convertis. Null s'il est
    /// incorrect.
    /// </summary>
    public static string? Clean(string? texte)
    {
        texte = (texte ?? "").Trim().ToLowerInvariant();

        if (texte.IndexOf("://", StringComparison.Ordinal) is >= 0 and var i)
        {
            texte = texte[(i + 3)..];
        }

        texte = texte.Split('/', ':')[0].TrimEnd('.');

        try
        {
            texte = new IdnMapping().GetAscii(texte);
        }
        catch (ArgumentException)
        {
            return null;
        }

        return HostName().IsMatch(texte) ? texte : null;
    }
}

/// <summary>Ce qui est réservé au réseau local quand le serveur est joignable depuis internet.</summary>
public record ReglagesAcces(bool AdminLocal, bool GuestsLocal);

public static class EtatsDomaine
{
    public const string Off = "off";
    public const string Working = "working";
    public const string Ready = "ready";
    public const string Failed = "failed";
}

/// <summary>
/// Avancement, aussi écrit dans « domaine.json » pour l'installateur. CertificateUntil est null sans certificat
/// valable.
/// </summary>
public record EtatDomaine(
    string State,
    string Step,
    string? Error,
    string? PublicAddress,
    DateTimeOffset? CertificateUntil,
    DateTimeOffset? NextTry
);

/// <summary>
/// Terms : adresse des conditions de Let's Encrypt. CanLimit : faux avec Docker, qui masque l'adresse des appareils.
/// </summary>
public record InfosDomaine(
    ReglagesDomaine Settings,
    ReglagesAcces? Access,
    EtatDomaine Status,
    List<string> SavedKeys,
    int Port,
    bool CanLimit,
    bool CanUsePort80,
    bool BackupsEncrypted
);

/// <summary>Keys : clés du fournisseur ; une clé absente ou vide garde celle déjà enregistrée.</summary>
public record DemandeDomaine(ReglagesDomaine Settings, ReglagesAcces? Access, Dictionary<string, string>? Keys);
