using System.Text;
using System.Text.RegularExpressions;

namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>
/// Range les émulateurs et les jeux téléchargés par RomStation, puis importe émulateurs, jeux et images dans LaunchBox, avec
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

        return message + ResumerRomStation(resultat.Lignes);
    }

    /// <summary>Émulateurs importés, puis ce qui est resté dans RomStation, d'après les lignes de Ranger-RomStation.py.</summary>
    public static string ResumerRomStation(IReadOnlyCollection<string> lignes)
    {
        var resume = "";
        var importes = Extraire(lignes, EmulateurImporte());
        var restes = Extraire(lignes, EmulateurNonImporte());
        restes.AddRange(Extraire(lignes, NonRange()));

        if (importes.Count > 0)
        {
            resume += "\nÉmulateurs importés :\n" + string.Join('\n', importes);
        }

        if (restes.Count > 0)
        {
            resume += "\nRestés dans RomStation :\n" + string.Join('\n', restes);
        }

        return resume;
    }

    static List<string> Extraire(IReadOnlyCollection<string> lignes, Regex modele)
    {
        return lignes
            .Select(ligne => modele.Match(ligne))
            .Where(trouve => trouve.Success)
            .Select(trouve => trouve.Groups[1].Value)
            .ToList();
    }

    /// <summary>Chaîne PowerShell entre apostrophes : rien n'y est interprété.</summary>
    static string Citer(string texte)
    {
        return "'" + texte.Replace("'", "''") + "'";
    }

    [GeneratedRegex(@"Jeux ajoutés : (\d+) \| Jeux retirés : (\d+)")]
    private static partial Regex Bilan();

    /// <summary>« Nestopia (Nintendo Entertainment System) ».</summary>
    [GeneratedRegex(@"^  émulateur importé : (.+)$")]
    private static partial Regex EmulateurImporte();

    /// <summary>« Titre (raison) », pour un émulateur inconnu ou encore en téléchargement.</summary>
    [GeneratedRegex(@"^  émulateur (?:non importé|en attente) : (.+)$")]
    private static partial Regex EmulateurNonImporte();

    /// <summary>« Titre - 1234 : raison », écrit par Ranger-RomStation.py.</summary>
    [GeneratedRegex(@"^   - (.+ - \d+ : .+)$")]
    private static partial Regex NonRange();
}
