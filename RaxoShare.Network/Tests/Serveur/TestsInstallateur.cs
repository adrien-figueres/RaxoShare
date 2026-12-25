using System.Net;
using RaxoShare.Commun;
using RaxoShare.Network.Client;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

/// <summary>
/// Ce que les installateurs attendent du serveur : téléchargements, réglages Windows, page de connexion.
/// </summary>
public class TestsInstallateur(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    [Fact]
    public async Task Published_installers_can_be_downloaded()
    {
        using var serveur = new ConnexionServeur(essai.Address, essai.Fingerprint, null);
        Assert.False((await serveur.InfoAsync()).HasInstaller);

        Assert.Equal(
            HttpStatusCode.NotFound,
            (
                await Assert.ThrowsAsync<ErreurServeurException>(() =>
                    serveur.DownloadInstallerAsync(Path.Combine(essai.Dir, "x"))
                )
            ).Status
        );

        File.WriteAllText(Path.Combine(essai.Dir, "RaxoShare-Launcher.msi"), "msi");
        File.WriteAllText(Path.Combine(essai.Dir, "RaxoShare.apk"), "apk");
        var infos = await serveur.InfoAsync();
        Assert.True(infos is { HasInstaller: true, HasAndroid: true });
        var avancement = new AvancementNote();
        await serveur.DownloadInstallerAsync(Path.Combine(essai.Dir, "recu.msi"), avancement);
        Assert.Equal(new AvancementTelechargement(3, 3), avancement.Dernier);
        Assert.Equal("msi", File.ReadAllText(Path.Combine(essai.Dir, "recu.msi")));

        // Le site propose l'assistant dès qu'il est publié, sinon le .msi.
        using var site = new HttpClient(
            new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true }
        )
        {
            BaseAddress = essai.Address,
        };

        Assert.Equal("msi", await site.GetStringAsync("/download/launcher"));
        File.WriteAllText(Path.Combine(essai.Dir, "RaxoShare-Launcher-Setup.exe"), "exe");
        Assert.Equal("exe", await site.GetStringAsync("/download/launcher"));
        Assert.Equal("msi", await site.GetStringAsync("/download/launcher.msi"));
    }

    sealed class AvancementNote : IProgress<AvancementTelechargement>
    {
        public AvancementTelechargement? Dernier { get; private set; }

        public void Report(AvancementTelechargement valeur)
        {
            Dernier = valeur;
        }
    }

    [Fact]
    public async Task Each_program_has_its_own_version()
    {
        using var serveur = new ConnexionServeur(essai.Address, essai.Fingerprint, null);
        var proprietes = System.Xml.Linq.XDocument.Load(FichierVersions()).Root!.Element("PropertyGroup")!;
        var infos = await serveur.InfoAsync();

        Assert.Equal(Affichee(proprietes, "VersionBackoffice"), infos.Version);
        Assert.Equal(Affichee(proprietes, "VersionLauncher"), infos.LauncherVersion);
        Assert.Equal(Affichee(proprietes, "VersionAndroid"), infos.AndroidVersion);
    }

    static string Affichee(System.Xml.Linq.XElement proprietes, string nom)
    {
        return VersionRaxo.Format(Version.Parse(proprietes.Element(nom)!.Value));
    }

    static string FichierVersions([System.Runtime.CompilerServices.CallerFilePath] string fichierTest = "")
    {
        var racine = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(fichierTest)!, "..", "..", ".."));

        return Path.Combine(racine, "Directory.Build.props");
    }

    [Fact]
    public void Connection_page_shows_the_code_only_before_setup()
    {
        var page = Path.Combine(essai.Dir, "Connexion.html");

        PageConnexion.Write(
            page,
            9000,
            Path.Combine(essai.Dir, "lib", "Launchbox"),
            Path.Combine(essai.Dir, "lib", "Emulateurs"),
            "AA:BB",
            "CODE<1>"
        );

        var texte = File.ReadAllText(page);
        Assert.Contains("CODE&lt;1&gt;", texte);
        Assert.Contains("https://localhost:9000/admin.html", texte);
        Assert.Contains("AA:BB", texte);
        Assert.DoesNotContain("Bibliothèque à vérifier", texte);
        PageConnexion.Write(page, 9000, Path.Combine(essai.Dir, "absent"), "", "AA:BB", null);
        Assert.DoesNotContain("code d'installation", File.ReadAllText(page));
        Assert.Contains("Bibliothèque à vérifier", File.ReadAllText(page));
    }

    [Fact]
    public void Installer_settings_are_cleaned()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var bibliotheque = Path.Combine(essai.Dir, "lib");
        var args = HoteWindows.Settings(essai.Dir, Path.Combine(bibliotheque, "Launchbox"), "abc", true, "pc").ToList();
        Assert.Contains("--RAXO_LIBRARY=" + bibliotheque, args);
        Assert.Contains("--RAXO_PORT=8443", args);
        Assert.Contains("--RAXO_HOSTS=pc", args);
    }
}
