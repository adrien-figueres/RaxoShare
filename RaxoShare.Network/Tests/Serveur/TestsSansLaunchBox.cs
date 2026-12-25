using Microsoft.Extensions.Logging.Abstractions;
using RaxoShare.Commun;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

/// <summary>Bibliothèque construite à partir des seuls dossiers, sans aucune fiche LaunchBox.</summary>
public sealed class TestsSansLaunchBox : IDisposable
{
    readonly string _dossier = Directory.CreateTempSubdirectory("raxo-roms-").FullName;
    readonly ConfigurationServeur _config;
    readonly Bibliotheque _bibliotheque;

    public TestsSansLaunchBox()
    {
        _config = new ConfigurationServeur(Path.Combine(_dossier, "data"), Path.Combine(_dossier, "lib"));
        _bibliotheque = new Bibliotheque(_config, NullLogger<Bibliotheque>.Instance);
    }

    public void Dispose()
    {
        Directory.Delete(_dossier, true);
    }

    void Ecrire(string relatif, string texte = "x")
    {
        var chemin = Path.Combine(_dossier, "lib", relatif);

        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
        File.WriteAllText(chemin, texte);
    }

    ManifesteJeu Jeu(string titre)
    {
        return Assert.Single(_bibliotheque.Get().Games.Values, jeu => jeu.Game.Title == titre);
    }

    List<string> Titres()
    {
        return _bibliotheque.Get().Catalog.Games.Select(jeu => jeu.Title).Order().ToList();
    }

    [Fact]
    public void Un_emulateur_et_ses_jeux_sont_reconnus()
    {
        Ecrire("Emulateurs/pcsx2/pcsx2-qt.exe");
        Ecrire("Emulateurs/pcsx2/Roms/Jeu Un (Europe).iso");
        Ecrire("Emulateurs/pcsx2/Roms/notes.txt");

        var jeu = Jeu("Jeu Un");

        Assert.Equal("Sony Playstation 2", jeu.Game.Platform);
        Assert.Equal("Emulateurs/pcsx2/Roms/Jeu Un (Europe).iso", jeu.MainFile);
        Assert.Equal("Emulateurs/pcsx2/pcsx2-qt.exe", jeu.Launch!.Exe);
        Assert.Equal("-batch -fullscreen", jeu.Launch.Arguments);
        Assert.Equal("PCSX2", Assert.Single(_bibliotheque.Get().Catalog.Emulators).Title);
        Assert.Single(Titres());
    }

    [Theory]
    [InlineData("Emulateurs/Roms/PS2/Jeu.iso", "Sony Playstation 2")]
    [InlineData("Emulateurs/Roms/Super Nintendo/Jeu.zip", "Super Nintendo Entertainment System")]
    [InlineData("Emulateurs/Mega-Drive/Jeu.md", "Sega Genesis")]
    [InlineData("Emulateurs/Dolphin/Roms/Wii/Jeu.iso", "Nintendo Wii")]
    [InlineData("Emulateurs/Roms/Jeu.nes", "Nintendo Entertainment System")]
    [InlineData("Emulateurs/Roms/Jeu/PS3_GAME/USRDIR/EBOOT.BIN", "Sony Playstation 3")]
    public void La_console_vient_du_dossier_ou_de_l_extension(string fichier, string console)
    {
        Ecrire(fichier);

        Assert.Equal(console, Jeu("Jeu").Game.Platform);
    }

    [Theory]
    [InlineData("Emulateurs/Roms/Jeu.iso")]
    [InlineData("Emulateurs/Roms/Jeu.zip")]
    [InlineData("Emulateurs/Inconnu/Jeu.nes")]
    public void Un_fichier_ambigu_n_est_pas_propose(string fichier)
    {
        Ecrire(fichier);

        Assert.Empty(Titres());
    }

    [Fact]
    public void Un_jeu_sur_plusieurs_disques_n_apparait_qu_une_fois()
    {
        Ecrire("Emulateurs/Roms/PS1/Grand Jeu/Grand Jeu.m3u", "Grand Jeu (Disc 1).cue\nGrand Jeu (Disc 2).cue");

        foreach (var disque in new[] { "1", "2" })
        {
            Ecrire(
                $"Emulateurs/Roms/PS1/Grand Jeu/Grand Jeu (Disc {disque}).cue",
                $"FILE \"Grand Jeu (Disc {disque}).bin\" BINARY"
            );
            Ecrire($"Emulateurs/Roms/PS1/Grand Jeu/Grand Jeu (Disc {disque}).bin");
        }

        var jeu = Jeu("Grand Jeu");

        Assert.EndsWith(".m3u", jeu.MainFile);
        Assert.Equal(5, jeu.Files.Count);
        Assert.Single(Titres());
    }

    [Fact]
    public void Un_jeu_d_un_dossier_de_console_n_emporte_pas_ses_voisins()
    {
        Ecrire("Emulateurs/Dolphin/Dolphin.exe");
        Ecrire("Emulateurs/Dolphin/Roms/Wii/Un.iso");
        Ecrire("Emulateurs/Dolphin/Roms/Wii/Deux.iso");

        Assert.Single(Jeu("Un").Files);
        Assert.Equal(["Deux", "Un"], Titres());
    }

