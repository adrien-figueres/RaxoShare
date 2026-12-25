using System.Text;
using System.Text.RegularExpressions;

namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>
/// Range les jeux téléchargés par RomStation, puis importe émulateurs, jeux et images dans LaunchBox, avec
/// Import-Emulateurs.ps1.
/// </summary>
public sealed partial class MiseAJourLaunchBox(DossiersImport dossiers)
{
    /// <summary>redemarrer : fermer LaunchBox pendant l'import, puis le rouvrir. Renvoie le bilan à afficher.</summary>
    public async Task<string> LancerAsync(bool redemarrer, Action<string> surLigne)
    {
        var options =
            $"-LaunchBoxDir {Citer(dossiers.LaunchBox)} -EmulatorsDir {Citer(dossiers.Emulateurs)} "
            + $"-RomStationDir {Citer(dossiers.RomStation)}";

        if (redemarrer)
        {
            options += " -CloseLaunchBox -StartLaunchBox";
        }

        var commande =
            "$ProgressPreference = 'SilentlyContinue'; "
            + "[Console]::OutputEncoding = [Text.Encoding]::UTF8; "
            + $"& {Citer(dossiers.Script("Import-Emulateurs.ps1"))} {options}";

        string[] arguments =
        [
            "-NoProfile",
            "-ExecutionPolicy",
            "Bypass",
            "-OutputFormat",
            "Text",
            "-EncodedCommand",
            Convert.ToBase64String(Encoding.Unicode.GetBytes(commande)),
        ];

        var resultat = await ExecuteurProgramme.LancerAsync("powershell.exe", arguments, surLigne);

        if (resultat.Code != 0)
        {
            throw new ProblemeException($"La mise à jour a échoué : {resultat.Erreurs}");
        }

        var bilan = Bilan().Match(string.Join('\n', resultat.Lignes));
        var message = "LaunchBox est à jour.";

        if (bilan.Success)
        {
            message += $" Jeux ajoutés : {bilan.Groups[1].Value}. Jeux retirés : {bilan.Groups[2].Value}.";
        }

        var nonRanges = resultat
            .Lignes
            .Select(ligne => NonRange().Match(ligne))
            .Where(trouve => trouve.Success)
            .Select(trouve => trouve.Groups[1].Value)
            .ToList();

        if (nonRanges.Count > 0)
        {
            message += "\nRestés dans RomStation :\n" + string.Join('\n', nonRanges);
        }

        return message;
    }

    /// <summary>Chaîne PowerShell entre apostrophes : rien n'y est interprété.</summary>
    static string Citer(string texte)
    {
        return "'" + texte.Replace("'", "''") + "'";
    }

    [GeneratedRegex(@"Jeux ajoutés : (\d+) \| Jeux retirés : (\d+)")]
    private static partial Regex Bilan();

    /// <summary>« Titre - 1234 : raison », écrit par Ranger-RomStation.py.</summary>
    [GeneratedRegex(@"^   - (.+ - \d+ : .+)$")]
    private static partial Regex NonRange();
}
