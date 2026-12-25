using System.Buffers.Binary;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using RaxoShare.Commun;
using RaxoShare.Network.Client;
using RaxoShare.Network.Serveur;
using SkiaSharp;

namespace RaxoShare.Network.Tests;

public class TestsJeuxPc(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    // ---------- faux programmes Windows ----------
    static byte[] FabriquerBloc(string cle, ushort type, byte[] valeur, int longueurValeur, params byte[][] enfants)
    {
        var octets = new List<byte>(new byte[6]);
        octets.AddRange(Encoding.Unicode.GetBytes(cle + "\0"));

        void Aligner()
        {
            while (octets.Count % 4 != 0)
            {
                octets.Add(0);
            }
        }

        Aligner();
        octets.AddRange(valeur);

        foreach (var enfant in enfants)
        {
            Aligner();
            octets.AddRange(enfant);
        }

        var octetsCourants = octets.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(octetsCourants, (ushort)octetsCourants.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(octetsCourants.AsSpan(2), (ushort)longueurValeur);
        BinaryPrimitives.WriteUInt16LittleEndian(octetsCourants.AsSpan(4), type);
        return octetsCourants;
    }

    static byte[] Texte(string cle, string valeur) =>
        FabriquerBloc(cle, 1, Encoding.Unicode.GetBytes(valeur + "\0"), valeur.Length + 1);

    static byte[] Png(SKColor couleur)
    {
        using var image = new SKBitmap(64, 64);
        image.Erase(couleur);
        using var donnees = image.Encode(SKEncodedImageFormat.Png, 100);
        return donnees.ToArray();
    }

    /// <summary>Programme minimal, avec un vrai arbre de ressources : version et icône PNG.</summary>
    internal static byte[] Exe(
        string? produit = null,
        string? editeur = null,
        SKColor? icone = null,
        bool console = false,
        int taille = 4096
    )
    {
        var reponse = new List<byte>();

        void AjouterRepertoire(params (uint Id, uint To)[] entrees)
        {
            reponse.AddRange(new byte[14]);
            reponse.AddRange(BitConverter.GetBytes((ushort)entrees.Length));

            foreach (var (id, adresse) in entrees)
            {
                reponse.AddRange(BitConverter.GetBytes(id));
                reponse.AddRange(BitConverter.GetBytes(adresse));
            }
        }

        var elements = new List<(uint Type, uint Id, byte[] Data)>();

        if (icone is { } couleur)
        {
            var png = Png(couleur);
            byte[] groupe = [0, 0, 1, 0, 1, 0, 64, 64, 0, 0, 1, 0, 32, 0, .. BitConverter.GetBytes(png.Length), 7, 0];
            elements.Add((3, 7, png));
            elements.Add((14, 1, groupe));
        }

        if (produit is not null || editeur is not null)
        {
            elements.Add(
                (
                    16,
                    1,
                    FabriquerBloc(
                        "VS_VERSION_INFO",
                        0,
                        new byte[52],
                        52,
                        FabriquerBloc(
                            "StringFileInfo",
                            1,
                            [],
                            0,
                            FabriquerBloc(
                                "040904b0",
                                1,
                                [],
                                0,
                                Texte("CompanyName", editeur ?? ""),
                                Texte("ProductName", produit ?? "")
                            )
                        )
                    )
                )
            );
        }

        // Racine, puis un répertoire de nom et un de langue par élément, puis les descripteurs et les données.
        int nombre = elements.Count;
        int noms = 16 + 8 * nombre;
        int langues = noms + 24 * nombre;
        int feuilles = langues + 24 * nombre;
        int donnees = feuilles + 16 * nombre;
        AjouterRepertoire([.. elements.Select((ressource, i) => (ressource.Type, 0x80000000 | (uint)(noms + 24 * i)))]);

        for (var i = 0; i < nombre; i++)
        {
            AjouterRepertoire((elements[i].Id, 0x80000000 | (uint)(langues + 24 * i)));
        }

        for (var i = 0; i < nombre; i++)
        {
            AjouterRepertoire((1033, (uint)(feuilles + 16 * i)));
        }

        var position = donnees;

        foreach (var ressourceCourant in elements)
        {
            reponse.AddRange(BitConverter.GetBytes(0x1000 + position));
            reponse.AddRange(BitConverter.GetBytes(ressourceCourant.Data.Length));
            reponse.AddRange(new byte[8]);
            position += (ressourceCourant.Data.Length + 3) & ~3;
        }

        foreach (var ressourceVoulu in elements)
        {
            reponse.AddRange(ressourceVoulu.Data);

            while (reponse.Count % 4 != 0)
            {
                reponse.Add(0);
            }
        }

        var octets = new byte[Math.Max(taille, 1024 + reponse.Count)];

        void U16(int positionCourante, int valeur) =>
            BinaryPrimitives.WriteUInt16LittleEndian(octets.AsSpan(positionCourante), (ushort)valeur);

        void U32(int positionCourante, long valeur) =>
            BinaryPrimitives.WriteUInt32LittleEndian(octets.AsSpan(positionCourante), (uint)valeur);

        octets[0] = (byte)'M';
        octets[1] = (byte)'Z';
        U32(60, 64);
        U32(64, 0x4550);
        U16(68, 0x8664);
        U16(70, 1);
        U16(84, 240);
        U16(86, 0x22);
        const int optionnel = 88;
        U16(optionnel, 0x20B);
        U16(optionnel + 68, console ? 3 : 2);
        U32(optionnel + 108, 16);

        if (nombre > 0)
        {
            U32(optionnel + 112 + 16, 0x1000);
            U32(optionnel + 112 + 20, reponse.Count);
        }

        const int etape = optionnel + 240;
        U32(etape + 8, reponse.Count);
        U32(etape + 12, 0x1000);
        U32(etape + 16, reponse.Count);
        U32(etape + 20, 1024);
        reponse.CopyTo(octets, 1024);
        return octets;
    }

    static string DossierTemporaire() => Directory.CreateTempSubdirectory("raxo-jeux-").FullName;

    static void EcrireFichier(string racine, string relatif, byte[] donnees)
    {
        var chemin = Path.Combine(racine, relatif);
        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
        File.WriteAllBytes(chemin, donnees);
    }

    static async Task<(
        DossierJeuxPc Folder,
        ConfigurationServeur Config,
        Bibliotheque Library,
        string Dir,
        string Games
    )> Alone(Action<string> remplissage)
    {
        var dossier = DossierTemporaire();
        var jeux = Path.Combine(dossier, "Mes jeux");
        Directory.CreateDirectory(jeux);
        Directory.CreateDirectory(Path.Combine(dossier, "lib/Launchbox/Data/Platforms"));
        Directory.CreateDirectory(Path.Combine(dossier, "lib/Emulateurs"));
        File.WriteAllText(Path.Combine(dossier, "lib/Launchbox/Data/Emulators.xml"), "<LaunchBox/>");
        remplissage(dossier);
        var config = new ConfigurationServeur(Path.Combine(dossier, "data"), Path.Combine(dossier, "lib"));
        config.SetPlace(Emplacements.Games, jeux);

        var dossierCourant = new DossierJeuxPc(
            config,
            new JaquettesDessinees(Path.Combine(dossier, "data")),
            NullLogger<DossierJeuxPc>.Instance
        );

        await dossierCourant.Rescan();

        return (
            dossierCourant,
            config,
            new Bibliotheque(
                config,
                NullLogger<Bibliotheque>.Instance,
                new MagasinVisuels(Path.Combine(dossier, "data")),
                dossierCourant
            ),
            dossier,
            jeux
        );
    }

    // ---------- lecture ----------
    [Fact]
    public void A_program_tells_its_name_and_icon()
    {
        var dossier = DossierTemporaire();
        EcrireFichier(dossier, "a.exe", Exe("Mon Jeu™", "Studio Été", SKColors.Red));
        var programme = LecteurProgramme.Read(Path.Combine(dossier, "a.exe"))!;

        Assert.Equal(
            ("Mon Jeu™", "Studio Été", true, true),
            (programme.Product, programme.Company, programme.Gui, programme.X64)
        );

        using var icone = SKBitmap.Decode(programme.Icon);
        Assert.Equal((64, SKColors.Red), (icone.Width, icone.GetPixel(30, 30)));
        Directory.Delete(dossier, true);
    }

    [Fact]
    public void Damaged_programs_never_break_the_scan()
    {
        var dossier = DossierTemporaire();
        var correct = Exe("Jeu", "Moi", SKColors.Blue);
        var hasard = new Random(5);
        var fichier = Path.Combine(dossier, "x.exe");

        for (var i = 0; i < 600; i++)
        {
            var erreur = (byte[])correct.Clone();

            for (var rang = 0; rang < 1 + i % 12; rang++)
            {
                erreur[hasard.Next(i % 2 == 0 ? 64 : 1024, erreur.Length)] = (byte)hasard.Next(256);
            }

            if (i % 5 == 0)
            {
                erreur = erreur[..hasard.Next(0, erreur.Length)];
            }

            File.WriteAllBytes(fichier, erreur);
            LecteurProgramme.Read(fichier); // jamais d'exception
        }

        Assert.Null(LecteurProgramme.Read(Path.Combine(dossier, "absent.exe")));
        Directory.Delete(dossier, true);
    }

    [Fact]
    public async Task Each_subfolder_becomes_a_game_with_the_right_program()
    {
        var (dossier, _, bibliotheque, dossierCourant, _) = await Alone(dossierVoulu =>
        {
            var dossierJeux = Path.Combine(dossierVoulu, "Mes jeux");
            EcrireFichier(dossierJeux, "Unity Quest v1.2/UnityQuest.exe", Exe());
            EcrireFichier(dossierJeux, "Unity Quest v1.2/UnityCrashHandler64.exe", Exe(taille: 900_000));
            Directory.CreateDirectory(Path.Combine(dossierJeux, "Unity Quest v1.2/UnityQuest_Data"));
            EcrireFichier(dossierJeux, "Course Folle (2019) [FR]/CF.exe", Exe(taille: 5000));

            EcrireFichier(
                dossierJeux,
                "Course Folle (2019) [FR]/CF/Binaries/Win64/CF-Win64-Shipping.exe",
                Exe(taille: 3_000_000)
            );

            EcrireFichier(
                dossierJeux,
                "Course Folle (2019) [FR]/Engine/Extras/Redist/UE4PrereqSetup_x64.exe",
                Exe(taille: 4_000_000)
            );

            EcrireFichier(dossierJeux, "Aventure/Le Château/chateau.exe", Exe());
            EcrireFichier(dossierJeux, "Aventure/Île Perdue/bin/ile.exe", Exe());
            EcrireFichier(dossierJeux, "Aventure/Île Perdue/unins000.exe", Exe());
            EcrireFichier(dossierJeux, "Two Words Quest/twq.exe", Exe());
            EcrireFichier(dossierJeux, "Two Words Quest/zz.exe", Exe(taille: 2_000_000));
            EcrireFichier(dossierJeux, "Two Words Quest/outil.exe", Exe(console: true));
            EcrireFichier(dossierJeux, "jeu1/A.EXE", Exe("Nom Du Programme"));
            EcrireFichier(dossierJeux, "Installeurs/setup.exe", Exe());
            EcrireFichier(dossierJeux, "Documents/notice.txt", [1]);
            EcrireFichier(dossierJeux, "Cassé/casse.exe", new byte[9000]);
            EcrireFichier(dossierJeux, "seul.exe", Exe());
        });

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["Unity Quest"] = "UnityQuest.exe",
                ["Course Folle"] = "CF.exe",
                ["Le Château"] = "chateau.exe",
                ["Île Perdue"] = "bin/ile.exe",
                ["Two Words Quest"] = "twq.exe",
                ["Nom Du Programme"] = "A.EXE",
            }.OrderBy(paire => paire.Key, StringComparer.Ordinal),
            dossier
                .Get()
                .ToDictionary(jeu => jeu.Title, jeu => jeu.Exe)
                .OrderBy(paire => paire.Key, StringComparer.Ordinal)
        );

        var jeuCourant = bibliotheque.Get().Catalog.Games.Single(jeu => jeu.Title == "Course Folle");
        Assert.True(jeuCourant is { Platform: "Windows", Year: "2019", HasCover: true, Flat: false });
        var manifeste = bibliotheque.Get().Games[jeuCourant.Id];

        Assert.Equal(
            ("Jeux/Course Folle (2019) [FR]/CF.exe", "", 3),
            (manifeste.MainFile, manifeste.Launch!.EmulatorId, manifeste.Files.Count)
        );

        using var jaquette = SKBitmap.Decode(bibliotheque.Get().Covers[jeuCourant.Id]);
        Assert.Equal((600, 844), (jaquette.Width, jaquette.Height));
        Directory.Delete(dossierCourant, true);
    }

    [Theory]
    [InlineData("Mon_Jeu.v1.2.3-build 45", "Mon Jeu")]
    [InlineData("SuperTuxKart 1.4 win64", "SuperTuxKart")]
    [InlineData("MonJeuPrefere", "Mon Jeu Prefere")]
    [InlineData("Portal2", "Portal 2")]
    [InlineData("RPCS3", "RPCS3")]
    [InlineData("Le Jeu - exemple.com", "Le Jeu")]
    [InlineData("Jeu [GOG] (Windows)", "Jeu")]
    [InlineData("FIFA 2005", "FIFA 2005")]
    [InlineData("1942", "1942")]
    [InlineData("Ys VIII", "Ys VIII")]
    [InlineData("v1.0", "v1.0")]
    public void Folder_names_become_titles(string dossier, string titre) =>
        Assert.Equal(titre, DossierJeuxPc.CleanTitle(dossier));

    [Theory]
    [InlineData("supertuxkart", "SuperTuxKart", "SuperTuxKart")] // le programme sait mieux l'écrire
    [InlineData("Mon Jeu", "Autre Produit", "Mon Jeu")] // le dossier passe avant
    [InlineData("game", "Le Vrai Nom", "Le Vrai Nom")]
    [InlineData("game", "UnityPlayer", "game")]
    public void Program_name_only_helps(string dossier, string produit, string titre) =>
        Assert.Equal(titre, DossierJeuxPc.BestTitle(dossier, produit));

    // ---------- jaquettes et corrections ----------
    [Fact]
    public async Task Best_cover_wins_and_corrections_are_kept()
    {
        var (dossier, config, bibliotheque, dossierCourant, jeux) = await Alone(dossierVoulu =>
        {
            EcrireFichier(dossierVoulu, "Mes jeux/Avec Image/jeu.exe", Exe());
            EcrireFichier(dossierVoulu, "Mes jeux/Avec Image/cover.png", [.. Png(SKColors.Green), .. new byte[3000]]);
            EcrireFichier(dossierVoulu, "Mes jeux/The Big Deal/deal.exe", Exe());
            EcrireFichier(dossierVoulu, "Mes jeux/The Big Deal/autre.exe", Exe());

            EcrireFichier(
                dossierVoulu,
                "lib/Launchbox/Images/Windows/Box - Front/Big Deal_ The-01.jpg",
                Png(SKColors.Gold)
            );

            EcrireFichier(dossierVoulu, "Mes jeux/Sans Rien/rien.exe", Exe(icone: SKColors.Purple));
        });

        string Id(string titre) => dossier.Get().Single(jeu => jeu.Title == titre).Id;

        var instantane = bibliotheque.Get();
        Assert.EndsWith("cover.png", instantane.Covers[Id("Avec Image")]);
        Assert.Contains(Id("Sans Rien"), instantane.Drawn);
        Assert.Equal([Id("Sans Rien")], instantane.Drawn.Except([Id("The Big Deal")]));

        var id = Id("The Big Deal");

        await Assert.ThrowsAsync<RefusException>(() =>
            dossier.EditAsync(id, new(null, "../Sans Rien/rien.exe", false))
        );

        await dossier.EditAsync(id, new("Big Deal, The", "autre.exe", false));
        Assert.True(dossier.Find(id) is { Title: "Big Deal, The", Exe: "autre.exe", Edited: true });
        Assert.EndsWith("/The Big Deal/autre.exe", bibliotheque.Get().Games[id].MainFile);
        await dossier.EditAsync(id, new(null, null, true));
        Assert.False(bibliotheque.Get().Games.ContainsKey(id));
        await dossier.EditAsync(id, new(null, null, false));
        Assert.True(dossier.Find(id) is { Title: "The Big Deal", Exe: "deal.exe", Edited: false });
        Assert.Empty(config.Current.GameEdits);

        config.Update(donnees => donnees with { FlatGames = true });
        Assert.All(bibliotheque.Get().Catalog.Games, jeu => Assert.True(jeu.Flat));
        // Un jeu ajouté ou retiré est vu au parcours suivant.
        EcrireFichier(jeux, "Nouveau/nouveau.exe", Exe());
        Directory.Delete(Path.Combine(jeux, "Sans Rien"), true);
        await dossier.Rescan();

        Assert.Equal(
            ["Avec Image", "Nouveau", "The Big Deal"],
            bibliotheque.Get().Catalog.Games.Select(jeu => jeu.Title)
        );

        Directory.Delete(dossierCourant, true);
    }

    [Fact]
    public async Task LaunchBox_entry_and_emulators_come_first()
    {
        var (dossier, _, bibliotheque, dossierCourant, _) = await Alone(dossierVoulu =>
        {
            EcrireFichier(dossierVoulu, "Mes jeux/Connu/connu.exe", Exe());
            EcrireFichier(dossierVoulu, "Mes jeux/Neuf/neuf.exe", Exe());
            EcrireFichier(dossierVoulu, "Mes jeux/Emu/emu.exe", Exe());

            File.WriteAllText(
                Path.Combine(dossierVoulu, "lib/Launchbox/Data/Emulators.xml"),
                @"<LaunchBox><Emulator><ID>E</ID><Title>Emu</Title><ApplicationPath>..\Jeux\Emu\emu.exe</ApplicationPath></Emulator></LaunchBox>"
            );

            File.WriteAllText(
                Path.Combine(dossierVoulu, "lib/Launchbox/Data/Platforms/Windows.xml"),
                @"<LaunchBox><Game><ID>LB</ID><Title>Fiche LaunchBox</Title><Platform>Windows</Platform><ApplicationPath>..\Jeux\Connu\connu.exe</ApplicationPath></Game></LaunchBox>"
            );
        });

        Assert.Equal(3, dossier.Get().Count);
        Assert.Equal(["Fiche LaunchBox", "Neuf"], bibliotheque.Get().Catalog.Games.Select(jeu => jeu.Title));
        Assert.Equal([dossier.Get().Single(jeu => jeu.Title == "Connu").Id], bibliotheque.Get().Known);
        Directory.Delete(dossierCourant, true);
    }

    // ---------- bout en bout ----------
    [Fact]
    public async Task Game_is_installed_and_started_directly()
    {
        var jeux = Path.Combine(essai.Dir, "Jeux PC");
        EcrireFichier(jeux, "Mon Jeu/mon jeu.exe", Exe(icone: SKColors.Orange));
        EcrireFichier(jeux, "Mon Jeu/data/niveau.dat", [1, 2, 3]);
        essai.Store.SetPlace(essai.Founder(), Emplacements.Games, jeux);
        using var serveur = essai.Connect("pc jeux", out var appareil);
        List<InfosJeu> liste = [];

        for (var i = 0; i < 100 && liste.Count == 0; i++)
        {
            await Task.Delay(50);
            liste = [.. (await serveur.CatalogAsync()).Games.Where(jeu => jeu.Platform == "Windows")];
        }

        var jeuCourant = Assert.Single(liste);
        Assert.Equal("Mon Jeu", jeuCourant.Title);
        Assert.True(jeuCourant.HasCover);
        Assert.NotEmpty(await serveur.CoverAsync(jeuCourant.Id));

        var racine = Path.Combine(essai.Dir, "pc jeux");
        using var local = new GestionnaireJeux(serveur, racine);
        local.Install(jeuCourant.Id, "Mon Jeu");

        for (var i = 0; i < 100 && !local.IsInstalled(jeuCourant.Id); i++)
        {
            await Task.Delay(50);
        }

        var debut = local.Prepare(jeuCourant.Id);

        Assert.Equal(
            (Path.Combine(racine, "Jeux", "Mon Jeu", "mon jeu.exe"), Path.Combine(racine, "Jeux", "Mon Jeu"), ""),
            (debut.FileName, debut.WorkingDirectory, debut.Arguments)
        );

        Assert.True(File.Exists(Path.Combine(racine, "Jeux", "Mon Jeu", "data", "niveau.dat")));
        essai.Store.SetPlace(essai.Founder(), Emplacements.Games, null);
    }
}
