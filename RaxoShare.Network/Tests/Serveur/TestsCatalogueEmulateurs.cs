using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using RaxoShare.Commun;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

/// <summary>Espace Émulateurs : téléchargement chez des sources fictives, rangement et lien avec la bibliothèque.</summary>
public sealed class TestsCatalogueEmulateurs : IDisposable
{
    sealed class ReseauFictif(Func<HttpRequestMessage, HttpResponseMessage> repondre) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage requete,
            CancellationToken annulation
        ) => Task.FromResult(repondre(requete));
    }

    readonly string _dossier = Directory.CreateTempSubdirectory("raxo-catalogue-").FullName;
    readonly ConfigurationServeur _config;
    readonly CatalogueEmulateurs _catalogue;

    string _etiquette = "v2.8.2";
    string _nomPaquet = "pcsx2-v2.8.2-windows-x64-Qt.7z";
    string? _empreinte;
    byte[] _paquet = [];

    public TestsCatalogueEmulateurs()
    {
        Directory.CreateDirectory(Chemin("Emulateurs"));
        Directory.CreateDirectory(Chemin("Launchbox/Data/Platforms"));

        File.WriteAllText(Chemin("Launchbox/Data/Emulators.xml"), "<LaunchBox></LaunchBox>");

        _config = new ConfigurationServeur(Path.Combine(_dossier, "data"), Chemin(""));

        _catalogue = new CatalogueEmulateurs(
            _config,
            Path.Combine(_dossier, "data"),
            NullLogger<CatalogueEmulateurs>.Instance,
            new ReseauFictif(Repondre)
        );
    }

    string Chemin(string relatif)
    {
        return Path.Combine(_dossier, "lib", relatif);
    }

    void Ecrire(string relatif, string texte = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Chemin(relatif))!);
        File.WriteAllText(Chemin(relatif), texte);
    }

    static byte[] Zip(params string[] fichiers)
    {
        var memoire = new MemoryStream();

        using (var archive = new ZipArchive(memoire, ZipArchiveMode.Create, true))
        {
            foreach (var nom in fichiers)
            {
                using var sortie = new StreamWriter(archive.CreateEntry(nom).Open());
                sortie.Write("paquet " + nom);
            }
        }

        return memoire.ToArray();
    }

    HttpResponseMessage Repondre(HttpRequestMessage requete)
    {
        var adresse = requete.RequestUri!;

        var fichier = new Dictionary<string, object?>
        {
            ["name"] = _nomPaquet,
            ["size"] = _paquet.Length,
            ["digest"] = _empreinte,
            ["updated_at"] = "2026-12-18T03:14:15Z",
            ["browser_download_url"] = $"https://{adresse.Host.Replace("api.", "")}/paquet/{_nomPaquet}",
        };

        var lien = new Dictionary<string, object?> { ["name"] = "Windows", ["url"] = fichier["browser_download_url"] };

        var version = new Dictionary<string, object?> { ["tag_name"] = _etiquette, ["assets"] = new[] { fichier } };

        if (adresse.AbsolutePath.StartsWith("/api/v4/projects/"))
        {
            version["assets"] = new Dictionary<string, object?> { ["links"] = new[] { lien } };

            return Json(new[] { version });
        }

        if (adresse.AbsolutePath.EndsWith("/releases/latest"))
        {
            return Json(version);
        }

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(_paquet) };
    }

    static HttpResponseMessage Json(object contenu)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(contenu)),
        };
    }

    EtatEmulateur Etat(string id)
    {
        return _catalogue.List([]).Emulators.Single(emulateur => emulateur.Source.Id == id);
    }

    async Task<EtatEmulateur> InstallerPcsx2Async(string etiquette, params string[] fichiers)
    {
        _etiquette = etiquette;
        _paquet = Zip(fichiers);
        _empreinte = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(_paquet));
        await _catalogue.Install("pcsx2");

        return Etat("pcsx2");
    }

    static DemandeSourceEmulateur Demande(string type, string adresse, string filtre = "", string programme = "")
    {
        return new DemandeSourceEmulateur("Mon émulateur", type, adresse, ["Console"], filtre, programme, "-f");
    }

    [Fact]
    public void La_liste_d_origine_est_complete_et_sans_doublon()
    {
        var sources = SourcesOrigine.Toutes;

        Assert.True(sources.Length >= 20);
        Assert.Equal(sources.Length, sources.Select(source => source.Id).Distinct().Count());
        Assert.All(sources, source => Assert.StartsWith("https://", source.Address));
        Assert.All(sources, source => Assert.NotEmpty(source.Platforms));
        Assert.All(sources, source => Assert.False(source.Custom));
    }

    [Fact]
    public async Task Une_mise_a_jour_garde_les_fichiers_de_l_utilisateur()
    {
        var emulateur = await InstallerPcsx2Async("v2.8.1", "pcsx2/pcsx2-qt.exe", "pcsx2/vieux/ancien.dll");

        Assert.Null(emulateur.Error);
        Assert.Equal(("2.8.1", "PCSX2", "pcsx2-qt.exe"), Resume(emulateur));
        Assert.True(emulateur.Installed!.Verified);

        Ecrire("Emulateurs/PCSX2/Roms/jeu.iso");
        Ecrire("Emulateurs/PCSX2/bios/ps2.bin");
        Ecrire("Emulateurs/PCSX2/inis/PCSX2.ini", "mes réglages");

        emulateur = await InstallerPcsx2Async("v2.8.2", "pcsx2-qt.exe", "neuf.dll", "inis/PCSX2.ini");

        Assert.Null(emulateur.Error);
        Assert.Equal("2.8.2", emulateur.Installed!.Version);
        Assert.True(File.Exists(Chemin("Emulateurs/PCSX2/neuf.dll")));
        Assert.False(Directory.Exists(Chemin("Emulateurs/PCSX2/vieux")));
        Assert.True(File.Exists(Chemin("Emulateurs/PCSX2/Roms/jeu.iso")));
        Assert.Equal("mes réglages", File.ReadAllText(Chemin("Emulateurs/PCSX2/inis/PCSX2.ini")));

        Assert.False(await _catalogue.RemoveAsync("pcsx2", default));
        Assert.Null(Etat("pcsx2").Installed);
        Assert.False(File.Exists(Chemin("Emulateurs/PCSX2/pcsx2-qt.exe")));
        Assert.True(File.Exists(Chemin("Emulateurs/PCSX2/Roms/jeu.iso")));
        Assert.True(File.Exists(Chemin("Emulateurs/PCSX2/bios/ps2.bin")));

        // Le dossier est resté le sien : la nouvelle installation y retourne.
        Assert.Equal("PCSX2", (await InstallerPcsx2Async("v2.8.2", "pcsx2-qt.exe")).Installed!.Folder);
    }

    static (string Version, string Dossier, string Programme) Resume(EtatEmulateur emulateur)
    {
        var installe = emulateur.Installed!;

        return (installe.Version, installe.Folder, installe.Program);
    }

    [Fact]
    public async Task Un_dossier_deja_present_n_est_jamais_touche()
    {
        Ecrire("Emulateurs/PCSX2/pcsx2-qt.exe", "le mien");

        var emulateur = await InstallerPcsx2Async("v2.8.2", "pcsx2-qt.exe");

        Assert.Equal("PCSX2 (RaxoShare)", emulateur.Installed!.Folder);
        Assert.Equal("le mien", File.ReadAllText(Chemin("Emulateurs/PCSX2/pcsx2-qt.exe")));

        var existant = _catalogue
            .List(["Emulateurs/PCSX2/pcsx2-qt.exe", "Emulateurs/PCSX2 (RaxoShare)/pcsx2-qt.exe"])
            .Emulators.Single(autre => autre.Source.Id == "pcsx2")
            .Existing;

        Assert.Equal("Emulateurs/PCSX2/pcsx2-qt.exe", existant);

        Assert.True(await _catalogue.RemoveAsync("pcsx2", default));
        Assert.False(Directory.Exists(Chemin("Emulateurs/PCSX2 (RaxoShare)")));
        Assert.True(File.Exists(Chemin("Emulateurs/PCSX2/pcsx2-qt.exe")));
    }

    [Theory]
    [InlineData("../dehors.exe")]
    [InlineData("a/../../dehors.exe")]
    [InlineData("C:/dehors.exe")]
    [InlineData("a\\..\\..\\dehors.exe")]
    public async Task Un_paquet_qui_sort_de_son_dossier_est_refuse(string chemin)
    {
        var emulateur = await InstallerPcsx2Async("v2.8.2", "pcsx2-qt.exe", chemin);

        Assert.Contains("chemin anormal", emulateur.Error);
        Assert.Null(emulateur.Installed);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Chemin("Emulateurs")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(_dossier, "data", "emulateurs-telechargements")));
    }

    [Fact]
    public async Task Un_paquet_modifie_illisible_ou_sans_programme_est_refuse()
    {
        _paquet = Zip("pcsx2-qt.exe");
        _empreinte = "sha256:" + new string('0', 64);
        await _catalogue.Install("pcsx2");
        Assert.Contains("empreinte", Etat("pcsx2").Error);

        _paquet = Encoding.UTF8.GetBytes("ceci n'est pas une archive");
        _empreinte = null;
        await _catalogue.Install("pcsx2");
        Assert.Contains("abîmé", Etat("pcsx2").Error);

        Assert.Contains("pcsx2-qt.exe", (await InstallerPcsx2Async("v2.8.2", "autre.exe")).Error);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Chemin("Emulateurs")));
    }

    [Fact]
    public async Task Une_fiche_modifiee_ne_peut_pas_effacer_ailleurs()
    {
        await InstallerPcsx2Async("v2.8.2", "pcsx2-qt.exe");
        Ecrire("precieux.txt");

        var fichier = Chemin("Emulateurs/PCSX2/" + FicheEmulateur.NomFichier);
        var fiche = JsonSerializer.Deserialize<FicheEmulateur>(File.ReadAllText(fichier))!;
        File.WriteAllText(fichier, JsonSerializer.Serialize(fiche with { Files = ["../../precieux.txt"] }));

        await _catalogue.RemoveAsync("pcsx2", default);
        Assert.True(File.Exists(Chemin("precieux.txt")));
    }

    [Theory]
    [InlineData(TypesSource.GitHub, "https://github.com/auteur/projet/releases/tag/v1")]
    [InlineData(TypesSource.GitLab, "https://gitlab.com/groupe/sous-groupe/projet")]
    [InlineData(TypesSource.Forgejo, "https://codeberg.org/auteur/projet")]
    [InlineData(TypesSource.Direct, "https://exemple.org/emulateur-win64-1.4.zip")]
    public async Task Une_source_ajoutee_se_telecharge(string type, string adresse)
    {
        var source = _catalogue.AddSource(Demande(type, adresse));
        _etiquette = "1.4";
        _nomPaquet = "emulateur-win64-1.4.zip";
        _paquet = Zip("setup.exe", "emulateur.exe", "outils/gros-outil.exe");

        await _catalogue.Install(source.Id);

        var emulateur = Etat(source.Id);
        Assert.Null(emulateur.Error);
        Assert.Equal(("1.4", "Mon émulateur", "emulateur.exe"), Resume(emulateur));
        Assert.False(emulateur.Installed!.Verified);

        // La source d'un émulateur présent sur le serveur ne disparaît pas sans lui.
        Assert.Throws<RefusException>(() => _catalogue.RemoveSource(source.Id));
        await _catalogue.RemoveAsync(source.Id, default);
        _catalogue.RemoveSource(source.Id);
        Assert.Empty(_config.Current.EmulatorSources);
    }

    [Theory]
    [InlineData(TypesSource.GitHub, "http://github.com/auteur/projet")]
    [InlineData(TypesSource.GitHub, "https://github.com.malveillant.example/auteur/projet")]
    [InlineData(TypesSource.GitHub, "https://github.com/auteur")]
    [InlineData(TypesSource.Forgejo, "https://moi:secret@codeberg.org/auteur/projet")]
    [InlineData(TypesSource.Direct, "https://exemple.org:8443/a.zip")]
    [InlineData(TypesSource.Direct, "https://exemple.org/installer.exe")]
    [InlineData(TypesSource.Dolphin, "https://dolphin-emu.org/download/")]
    [InlineData("inconnu", "https://exemple.org/a.zip")]
    public void Une_source_douteuse_est_refusee(string type, string adresse)
    {
        Assert.Throws<RefusException>(() => _catalogue.AddSource(Demande(type, adresse)));
        Assert.Empty(_config.Current.EmulatorSources);
    }

    [Fact]
    public void Une_source_d_origine_ne_se_modifie_pas()
    {
        var demande = Demande(TypesSource.GitHub, "https://github.com/auteur/projet");

        Assert.Throws<RefusException>(() => _catalogue.EditSource("pcsx2", demande));
        Assert.Throws<RefusException>(() => _catalogue.RemoveSource("pcsx2"));
        Assert.Throws<RefusException>(() => _catalogue.AddSource(demande with { Name = "pcsx2" }));
    }

    [Fact]
    public async Task Une_compilation_continue_est_datee()
    {
        _etiquette = "latest";
        _nomPaquet = "duckstation-windows-x64-release.zip";

        Assert.Equal("2026-12-18", await _catalogue.CheckAsync("duckstation", default));
    }

    [Fact]
    public async Task Le_reseau_local_n_est_jamais_contacte()
    {
        using var client = new ClientHttpRestreint("Cette source", null, TimeSpan.Zero);

        var erreur = await Assert.ThrowsAsync<RefusException>(() =>
            client.BytesAsync("https://localhost/a.zip", 1000, default)
        );

        Assert.Contains("réseau local", erreur.Message);
    }

    [Theory]
    [InlineData("140.82.121.4", true)]
    [InlineData("2606:50c0:8000::154", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("::", false)]
    [InlineData("::ffff:192.168.1.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("224.0.0.1", false)]
    public void Seules_les_adresses_publiques_sont_acceptees(string adresse, bool attendu)
    {
        Assert.Equal(attendu, ReseauLocal.EstPublique(IPAddress.Parse(adresse)));
    }

    // ---------- bibliothèque ----------
    void EcrireBibliotheque(string emulateurs)
    {
        Ecrire("Launchbox/Data/Emulators.xml", $"<LaunchBox>{emulateurs}</LaunchBox>");
        Ecrire("Emulateurs/Jeux/Roms/jeu.iso");

        Ecrire(
            "Launchbox/Data/Platforms/Sony Playstation 2.xml",
            @"<LaunchBox><Game><ID>J</ID><Title>Jeu</Title><Platform>Sony Playstation 2</Platform><ApplicationPath>..\Emulateurs\Jeux\Roms\jeu.iso</ApplicationPath></Game></LaunchBox>"
        );
    }

    Bibliotheque CreerBibliotheque()
    {
        return new Bibliotheque(_config, NullLogger<Bibliotheque>.Instance, telecharges: _catalogue);
    }

    [Fact]
    public async Task Les_jeux_sans_emulateur_utilisent_celui_du_serveur()
    {
        EcrireBibliotheque("");

        var bibliotheque = CreerBibliotheque();
        Assert.Null(bibliotheque.Get().Games["j"].Launch);

        await InstallerPcsx2Async("v2.8.2", "pcsx2-qt.exe", "lib/a.dll");

        var instantane = bibliotheque.Get();
        var lancement = instantane.Games["j"].Launch!;

        Assert.Equal("raxo-pcsx2", lancement.EmulatorId);
        Assert.Equal("Emulateurs/PCSX2/pcsx2-qt.exe", lancement.Exe);
        Assert.Equal("-batch -fullscreen", lancement.Arguments);

        // La fiche du serveur n'est pas envoyée aux PC des joueurs.
        Assert.Equal(
            ["Emulateurs/PCSX2/lib/a.dll", "Emulateurs/PCSX2/pcsx2-qt.exe"],
            instantane.Emulators["raxo-pcsx2"].Files.Select(fichier => fichier.Path).Order()
        );

        await _catalogue.RemoveAsync("pcsx2", default);
        Assert.Null(bibliotheque.Get().Games["j"].Launch);
    }

    [Fact]
    public async Task L_emulateur_choisi_dans_LaunchBox_reste_prioritaire()
    {
        Ecrire("Emulateurs/Mien/pcsx2-qt.exe");

        EcrireBibliotheque(
            @"<Emulator><ID>E</ID><Title>Le mien</Title><ApplicationPath>..\Emulateurs\Mien\pcsx2-qt.exe</ApplicationPath></Emulator><EmulatorPlatform><Emulator>E</Emulator><Platform>Sony Playstation 2</Platform><Default>true</Default></EmulatorPlatform>"
        );

        await InstallerPcsx2Async("v2.8.2", "pcsx2-qt.exe");

        var instantane = CreerBibliotheque().Get();

        Assert.Equal("e", instantane.Games["j"].Launch!.EmulatorId);
        Assert.Contains("raxo-pcsx2", instantane.Emulators.Keys);
    }

    public void Dispose()
    {
        _catalogue.Dispose();
        Directory.Delete(_dossier, true);
    }
}
