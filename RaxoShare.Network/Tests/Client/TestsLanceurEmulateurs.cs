using System.IO.Compression;
using System.Text.Json;
using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.Network.Tests;

public class TestsLanceurEmulateurs(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    static void Ecrire(string fichier, string texte)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(fichier)!);
        File.WriteAllText(fichier, texte);
    }

    /// <summary>Place un faux émulateur sur le serveur d'essai, comme s'il venait d'être installé.</summary>
    void Simuler(string id, string executable)
    {
        var dossier = Path.Combine(essai.Dir, "data", "emulateurs");
        var zip = Path.Combine(dossier, $"{id}-1.0.paquet");

        if (!File.Exists(zip))
        {
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                using (var sortie = new StreamWriter(archive.CreateEntry("app/" + executable).Open()))
                {
                    sortie.Write("MZ");
                }
            }
        }

        var index = Path.Combine(dossier, "index.json");
        Dictionary<string, EmulateurInstalle> tous;

        if (File.Exists(index))
        {
            tous = JsonSerializer.Deserialize<Dictionary<string, EmulateurInstalle>>(File.ReadAllText(index))!;
        }
        else
        {
            tous = [];
        }

        tous[id] = new(
            id,
            id,
            "1.0",
            new FileInfo(zip).Length,
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(zip))),
            "app/" + executable
        );

        essai.Reload<RaxoShare.Network.Serveur.GestionnaireEmulateurs>("_installes", tous);
    }

    [Fact]
    public async Task Dos_game_is_copied_locked_in_and_keeps_its_saves()
    {
        Simuler(IdentifiantsEmulateurs.DosBox, "dosbox.exe");
        using var serveur = essai.Connect("dos", out _);

        var id = (
            await serveur.CreateShareAsync(
                new(
                    "DOS",
                    "",
                    TypesRepertoire.Games,
                    ApparencesRepertoire.Box,
                    Roles.Member,
                    Roles.Admin,
                    null,
                    IdentifiantsEmulateurs.DosBox
                )
            )
        ).Path;

        var depart = (await serveur.AdminSharesAsync()).Single(repertoire => repertoire.Id == id).Path;
        Ecrire(Path.Combine(depart, "Mon Jeu", "SETUP.EXE"), "MZ");
        Ecrire(Path.Combine(depart, "Mon Jeu", "JEU.EXE"), "MZ");
        Ecrire(Path.Combine(depart, "Mon Jeu", "programme trop long.exe"), "MZ");
        Ecrire(Path.Combine(depart, "Mon Jeu", "A&B.BAT"), "x");
        Ecrire(Path.Combine(depart, "Mon Jeu", "WIN.EXE"), "MZ" + new string('\0', 58) + "\x40\0\0\0PE\0\0");
        Ecrire(Path.Combine(depart, "Mon Jeu", "SAVE.DAT"), "neuf");
        var racine = Path.Combine(essai.Dir, "pc dos");
        var lanceur = new LanceurEmulateurs(serveur, racine);
        var jeu = await lanceur.InstallAsync(id, "Mon Jeu", new Progress<EtapeCopie>(), default);
        Assert.Equal(["JEU.EXE", "SETUP.EXE"], lanceur.Programs(jeu)); // ni nom long, ni caractère spécial, ni programme Windows
        var enregistrer = Path.Combine(racine, "Repertoires", id, "Mon Jeu", "SAVE.DAT");
        File.WriteAllText(enregistrer, "ma partie");
        await lanceur.InstallAsync(id, "Mon Jeu", new Progress<EtapeCopie>(), default);
        Assert.Equal("ma partie", File.ReadAllText(enregistrer));

        var cle = LanceurEmulateurs.Key(id, "Mon Jeu");
        var args = new LanceurEmulateurs(serveur, racine).Prepare(cle).ArgumentList.ToList();

        var commandes = args
            .Index()
            .Where(argument => argument.Item == "-c")
            .Select(argument => args[argument.Index + 1])
            .ToList();

        Assert.Equal(
            [
                $"mount c \"{Path.Combine(racine, "Repertoires", id, "Mon Jeu")}\"",
                "config -securemode",
                "c:",
                "JEU.EXE",
            ],
            commandes
        );

        Assert.Contains("--nolocalconf", args);
        lanceur.Remove(cle);
        Assert.False(Directory.Exists(Path.Combine(racine, "Repertoires", id, "Mon Jeu")));
        Assert.Throws<InvalidOperationException>(() => lanceur.Prepare(cle));
    }

    [Fact]
    public async Task Share_without_emulator_or_rights_gives_nothing()
    {
        using var serveur = essai.Connect("sans", out _);

        var id = (
            await serveur.CreateShareAsync(
                new("Sans", "", TypesRepertoire.Games, ApparencesRepertoire.Box, Roles.Admin, Roles.Admin)
            )
        ).Path;

        await Assert.ThrowsAsync<ErreurServeurException>(() => serveur.PlayPlanAsync(id, "x"));
        using var invite = new ConnexionServeur(essai.Address, essai.Fingerprint, essai.Store.Guest(new("PC")).Token);

        Assert.Equal(
            System.Net.HttpStatusCode.NotFound,
            (await Assert.ThrowsAsync<ErreurServeurException>(() => invite.PlayPlanAsync(id, "x"))).Status
        );
    }

    [Fact]
    public void LedBlinky_only_accepts_its_own_program()
    {
        var dossier = Path.Combine(essai.Dir, "led");
        Ecrire(Path.Combine(dossier, "LEDBlinky.exe"), "MZ");
        Ecrire(Path.Combine(dossier, "autre.exe"), "MZ");
        Assert.Equal(Path.Combine(dossier, "LEDBlinky.exe"), LedBlinky.Check(dossier));
        Assert.Throws<ArgumentException>(() => LedBlinky.Check(Path.Combine(dossier, "autre.exe")));
        Assert.Throws<ArgumentException>(() => LedBlinky.Check(@"LEDBlinky.exe"));
        Assert.Throws<ArgumentException>(() => LedBlinky.Check(Path.Combine(dossier, "absent", "LEDBlinky.exe")));
        // Un programme qui ne démarre pas prévient une seule fois et ne bloque pas le jeu.
        var dits = new List<string>();
        using var led = new LedBlinky(Path.Combine(dossier, "reglage.json"), dits.Add);
        led.Playing("a", "pacman", "MAME");
        Assert.Empty(dits);
        led.Set(true, dossier);
        led.Playing("a", "pacman", "MAME");
        led.Playing(null, "", "");
        Assert.Single(dits);
    }
}
