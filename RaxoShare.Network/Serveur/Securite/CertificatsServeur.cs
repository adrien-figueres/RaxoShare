using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace RaxoShare.Network.Serveur;

public static class CertificatsServeur
{
    /// <summary>Charge le certificat du serveur, ou en crée un auto-signé que les launchers épinglent.</summary>
    public static X509Certificate2 Load(
        string dossierDonnees,
        string hotes,
        string? pfxChoisi,
        string? motDePasseChoisi
    )
    {
        if (!string.IsNullOrEmpty(pfxChoisi))
        {
            return X509CertificateLoader.LoadPkcs12FromFile(pfxChoisi, motDePasseChoisi);
        }

        Directory.CreateDirectory(dossierDonnees);
        var fichier = Path.Combine(dossierDonnees, "server.pfx");

        if (File.Exists(fichier))
        {
            return X509CertificateLoader.LoadPkcs12FromFile(fichier, null);
        }

        using var cle = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var requete = new CertificateRequest("CN=localhost", cle, HashAlgorithmName.SHA256);
        var nomsAlternatifs = new SubjectAlternativeNameBuilder();
        var decoupage = StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries;

        foreach (
            var hote in hotes
                .Split(',', decoupage)
                .Append("localhost")
                .Distinct()
        )
        {
            if (IPAddress.TryParse(hote, out var adresseIp))
            {
                nomsAlternatifs.AddIpAddress(adresseIp);
            }
            else
            {
                nomsAlternatifs.AddDnsName(hote);
            }
        }

        requete.CertificateExtensions.Add(nomsAlternatifs.Build());
        requete.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        requete.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));

        using var certificat = requete.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddYears(5)
        );

        File.WriteAllBytes(fichier, certificat.Export(X509ContentType.Pkcs12));

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(fichier, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        return X509CertificateLoader.LoadPkcs12FromFile(fichier, null);
    }

    public static string Fingerprint(X509Certificate2 certificat) =>
        string.Join(':', certificat.GetCertHash(HashAlgorithmName.SHA256).Select(octet => octet.ToString("X2")));
}
