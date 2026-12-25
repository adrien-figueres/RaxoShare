using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.Network.Tests;

/// <summary>Jeux déjà présents dans le dossier des émulateurs du PC, comme après un import RomStation.</summary>
public class TestsJeuxSurPlace(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    string Nouveau(string nom)
    {
        return Path.Combine(essai.Dir, "sur-place", Guid.NewGuid().ToString("n"), nom);
    }

    /// <summary>Copie du dossier des émulateurs partagé : les tests peuvent y effacer des fichiers.</summary>
    string CopierEmulateurs()
    {
        var source = Path.Combine(essai.Dir, "lib", "Emulateurs");
        var copie = Nouveau("Emulateurs");

        foreach (var fichier in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(copie, Path.GetRelativePath(source, fichier));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(fichier, destination);
        }

        return copie;
    }

    static async Task AttendreQue(Func<bool> termine)
    {
        for (var i = 0; i < 300 && !termine(); i++)
        {
            await Task.Delay(100);
        }

        Assert.True(termine(), "délai dépassé");
    }

    [Fact]
    public async Task Un_jeu_importe_est_installe_sans_copie_et_reste_connu()
    {
        var racine = Nouveau("racine");
        var emulateurs = CopierEmulateurs();
        using var serveur = essai.Connect("pc-sur-place", out _);
        var catalogue = await serveur.CatalogAsync();

        using (var jeux = new GestionnaireJeux(serveur, racine))
        {
            await jeux.FindInPlaceAsync(catalogue.Games, emulateurs);

            Assert.True(jeux.IsInstalled("cue"));
            Assert.True(jeux.IsInPlace("zip"));
            Assert.False(Directory.Exists(Path.Combine(racine, "Emulateurs")));
        }

        // Retrouvé après un redémarrage, même sans serveur.
        using var relance = new GestionnaireJeux(serveur, racine);
        var lancement = relance.Prepare("cue");
        Assert.Equal(Path.Combine(emulateurs, "Emu", "emu.exe"), Path.GetFullPath(lancement.FileName));
        Assert.Contains(emulateurs, lancement.Arguments);
    }

    [Fact]
    public async Task Desinstaller_ou_reinstaller_ne_touche_pas_aux_originaux()
    {
        var emulateurs = CopierEmulateurs();
        using var serveur = essai.Connect("pc-originaux", out _);
        using var jeux = new GestionnaireJeux(serveur, Nouveau("racine"));
        await jeux.FindInPlaceAsync((await serveur.CatalogAsync()).Games, emulateurs);
        var avant = Directory.GetFiles(emulateurs, "*", SearchOption.AllDirectories);

        jeux.Uninstall("cue");
        await AttendreQue(() => jeux.State().Jobs.Any(tache => tache.State == EtatsTache.Failed));
        Assert.True(jeux.IsInstalled("cue"));

        jeux.Install("zip", "Jeu zip");
        await AttendreQue(() => jeux.State().Jobs.Any(tache => tache.State == EtatsTache.Done));
        Assert.True(jeux.IsInPlace("zip"));

        Assert.Equal(avant, Directory.GetFiles(emulateurs, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Un_jeu_efface_redevient_a_installer_et_est_alors_copie_a_part()
    {
        var racine = Nouveau("racine");
        var emulateurs = CopierEmulateurs();
        using var serveur = essai.Connect("pc-efface", out _);
        var catalogue = await serveur.CatalogAsync();
        using var jeux = new GestionnaireJeux(serveur, racine);
        await jeux.FindInPlaceAsync(catalogue.Games, emulateurs);

        var rom = Path.Combine(emulateurs, "Emu", "Roms", "jeu.zip");
        File.Delete(rom);
        await jeux.FindInPlaceAsync(catalogue.Games, emulateurs);
        Assert.False(jeux.IsInstalled("zip"));
        Assert.True(jeux.IsInstalled("cue"));

        jeux.Install("zip", "Jeu zip");
        await AttendreQue(() => jeux.IsInstalled("zip"));
        Assert.False(jeux.IsInPlace("zip"));
        Assert.False(File.Exists(rom));
        Assert.True(File.Exists(Path.Combine(racine, "Emulateurs", "Emu", "Roms", "jeu.zip")));
    }

    [Fact]
    public async Task Un_jeu_incomplet_ou_deja_copie_n_est_pas_repris_sur_place()
    {
        var emulateurs = CopierEmulateurs();
        File.WriteAllText(Path.Combine(emulateurs, "Emu", "Roms", "Disque", "jeu piste.bin"), "incomplet");
        using var serveur = essai.Connect("pc-incomplet", out _);
        using var jeux = new GestionnaireJeux(serveur, Nouveau("racine"));

        jeux.Install("zip", "Jeu zip");
        await AttendreQue(() => jeux.IsInstalled("zip") && jeux.ActiveJob("zip") is null);
        await jeux.FindInPlaceAsync((await serveur.CatalogAsync()).Games, emulateurs);

        Assert.False(jeux.IsInstalled("cue"));
        Assert.False(jeux.IsInPlace("zip"));
    }
}
