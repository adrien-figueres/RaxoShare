using Microsoft.VisualBasic.FileIO;

namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Déplace un dossier avec la fenêtre d'avancement de Windows, même d'un disque à l'autre.</summary>
public static class DeplaceurDossiers
{
    public static void Deplacer(string source, string destination)
    {
        try
        {
            FileSystem.MoveDirectory(source, destination, UIOption.AllDialogs, UICancelOption.ThrowException);
        }
        catch (OperationCanceledException)
        {
            throw new ProblemeException("Le déplacement a été annulé.");
        }
    }

    public static bool EstVide(string dossier)
    {
        return !Directory.Exists(dossier) || !Directory.EnumerateFileSystemEntries(dossier).Any();
    }
}
