using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Lance un programme sans fenêtre et suit ce qu'il écrit.</summary>
public static class ExecuteurProgramme
{
    public static async Task<ResultatProgramme> LancerAsync(
        string programme,
        IEnumerable<string> arguments,
        Action<string>? surLigne = null
    )
    {
        var infos = new ProcessStartInfo(programme, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        using var processus = Demarrer(infos);
        var lectureErreurs = processus.StandardError.ReadToEndAsync();
        var lignes = new List<string>();

        while (await processus.StandardOutput.ReadLineAsync() is { } ligne)
        {
            lignes.Add(ligne);
            surLigne?.Invoke(ligne);
        }

        await processus.WaitForExitAsync();
        var erreurs = await lectureErreurs;

        return new ResultatProgramme(processus.ExitCode, lignes, erreurs.Trim());
    }

    /// <summary>Lance un script Python du dossier de LaunchBox. « -I » l'isole des modules voisins.</summary>
    public static Task<ResultatProgramme> LancerPythonAsync(
        string script,
        IEnumerable<string> arguments,
        Action<string>? surLigne = null
    )
    {
        return LancerAsync("python.exe", ["-I", script, .. arguments], surLigne);
    }

    static Process Demarrer(ProcessStartInfo infos)
    {
        try
        {
            return Process.Start(infos)!;
        }
        catch (Win32Exception)
        {
            throw new ProblemeException($"{infos.FileName} est introuvable sur ce PC.");
        }
    }
}
