using System.IO.Compression;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using RaxoShare.Network.Client;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

/// <summary>Vrai serveur HTTPS sur une bibliothèque fictive, dans un dossier temporaire.</summary>
public sealed class ServeurEssai : IAsyncLifetime
{
    public const string User = "adrien";
    public static readonly string Password = MotsDePasseEssai.Pour("fondateur");

    public readonly string Dir = Directory.CreateTempSubdirectory("raxoshare-").FullName;
    public readonly Uri Address = new($"https://localhost:{PortLibre()}/");
    public string Fingerprint = "";
    public DepotMembres Store = null!;
    public ServiceSauvegardes Backups => _app.Services.GetRequiredService<ServiceSauvegardes>();
    WebApplication _app = null!;

    static int PortLibre()
    {
        using var ecouteur = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        ecouteur.Start();
        return ((IPEndPoint)ecouteur.LocalEndpoint).Port;
    }

    void Ecrire(string relatif, string texte)
    {
        var chemin = Path.Combine(Dir, "lib", relatif);
        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
        File.WriteAllText(chemin, texte);
    }

    public async Task InitializeAsync()
    {
        Ecrire(
            "Launchbox/Data/Emulators.xml",
            """
            <LaunchBox>
              <Emulator><ID>E1</ID><Title>Emu</Title><ApplicationPath>..\Emulateurs\Emu\emu.exe</ApplicationPath><CommandLine>-x</CommandLine></Emulator>
              <EmulatorPlatform><Emulator>E1</Emulator><Platform>Console</Platform><CommandLine>-f -g</CommandLine><Default>true</Default><AutoExtract>true</AutoExtract></EmulatorPlatform>
            </LaunchBox>
            """
        );

        Ecrire(
            "Launchbox/Data/Platforms/Console.xml",
            """
            <LaunchBox>
              <Game><ID>ZIP</ID><Title>Jeu zip</Title><Platform>Console</Platform><ApplicationPath>..\Emulateurs\Emu\Roms\jeu.zip</ApplicationPath></Game>
              <Game><ID>CUE</ID><Title>Jeu disque</Title><Platform>Console</Platform><ApplicationPath>..\emulateurs\emu\roms\Disque\jeu.cue</ApplicationPath></Game>
              <Game><ID>STEAM</ID><Title>Steam</Title><Platform>Console</Platform><ApplicationPath>steam://rungameid/1</ApplicationPath></Game>
              <Game><ID>OUT</ID><Title>Dehors</Title><Platform>Console</Platform><ApplicationPath>..\Secret\secret.txt</ApplicationPath></Game>
            </LaunchBox>
            """
        );

        Ecrire("Secret/secret.txt", "secret");
        Ecrire("Launchbox/Images/Console/Fanart - Background/Jeu zip-01.jpg", "fond");
        Ecrire("Launchbox/Images/Console/Fanart - Background/Jeu zip-02.jpg", "fond 2");
        Ecrire("Launchbox/Images/Console/Clear Logo/France/Jeu zip-01.png", "logo fr");
        Ecrire("Launchbox/Images/Console/Clear Logo/Japan/Jeu zip-01.png", "logo jp");
        Ecrire("Launchbox/Images/Console/Screenshot - Gameplay/Jeu zip-01.png", "capture");
        Ecrire("Launchbox/Images/Console/Box - Spine/Jeu zip-01.jpg", "tranche");
        Ecrire("Launchbox/Images/Console/Box - Back - Reconstructed/Jeu zip-01.jpg", "dos");
        Ecrire("Launchbox/Videos/Console/Jeu zip-01.mp4", "film");
        Ecrire("Emulateurs/Emu/emu.exe", "MZ");
        Ecrire("Emulateurs/Emu/config.ini", "du serveur");
        Ecrire("Emulateurs/Emu/vide.txt", "");
        Ecrire("Emulateurs/Emu/Roms/Disque/jeu.cue", "FILE \"jeu piste.bin\" BINARY");
        Ecrire("Emulateurs/Emu/Roms/Disque/jeu piste.bin", new string('b', 3_000_000));

        using (var zip = ZipFile.Open(Path.Combine(Dir, "lib/Emulateurs/Emu/Roms/jeu.zip"), ZipArchiveMode.Create))
        {
            using (var sortie = new StreamWriter(zip.CreateEntry("lisez.txt").Open()))
            {
                sortie.Write("a");
            }

            using (var sortie = new StreamWriter(zip.CreateEntry("jeu.rom").Open()))
            {
                sortie.Write(new string('r', 5000));
            }
        }

        _app = ApplicationServeur.Build([
            $"--RAXO_DATA={Dir}/data",
            $"--RAXO_LIBRARY={Dir}/lib",
            $"--RAXO_PORT={Address.Port}",
            $"--RAXO_RELEASES={Dir}",
            "--RAXO_MISES_A_JOUR=false",
        ]);

        await _app.StartAsync();
        Store = _app.Services.GetRequiredService<DepotMembres>();
        Assert.Throws<RefusException>(() => Store.Setup(new("MAUVAIS", User, Password)));
        Store.Setup(new(Store.SetupCode, User, Password));
        Fingerprint = (await ConnexionServeur.ProbeAsync(Address))!;
    }

    /// <summary>Remplace une donnée interne d'un service du serveur d'essai.</summary>
    public void Reload<T>(string champ, object valeur)
        where T : notnull =>
        typeof(T)
            .GetField(champ, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(_app.Services.GetRequiredService<T>(), valeur);

    /// <summary>Session web du fondateur.</summary>
    public SessionCompte Founder() => Store.Authenticate(Store.Login(new(User, Password, null))!.Token)!;

    public ConnexionServeur Connect(string nom, out string idAppareil)
    {
        var connexion = Store.Login(new(User, Password, nom))!;
        idAppareil = connexion.DeviceId!;
        return new(Address, Fingerprint, connexion.Token);
    }

    public SessionCompte Owner() => Store.Authenticate(Store.Login(new(User, Password, null))!.Token)!;

    public async Task DisposeAsync()
    {
        using var arret = new CancellationTokenSource(1000);
        await _app.StopAsync(arret.Token);
        await _app.DisposeAsync();
        Directory.Delete(Dir, true);
    }
}
