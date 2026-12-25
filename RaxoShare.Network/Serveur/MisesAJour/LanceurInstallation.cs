using System.ComponentModel;
using System.Globalization;
using System.Runtime.Versioning;
using System.ServiceProcess;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Win32;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Démarre le service Windows « RaxoShareMiseAJour » et lit son compte rendu dans le registre. Le compte du serveur a
/// seulement le droit de démarrer ce service (Package.wxs) : il ne choisit ni le fichier ni son origine.
/// </summary>
public sealed class LanceurInstallation : ILanceurInstallation
{
    public const string Service = "RaxoShareMiseAJour";

    /// <summary>Clé que seuls Windows et les administrateurs peuvent modifier.</summary>
    const string Cle = @"SOFTWARE\RaxoShare\MiseAJour";

    public bool Available
    {
        get
        {
            if (!OperatingSystem.IsWindows() || !WindowsServiceHelpers.IsWindowsService())
            {
                return false;
            }

            using var cle = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + Service);

            return cle is not null;
        }
    }

    public void Start()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new RefusException("Ce serveur ne peut pas se mettre à jour lui-même.");
        }

        using var service = new ServiceController(Service);

        try
        {
            service.Start();
        }
        catch (Exception erreur) when (erreur is InvalidOperationException or Win32Exception)
        {
            throw new RefusException("Le service de mise à jour ne démarre pas, ou travaille déjà.", 409);
        }
    }

    public CompteRenduInstallation Read()
    {
        DateTimeOffset moment;
        DateTimeOffset? ecriture = null;

        if (!OperatingSystem.IsWindows())
        {
            return new("", "", null);
        }

        using var cle = Registry.LocalMachine.OpenSubKey(Cle);

        if (cle is null)
        {
            return new("", "", null);
        }

        if (
            DateTimeOffset.TryParse(
                cle.GetValue("Written") as string,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out moment
            )
        )
        {
            ecriture = moment;
        }

        return new(
            cle.GetValue("Step") as string ?? "",
            cle.GetValue("Error") as string ?? "",
            ecriture,
            cle.GetValue("Progress") as int?
        );
    }

    /// <summary>Utilisé par le service d'installation. Pourcentage : avancement de l'étape, s'il est connu.</summary>
    [SupportedOSPlatform("windows")]
    public static void Write(string etape, string erreur, int? pourcentage = null)
    {
        using var cle = Registry.LocalMachine.CreateSubKey(Cle);

        cle.SetValue("Step", etape);
        cle.SetValue("Error", erreur);

        if (pourcentage is null)
        {
            cle.DeleteValue("Progress", false);
        }
        else
        {
            cle.SetValue("Progress", pourcentage.Value, RegistryValueKind.DWord);
        }

        cle.SetValue("Written", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
    }
}
