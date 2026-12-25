using System.Text.Json;

namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>
/// Import automatique : Surveiller-RomStation.ps1, lancé par une tâche planifiée de Windows. Il relit ses réglages au
/// plus toutes les trente secondes.
/// </summary>
public sealed class SurveillanceRomStation(DossiersImport dossiers)
{
    const string Tache = "LaunchBox - Surveillance RomStation";

    /// <summary>Verrou que le script garde tant qu'il tourne.</summary>
    const string Verrou = @"Local\LaunchBox-Surveillance-RomStation";

    static readonly JsonSerializerOptions Format = new() { WriteIndented = true };

    string Fichier => Path.Combine(dossiers.LaunchBox, "Surveillance.json");
    string FichierDernierImport => Path.Combine(dossiers.LaunchBox, "Logs", "dernier-import.json");

    public ReglagesSurveillance Lire()
    {
        return LireFichier<ReglagesSurveillance>(Fichier) ?? new ReglagesSurveillance();
    }

    public DernierImport? DernierImport()
    {
        return LireFichier<DernierImport>(FichierDernierImport);
    }

    public void Enregistrer(ReglagesSurveillance reglages)
    {
        // Remplacement en une fois : le script peut lire le fichier au même moment.
        var provisoire = Fichier + ".tmp";
        File.WriteAllText(provisoire, JsonSerializer.Serialize(reglages, Format));
        File.Move(provisoire, Fichier, overwrite: true);
    }

    public bool EstEnMarche()
    {
        if (!OperatingSystem.IsWindows() || !Mutex.TryOpenExisting(Verrou, out var verrou))
        {
            return false;
        }

        verrou.Dispose();

        return true;
    }

    /// <summary>Lance la tâche planifiée, ou l'installe si ce PC ne l'a pas encore.</summary>
    public async Task DemarrerAsync()
    {
        if (EstEnMarche())
        {
            return;
        }

        var lancement = await ExecuteurProgramme.LancerAsync("schtasks.exe", ["/run", "/tn", Tache]);

        if (lancement.Code == 0)
        {
            return;
        }

        string[] arguments =
        [
            "-NoProfile",
            "-ExecutionPolicy",
            "Bypass",
            "-File",
            dossiers.Script("Installer-Surveillance.ps1"),
        ];

        var installation = await ExecuteurProgramme.LancerAsync("powershell.exe", arguments);

        if (installation.Code != 0)
        {
            throw new ProblemeException(
                "Windows a refusé de créer la tâche. Lancez « Installer la surveillance RomStation.cmd » en administrateur."
            );
        }
    }

    /// <summary>Change quand la page doit être relue.</summary>
    public string Empreinte()
    {
        var reglages = File.GetLastWriteTimeUtc(Fichier).Ticks;
        var dernier = File.GetLastWriteTimeUtc(FichierDernierImport).Ticks;

        return $"{reglages}|{dernier}|{EstEnMarche()}";
    }

    static T? LireFichier<T>(string fichier)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(fichier));
        }
        catch (Exception erreur) when (erreur is IOException or JsonException or UnauthorizedAccessException)
        {
            return null; // absent ou en cours d'écriture
        }
    }
}
