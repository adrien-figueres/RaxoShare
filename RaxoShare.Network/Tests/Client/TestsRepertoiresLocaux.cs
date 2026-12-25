using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.Network.Tests;

public class TestsRepertoiresLocaux(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    string Nouveau(string nom) => Path.Combine(essai.Dir, "dossiers", Guid.NewGuid().ToString("n"), nom);

    static async Task AttendreQue(Func<bool> termine)
    {
        for (var i = 0; i < 300 && !termine(); i++)
        {
            await Task.Delay(100);
        }

        Assert.True(termine(), "délai dépassé");
    }

    [Fact]
    public async Task Games_emulators_and_cache_go_to_their_own_folders_and_survive_a_change()
    {
        var racine = Nouveau("racine");
        var roms = Nouveau("roms");
        var emulateurs = Nouveau("emus");
        var cache = Nouveau("cache");
        var autresRoms = Nouveau("roms2");
        using var serveur = essai.Connect("pc-dossiers", out _);

        var choisis = new Dictionary<string, string>
        {
            [RepertoiresLocaux.Games] = roms,
            [RepertoiresLocaux.Emulators] = emulateurs,
            [RepertoiresLocaux.Cache] = cache,
        };

        using (var jeux = new GestionnaireJeux(serveur, new RepertoiresLocaux(racine, choisis)))
        {
            jeux.Install("cue", "Jeu");
            await AttendreQue(() => jeux.IsInstalled("cue"));
            Assert.True(File.Exists(Path.Combine(roms, "Emu/Roms/Disque/jeu piste.bin")));
            Assert.True(File.Exists(Path.Combine(emulateurs, "Emu/emu.exe")));
            Assert.False(Directory.Exists(Path.Combine(racine, "Emulateurs")));

            jeux.Folders = new(
                racine,
                new Dictionary<string, string>(choisis) { [RepertoiresLocaux.Games] = autresRoms }
            );

            jeux.Install("zip", "Jeu zip");
            await AttendreQue(() => jeux.IsInstalled("zip"));
            Assert.NotEmpty(Directory.GetFiles(autresRoms, "*.zip", SearchOption.AllDirectories));
            Assert.Contains(cache, jeux.Prepare("zip").Arguments);
        }

        // Après un redémarrage revenu aux réglages d'origine, tout est retrouvé là où il a été installé.
        using var relance = new GestionnaireJeux(serveur, racine);
        Assert.Contains(roms, relance.Prepare("cue").Arguments);
        Assert.StartsWith(emulateurs, relance.Prepare("cue").FileName);
        Assert.Contains(cache, relance.Prepare("zip").Arguments);
        Directory.Delete(cache, true);
        Assert.Contains(Path.Combine(racine, "Cache"), relance.Prepare("zip").Arguments);
        relance.Uninstall("cue");
        await AttendreQue(() => !relance.IsInstalled("cue"));
        Assert.Empty(Directory.EnumerateFileSystemEntries(roms));
        Assert.True(File.Exists(Path.Combine(emulateurs, "Emu/emu.exe")));
    }

    [Fact]
    public async Task Games_already_installed_before_the_change_still_work()
    {
        var racine = Nouveau("racine");
        using var serveur = essai.Connect("pc-ancien", out _);
        using var jeux = new GestionnaireJeux(serveur, racine);
        jeux.Install("cue", "Jeu");
        await AttendreQue(() => jeux.IsInstalled("cue"));

        jeux.Folders = new(
            racine,
            new Dictionary<string, string>
            {
                [RepertoiresLocaux.Games] = Nouveau("roms"),
                [RepertoiresLocaux.Emulators] = Nouveau("emus"),
            }
        );

        Assert.Contains(
            Path.Combine(racine, "Emulateurs"),
            jeux.Prepare("cue").Arguments.Replace('/', Path.DirectorySeparatorChar)
        );

        jeux.Uninstall("cue");
        await AttendreQue(() => !jeux.IsInstalled("cue"));
        Assert.False(Directory.Exists(Path.Combine(racine, "Emulateurs/Emu/Roms/Disque")));
    }

    [Fact]
    public void A_folder_already_in_use_is_never_mixed_with_installed_games()
    {
        var racine = Nouveau("racine");
        var personnel = Nouveau("mes roms");
        var vide = Nouveau("vide");
        Directory.CreateDirectory(personnel);
        File.WriteAllText(Path.Combine(personnel, "original.rom"), "x");
        var repertoires = new RepertoiresLocaux(racine);
        var retenu = repertoires.Prepare(RepertoiresLocaux.Games, personnel);
        Assert.Equal(personnel, Path.GetDirectoryName(retenu));
        Assert.Equal(vide, repertoires.Prepare(RepertoiresLocaux.Games, vide));
        // Un fichier copié n'écrase ni n'efface rien.
        Assert.Equal(personnel, repertoires.Prepare(RepertoiresLocaux.Images, personnel));
        // Choisir de nouveau le même répertoire ne crée pas de sous-dossier dans le sous-dossier.
        File.WriteAllText(Path.Combine(retenu, "jeu.rom"), "x");
        Assert.Equal(retenu, repertoires.Prepare(RepertoiresLocaux.Games, retenu));
        Assert.Equal(retenu, repertoires.Prepare(RepertoiresLocaux.Games, personnel));
        Assert.Equal(personnel, Path.GetDirectoryName(RepertoiresLocaux.PrepareRoot(personnel)));
        Assert.Throws<ArgumentException>(() => repertoires.Prepare(RepertoiresLocaux.Games, "Jeux"));
    }

    [Fact]
    public void Every_kind_has_a_folder_and_defaults_can_be_restored()
    {
        var racine = Nouveau("racine");
        var repertoires = new RepertoiresLocaux(racine);
        Assert.Equal(racine, repertoires.For(RepertoiresLocaux.Games));
        Assert.Equal(Path.Combine(racine, "Captures"), repertoires.For(RepertoiresLocaux.Captures));
        // Sans choix, les fichiers copiés vont toujours dans Téléchargements.
        Assert.EndsWith(Path.Combine("Downloads", "RaxoShare"), repertoires.ForItem(TypesElement.Video));

        var tout = new RepertoiresLocaux(racine, repertoires.Everything(Nouveau("tout")));

        Assert.Equal(
            RepertoiresLocaux.All.Length,
            RepertoiresLocaux.All.Select(type => tout.For(type.Id)).Distinct().Count()
        );

        Assert.Equal(tout.For(RepertoiresLocaux.Videos), tout.ForItem(TypesElement.Video));
        Assert.Equal(tout.For(RepertoiresLocaux.Documents), tout.ForItem(TypesElement.Archive));
        var un = repertoires.With(RepertoiresLocaux.Music, Nouveau("musique"));
        Assert.Single(un!);
        Assert.Null(new RepertoiresLocaux(racine, un).With(RepertoiresLocaux.Music, null));
        Assert.True(RepertoiresLocaux.Space(Path.Combine(racine, "pas", "encore")).Total > 0);
    }

    [Fact]
    public void Chosen_folders_are_saved()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var fichier = Path.Combine(essai.Dir, "reglages-dossiers.dat");

        var reglages = new ReglagesLauncher("https://x/", null, "j", @"D:\Jeux")
        {
            Folders = new() { [RepertoiresLocaux.Videos] = @"E:\Films" },
        };

        reglages.Save(fichier);
        Assert.Equal(@"E:\Films", ReglagesLauncher.Load(fichier)!.Paths.For(RepertoiresLocaux.Videos));
    }
}