    [Fact]
    public void Les_mises_a_jour_ne_sont_pas_des_jeux()
    {
        Ecrire("Emulateurs/Eden/eden.exe");
        Ecrire("Emulateurs/Eden/Roms/Course [0100152000022000][v0].nsp");
        Ecrire("Emulateurs/Eden/Roms/Course [0100152000022800][v1507328].nsp");
        Ecrire("Emulateurs/Eden/Roms/Course - Pack 1 (DLC) (eShop).nsp");

        Assert.Equal(["Course"], Titres());
    }

    [Fact]
    public void Une_archive_est_extraite_sauf_pour_l_arcade()
    {
        Ecrire("Emulateurs/Azahar/azahar.exe");
        Ecrire("Emulateurs/Azahar/Roms/Portable.zip");
        Ecrire("Emulateurs/Mame/mame.exe");
        Ecrire("Emulateurs/Mame/roms/borne.zip");

        Assert.True(Jeu("Portable").Launch!.AutoExtract);
        Assert.False(Jeu("borne").Launch!.AutoExtract);
    }

    [Fact]
    public void Une_fiche_LaunchBox_garde_la_priorite()
    {
        Ecrire("Emulateurs/pcsx2/pcsx2-qt.exe");
        Ecrire("Emulateurs/pcsx2/Roms/connu.iso");
        Ecrire("Emulateurs/pcsx2/Roms/nouveau.iso");
        Ecrire(
            "Launchbox/Data/Platforms/Sony Playstation 2.xml",
            @"<LaunchBox><Game><ID>FICHE</ID><Title>Titre de la fiche</Title><ApplicationPath>..\Emulateurs\pcsx2\Roms\connu.iso</ApplicationPath></Game></LaunchBox>"
        );

        Assert.Equal("fiche", Jeu("Titre de la fiche").Game.Id);
        Assert.Equal(["nouveau", "Titre de la fiche"], Titres());
    }

    [Fact]
    public async Task Un_nouveau_jeu_apparait_sans_changer_les_autres()
    {
        Ecrire("Emulateurs/Roms/PS2/Un.iso");
        var id = Jeu("Un").Game.Id;

        Ecrire("Emulateurs/Roms/PS2/Deux.iso");
        Directory.SetLastWriteTimeUtc(Path.Combine(_dossier, "lib/Emulateurs/Roms"), DateTime.UtcNow.AddMinutes(1));

        _bibliotheque.Get();
        await _bibliotheque.AttendreActualisationAsync();

        Assert.Equal(["Deux", "Un"], Titres());
        Assert.Equal(id, Jeu("Un").Game.Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("pcsx2/Roms")]
    public void Un_dossier_reserve_ne_rejoint_pas_la_bibliotheque(string sousDossier)
    {
        Ecrire("Emulateurs/pcsx2/pcsx2-qt.exe");
        Ecrire("Emulateurs/pcsx2/Roms/Jeu.iso");
        Assert.Single(Titres());

        var partage = _config.DossiersPartages.Single(connu => connu.Id == Emplacements.Emulators);

        if (sousDossier == "")
        {
            partage = partage with { Read = Roles.Admin };
        }
        else
        {
            var regle = new RegleDroits(TypesBeneficiaire.Role, Roles.Admin, DroitsDossier.Lecture);
            partage = partage with { Rights = [new ReglesDossier(sousDossier, [regle])] };
        }

        _config.Update(donnees => donnees with { Shares = [partage] });

        Assert.Empty(Titres());
    }

    [Fact]
    public void Sans_dossier_de_jeux_le_probleme_est_explique()
    {
        var erreur = Assert.Throws<RefusException>(() => _bibliotheque.Get());

        Assert.Contains("émulateurs", erreur.Message);
    }

    [Fact]
    public void Des_fiches_choisies_puis_disparues_ne_vident_pas_le_catalogue()
    {
        Ecrire("Emulateurs/Roms/PS2/Un.iso");
        _config.SetPlace(Emplacements.LaunchBox, Path.Combine(_dossier, "debranche"));

        Assert.Throws<RefusException>(() => _bibliotheque.Get());
    }

    [Fact]
    public void Le_backoffice_ne_signale_pas_l_absence_de_LaunchBox()
    {
        Ecrire("Emulateurs/Roms/PS2/Un.iso");

        var emplacement = _config.List().Single(connu => connu.Id == Emplacements.LaunchBox);

        Assert.Null(emplacement.Problem);
    }

    [Theory]
    [InlineData("Legend of Zelda, The - Link (Europe) [!]", "The Legend of Zelda - Link")]
    [InlineData("Grand Theft Auto_ Liberty City [ULES00182]", "Grand Theft Auto: Liberty City")]
    [InlineData("NEW.SUPER.JEU", "NEW SUPER JEU")]
    [InlineData("Super Bros. 3", "Super Bros. 3")]
    [InlineData("Jeu (Disc 2)", "Jeu (disque 2)")]
    public void Les_titres_sont_nettoyes(string nom, string titre)
    {
        Assert.Equal(titre, ChercheurRoms.Titre(nom, true));
    }
}
