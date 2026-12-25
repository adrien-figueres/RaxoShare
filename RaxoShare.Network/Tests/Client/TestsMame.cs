using RaxoShare.Commun;
using RaxoShare.Network.Client;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

/// <summary>Jeux d'arcade décrits par LaunchBox et joués avec le MAME du dossier des émulateurs.</summary>
public class TestsMame(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    void Ecrire(string relatif, string texte)
    {
        var chemin = Path.Combine(essai.Dir, "lib", relatif);
        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
        File.WriteAllText(chemin, texte);
    }

    void EcrireBibliotheque()
    {
        Ecrire("Emulateurs/Mame/mame.exe", "MZ");
        Ecrire("Emulateurs/Mame/roms/mslug.zip", "jeu");
        Ecrire("Emulateurs/Mame/roms/neogeo.zip", "bios");
        Ecrire("Emulateurs/Mame/roms/pacman.zip", "autre jeu");

        Ecrire(
            "Launchbox/Data/Emulators.xml",
            """
            <LaunchBox>
              <Emulator><ID>M</ID><Title>MAME</Title><ApplicationPath>..\Emulateurs\Mame\mame.exe</ApplicationPath></Emulator>
              <EmulatorPlatform><Emulator>M</Emulator><Platform>Arcade</Platform><CommandLine>-skip_gameinfo</CommandLine><Default>true</Default><AutoExtract>false</AutoExtract></EmulatorPlatform>
            </LaunchBox>
            """
        );

        Ecrire(
            "Launchbox/Data/Platforms/Arcade.xml",
            """
            <LaunchBox>
              <Game><ID>SLUG</ID><Title>Metal Slug</Title><Platform>Arcade</Platform><Emulator>M</Emulator><ApplicationPath>..\Emulateurs\Mame\Roms\mslug.zip</ApplicationPath></Game>
            </LaunchBox>
            """
        );
    }

    [Fact]
    public async Task Arcade_game_comes_with_its_bios_and_starts_by_name()
    {
        EcrireBibliotheque();

        var connus = new Dictionary<string, JeuArcade>
        {
            ["mslug"] = new("Metal Slug", "1996", "Nazca", ["neogeo"], true),
        };

        essai.Reload<GestionnaireEmulateurs>("_connus", connus);

        using var serveur = essai.Connect("arcade", out _);
        var manifeste = await serveur.GameAsync("slug");

        var noms = manifeste
            .Files
            .Select(fichier => Path.GetFileName(fichier.Path))
            .Order();

        Assert.Equal(["mslug.zip", "neogeo.zip"], noms);

        var racine = Path.Combine(essai.Dir, "pc arcade");
        using var jeux = new GestionnaireJeux(serveur, racine);
        jeux.Install("slug", "Metal Slug");

        for (var essaiCourant = 0; essaiCourant < 300 && !jeux.IsInstalled("slug"); essaiCourant++)
        {
            await Task.Delay(100);
        }

        var debut = jeux.Prepare("slug");
        var arguments = debut.Arguments.Replace('/', Path.DirectorySeparatorChar);
        var roms = Path.GetDirectoryName(Path.Combine(racine, manifeste.MainFile))!;

        Assert.EndsWith("mame.exe", debut.FileName);

        Assert.Equal(
            $"-skip_gameinfo -rompath \"{roms.Replace('/', Path.DirectorySeparatorChar)}\" \"mslug\"",
            arguments
        );
    }
}
