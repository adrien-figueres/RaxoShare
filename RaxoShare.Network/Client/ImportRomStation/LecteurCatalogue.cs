using System.IO.Enumeration;
using System.Text.Json;

namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Lit une seule fois les émulateurs et consoles connus de LaunchBox.</summary>
public sealed class LecteurCatalogue(DossiersImport dossiers)
{
    CatalogueLaunchBox? _catalogue;

    public async Task<CatalogueLaunchBox> LireAsync()
    {
        if (_catalogue is not null)
        {
            return _catalogue;
        }

        var script = dossiers.Script("Emulateurs-Connus.py");
        var resultat = await ExecuteurProgramme.LancerPythonAsync(script, [dossiers.LaunchBox]);

        if (resultat.Code != 0)
        {
            throw new ProblemeException($"La base de LaunchBox est illisible : {resultat.Erreurs}");
        }

        _catalogue = JsonSerializer.Deserialize<CatalogueLaunchBox>(resultat.Lignes[^1]) ?? CatalogueLaunchBox.Vide;

        return _catalogue;
    }

    public static EmulateurConnu? Reconnaitre(CatalogueLaunchBox catalogue, string programme)
    {
        return catalogue.Emulateurs.FirstOrDefault(connu =>
            FileSystemName.MatchesSimpleExpression(connu.Programme, programme, ignoreCase: true)
        );
    }
}
