using System.Text.RegularExpressions;

namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Jeux que RomStation a téléchargés : un dossier « Titre - 1234 » chacun, avec « files » et « images ».</summary>
public sealed partial class TelechargementsRomStation(DossiersImport dossiers)
{
    public List<JeuEnAttente> Lister()
    {
        var jeux = new List<JeuEnAttente>();

        foreach (var dossier in Dossiers())
        {
            var fichiers = FichiersDe(dossier);

            if (fichiers.Count == 0)
            {
                continue;
            }

            var titre = Numero().Replace(Path.GetFileName(dossier), "");
            string? jaquette = Path.Combine(dossier, "images", "cover.png");

            if (!File.Exists(jaquette))
            {
                jaquette = null;
            }

            var taille = fichiers.Sum(fichier => new FileInfo(fichier).Length);
            jeux.Add(new JeuEnAttente(titre, dossier, jaquette, fichiers, taille));
        }

        return jeux;
    }

    /// <summary>Noms des dossiers : change dès qu'un jeu arrive ou s'en va.</summary>
    public string Empreinte()
    {
        return string.Join('|', Dossiers());
    }

    /// <summary>Supprime le dossier d'un jeu dont tous les fichiers viennent d'être rangés : il n'y reste que sa jaquette.</summary>
    public void Nettoyer(JeuEnAttente jeu)
    {
        if (Directory.Exists(jeu.Dossier) && FichiersDe(jeu.Dossier).Count == 0)
        {
            Directory.Delete(jeu.Dossier, true);
        }
    }

    string[] Dossiers()
    {
        if (!Directory.Exists(dossiers.Telechargements))
        {
            return [];
        }

        return Directory.GetDirectories(dossiers.Telechargements);
    }

    static List<string> FichiersDe(string dossier)
    {
        var contenu = Path.Combine(dossier, "files");

        if (!Directory.Exists(contenu))
        {
            return [];
        }

        return Directory.EnumerateFiles(contenu, "*", SearchOption.AllDirectories).ToList();
    }

    [GeneratedRegex(@"\s+-\s+\d+$")]
    private static partial Regex Numero();
}
