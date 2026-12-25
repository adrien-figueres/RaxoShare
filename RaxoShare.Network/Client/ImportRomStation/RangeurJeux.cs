using System.Text.Json;

namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Reconnaît et range les jeux avec Ranger-RomStation.py, le même script que la surveillance RomStation.</summary>
public sealed class RangeurJeux(DossiersImport dossiers)
{
    const string Avancement = "@avancement ";
    const string Probleme = "@probleme ";
    const string Termine = "@termine ";

    public async Task<List<JeuDetecte>> DetecterAsync(IEnumerable<string> fichiers)
    {
        var liste = new ListeJeux<string>([.. fichiers]);
        var resultat = await LancerAsync("--detecter", liste, [], null);

        return JsonSerializer.Deserialize<ListeJeux<JeuDetecte>>(resultat.Lignes[^1])!.Jeux;
    }

    /// <summary>surAvancement reçoit le pourcentage de la copie en cours, surEtape ce qui est en train d'être fait.</summary>
    public async Task<BilanRangement> RangerAsync(
        IEnumerable<JeuDetecte> jeux,
        bool garderOriginaux,
        Action<int> surAvancement,
        Action<string> surEtape
    )
    {
        void LireLigne(string ligne)
        {
            if (ligne.StartsWith(Avancement))
            {
                surAvancement(int.Parse(ligne[Avancement.Length..]));
            }
            else if (!ligne.StartsWith('@'))
            {
                surEtape(ligne.Trim());
            }
        }

        string[] options = [];

        if (garderOriginaux)
        {
            options = ["--copier"];
        }

        var resultat = await LancerAsync("--ajouter", new ListeJeux<JeuDetecte>([.. jeux]), options, LireLigne);

        var problemes = resultat
            .Lignes
            .Where(ligne => ligne.StartsWith(Probleme))
            .Select(ligne => ligne[Probleme.Length..])
            .ToList();

        var ranges = int.Parse(resultat.Lignes.Last(ligne => ligne.StartsWith(Termine))[Termine.Length..]);

        return new BilanRangement(ranges, problemes);
    }

    async Task<ResultatProgramme> LancerAsync<T>(
        string mode,
        ListeJeux<T> liste,
        string[] options,
        Action<string>? surLigne
    )
    {
        // La liste passe par un fichier : elle peut être trop longue pour une ligne de commande.
        var fichierListe = Path.GetTempFileName();

        try
        {
            await File.WriteAllTextAsync(fichierListe, JsonSerializer.Serialize(liste));

            string[] arguments =
            [
                "--config",
                dossiers.FichierEmulateurs,
                "--emulateurs",
                dossiers.Emulateurs,
                "--sevenzip",
                dossiers.SeptZip,
                mode,
                fichierListe,
                .. options,
            ];

            var script = dossiers.Script("Ranger-RomStation.py");
            var resultat = await ExecuteurProgramme.LancerPythonAsync(script, arguments, surLigne);

            if (resultat.Code != 0)
            {
                throw new ProblemeException($"Le script de rangement s'est arrêté : {resultat.Erreurs}");
            }

            return resultat;
        }
        finally
        {
            File.Delete(fichierListe);
        }
    }
}
