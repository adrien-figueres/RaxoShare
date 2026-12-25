#:project ../../RaxoShare.Network/Client/RaxoShare.Network.Client.csproj
#:property PublishAot=false

// Passe en mode portable les émulateurs de la bibliothèque du serveur : réglages, BIOS et sauvegardes du profil Windows
// sont copiés dans le dossier de chaque émulateur. Les originaux ne sont jamais effacés.
// À lancer sur le PC où ces émulateurs sont réglés, APRÈS la mise à jour du serveur : une version plus ancienne donnerait
// ces fichiers personnels à tout le monde.
//   dotnet run RaxoShare.Setup\Outils\RendrePortables.cs -- "E:\Emulateurs"
using RaxoShare.Commun;
using RaxoShare.Network.Client;

if (args.Length != 1 || !Directory.Exists(args[0]))
{
    Console.Error.WriteLine("Indiquez le dossier des émulateurs, par exemple \"E:\\Emulateurs\".");
    return 1;
}

var reglages = new ReglagesEmulateurs();
var echecs = 0;

foreach (var dossier in Directory.GetDirectories(args[0]))
{
    var executable = Directory
        .GetFiles(dossier, "*.exe")
        .FirstOrDefault(programme => ProfilEmulateur.Trouver(Path.GetFileName(programme)) is not null);

    if (executable is null)
    {
        continue;
    }

    try
    {
        if (reglages.MakePortable(Path.GetFileName(executable), executable))
        {
            Console.WriteLine($"{Path.GetFileName(dossier)} : passé en mode portable.");
        }
        else
        {
            Console.WriteLine($"{Path.GetFileName(dossier)} : déjà portable.");
        }
    }
    catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
    {
        echecs++;
        Console.Error.WriteLine($"{Path.GetFileName(dossier)} : {erreur.Message}");
    }
}

return echecs;
