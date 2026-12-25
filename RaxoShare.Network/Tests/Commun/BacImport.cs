using RaxoShare.Network.Client.ImportRomStation;

namespace RaxoShare.Network.Tests;

/// <summary>Faux dossiers LaunchBox et Emulateurs dans un dossier temporaire, avec les vrais scripts.</summary>
public sealed class BacImport : IDisposable
{
    /// <summary>Les vrais scripts, absents de certains PC.</summary>
    public const string Scripts = @"E:\Launchbox";

    readonly string _racine = Directory.CreateTempSubdirectory("gestion-emulateurs-").FullName;

    public DossiersImport Dossiers { get; }
    public DepotEmulateurs Depot { get; }
    public GestionnaireEmulateurs Gestionnaire { get; }
    public RangeurJeux Rangeur { get; }

    public static readonly CatalogueLaunchBox Catalogue = new(
        [new("Arcade", true), new("Nintendo DS", false), new("Sega Dreamcast", false)],
        [
            new("FBNeo", "fbneo*.exe", true, false, false, [new("Arcade", "", [".zip"])]),
            new("Flycast", "flycast*.exe", false, false, true, [new("Sega Dreamcast", "-x", [".gdi", ".cdi"])]),
        ]
    );

    public BacImport()
    {
        Dossiers = new DossiersImport(Chemin("LaunchBox"), Chemin("Emulateurs"), Chemin("RomStation/games"), Scripts);
        Depot = new DepotEmulateurs(Dossiers);
        Gestionnaire = new GestionnaireEmulateurs(Dossiers, Depot, new FichesLaunchBox(Dossiers));
        Rangeur = new RangeurJeux(Dossiers);

        Ecrire("Emulateurs/Melon/melonDS.exe", "MZ");
        Ecrire("Emulateurs/Melon/Roms/ancien.nds", "jeu");

        Ecrire(
            "LaunchBox/Emulateurs.json",
            """
            {"Emulateurs": [{
              "Title": "melonDS", "Folder": "Melon", "Exe": "melonDS.exe", "CommandLine": "-f",
              "Platforms": ["Nintendo DS"], "Extensions": [".nds"], "Scanner": "Simple", "Archives": "Native",
              "Default": false
            }]}
            """
        );
    }

    public string Chemin(string relatif)
    {
        return Path.GetFullPath(Path.Combine(_racine, relatif));
    }

    public string Ecrire(string relatif, string texte)
    {
        var chemin = Chemin(relatif);
        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
        File.WriteAllText(chemin, texte);

        return chemin;
    }

    public NouvelEmulateur Preparer(string programme)
    {
        return Gestionnaire.Preparer(programme, Catalogue);
    }

    public void Dispose()
    {
        Directory.Delete(_racine, true);
    }
}
