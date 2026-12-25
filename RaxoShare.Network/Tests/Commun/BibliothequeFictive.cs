using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using RaxoShare.Commun;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

/// <summary>Fausse bibliothèque dans un dossier temporaire, avec deux jeux qui partagent un même disque.</summary>
sealed class BibliothequeFictive : IDisposable
{
    readonly string _dossier = Directory.CreateTempSubdirectory("raxo-contenu-").FullName;

    public ConfigurationServeur Config { get; }
    public Bibliotheque Bibliotheque { get; }
    public DossierJeuxPc DossierJeux { get; }
    public GestionnaireRepertoires Repertoires { get; }
    public GestionnaireContenu Contenu { get; }

    public BibliothequeFictive()
    {
        EcrireFiches();
        EcrireJeux();
        EcrireVisuels();

        var donnees = Chemin("../data");
        var visuels = new MagasinVisuels(donnees);
        Config = new ConfigurationServeur(donnees, Chemin(""));

        DossierJeux = new DossierJeuxPc(Config, new JaquettesDessinees(donnees), NullLogger<DossierJeuxPc>.Instance);
        Bibliotheque = new Bibliotheque(Config, NullLogger<Bibliotheque>.Instance, visuels, DossierJeux);
        Repertoires = new GestionnaireRepertoires(Config, visuels, null, Bibliotheque, DossierJeux);

        Contenu = new GestionnaireContenu(
            Config,
            Bibliotheque,
            DossierJeux,
            Repertoires,
            visuels,
            NullLogger<GestionnaireContenu>.Instance
        );
    }

    void EcrireFiches()
    {
        Ecrire(
            "Launchbox/Data/Emulators.xml",
            """
            <LaunchBox>
              <Emulator><ID>E</ID><Title>Emu</Title><ApplicationPath>..\Emulateurs\Emu\emu.exe</ApplicationPath></Emulator>
              <EmulatorPlatform><Emulator>E</Emulator><Platform>Console</Platform><Default>true</Default></EmulatorPlatform>
            </LaunchBox>
            """
        );

        var fiches =
            FicheJeu("A", "Alpha", @"Alpha\a.cue")
            + FicheJeu("B", "Beta", "b.rom")
            + FicheJeu("C", "Beta 2", "b.sav.rom")
            + FicheJeu("D", "Commun 1", "c1.m3u")
            + FicheJeu("F", "Commun 2", "c2.m3u");

        Ecrire("Launchbox/Data/Platforms/Console.xml", $"<LaunchBox>{fiches}</LaunchBox>");
    }

    static string FicheJeu(string id, string titre, string rom)
    {
        return $@"<Game><ID>{id}</ID><Title>{titre}</Title><Platform>Console</Platform><ApplicationPath>..\Emulateurs\Emu\Roms\{rom}</ApplicationPath></Game>";
    }

    void EcrireJeux()
    {
        Ecrire("Emulateurs/Emu/emu.exe");
        Ecrire("Emulateurs/Emu/lib/x.dll");
        Ecrire("Emulateurs/Emu/Roms/Alpha/a.cue");
        Ecrire("Emulateurs/Emu/Roms/Alpha/a.bin");
        Ecrire("Emulateurs/Emu/Roms/b.rom");
        Ecrire("Emulateurs/Emu/Roms/b.sav.rom");
        Ecrire("Emulateurs/Emu/Roms/c1.m3u", "disque.bin");
        Ecrire("Emulateurs/Emu/Roms/c2.m3u", "disque.bin");
        Ecrire("Emulateurs/Emu/Roms/disque.bin");
    }

    void EcrireVisuels()
    {
        Ecrire("Launchbox/Images/Console/Box - Front/Alpha-01.png");
        Ecrire("Launchbox/Images/Console/Fanart - Background/Japan/Alpha-02.jpg");
        Ecrire("Launchbox/Images/Console/Box - Front/Beta-01.png");
        Ecrire("Launchbox/Images/Console/Box - Front/Beta 2-01.png");
        Ecrire("Launchbox/Videos/Console/Alpha-01.mp4");
    }

    public string Chemin(string relatif)
    {
        return Path.GetFullPath(Path.Combine(_dossier, "lib", relatif));
    }

    public void Ecrire(string relatif, string texte = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Chemin(relatif))!);
        File.WriteAllText(Chemin(relatif), texte);
    }

    public void EcrireProgramme(string relatif)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Chemin(relatif))!);
        File.WriteAllBytes(Chemin(relatif), TestsJeuxPc.Exe());
    }

    public bool Existe(string relatif)
    {
        return Path.Exists(Chemin(relatif));
    }

    public List<string> Titres()
    {
        return Bibliotheque
            .Get()
            .Catalog.Games
            .Select(jeu => jeu.Title)
            .ToList();
    }

    public PlanSuppression Inventorier(bool avecVisuels, params string[] cles)
    {
        return Contenu.Plan(new DemandeSuppression([.. cles], avecVisuels));
    }

    public async Task SupprimerAsync(PlanSuppression inventaire)
    {
        await Contenu.Delete(new ConfirmationSuppression(inventaire.Token, GestionnaireContenu.MotDeConfirmation)).Fin;
    }

    public Task MasquerAsync(string cle)
    {
        return Contenu.HideAsync(new DemandeMasquage([cle], true));
    }

    public Task ReafficherAsync(string cle)
    {
        return Contenu.HideAsync(new DemandeMasquage([cle], false));
    }

    /// <summary>
    /// Crée un lien de dossier. Une jonction sous Windows, car elle ne demande aucun droit particulier.
    /// </summary>
    public async Task CreerLienAsync(string relatif, string cible)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(Chemin(relatif), Chemin(cible));
            return;
        }

        var commande = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Chemin(relatif)}\" \"{Chemin(cible)}\"")
        {
            CreateNoWindow = true,
        };

        using (var processus = Process.Start(commande)!)
        {
            await processus.WaitForExitAsync();
        }

        Assert.True(Directory.Exists(Chemin(relatif)));
    }

    public void Dispose()
    {
        Directory.Delete(_dossier, true);
    }
}
