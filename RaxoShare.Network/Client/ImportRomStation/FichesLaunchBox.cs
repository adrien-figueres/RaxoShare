using System.Diagnostics;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Lit et corrige les fichiers XML de LaunchBox. Une sauvegarde est faite avant chaque écriture.</summary>
public sealed class FichesLaunchBox(DossiersImport dossiers)
{
    /// <summary>LaunchBox ouvert écraserait nos changements en se fermant.</summary>
    public static bool EstOuvert()
    {
        return Process.GetProcessesByName("LaunchBox").Length > 0 || Process.GetProcessesByName("BigBox").Length > 0;
    }

    public int NombreJeux(Emulateur emulateur)
    {
        var nombre = 0;

        foreach (var fiches in FichesExistantes(emulateur))
        {
            nombre += XDocument.Load(fiches).Root!.Elements("Game").Count();
        }

        return nombre;
    }

    /// <summary>Après un déplacement, les jeux gardent leur fiche et leur temps de jeu : seul leur chemin change.</summary>
    public void DeplacerChemins(Emulateur emulateur, string ancien, string nouveau)
    {
        foreach (var fiches in FichesExistantes(emulateur))
        {
            var document = XDocument.Load(fiches);
            var modifie = false;

            foreach (var chemin in document.Root!.Elements().Elements("ApplicationPath"))
            {
                // Raccourci (steam://...) ou fiche sans fichier.
                if (chemin.Value == "" || chemin.Value.Contains("://"))
                {
                    continue;
                }

                var complet = Path.GetFullPath(chemin.Value, dossiers.LaunchBox);

                if (!DossiersImport.EstDans(complet, ancien))
                {
                    continue;
                }

                var relatif = Path.GetRelativePath(ancien, complet);

                // Relatif au dossier de LaunchBox si c'est le même disque, comme LaunchBox le fait lui-même.
                chemin.Value = Path.GetRelativePath(dossiers.LaunchBox, Path.Combine(nouveau, relatif));
                modifie = true;
            }

            if (modifie)
            {
                Enregistrer(document, fiches);
            }
        }
    }

    /// <summary>L'import ne modifie pas un émulateur déjà connu de LaunchBox : ses options sont changées ici.</summary>
    public void ChangerOptions(Emulateur emulateur, string options)
    {
        var fichier = Path.Combine(dossiers.LaunchBox, "Data", "Emulators.xml");

        if (!File.Exists(fichier))
        {
            return;
        }

        var document = XDocument.Load(fichier);

        var id = document
            .Root!.Elements("Emulator")
            .FirstOrDefault(fiche => (string?)fiche.Element("Title") == emulateur.Nom)
            ?.Element("ID")
            ?.Value;

        if (id is null)
        {
            return;
        }

        foreach (var lien in document.Root!.Elements("EmulatorPlatform"))
        {
            var memeEmulateur = (string?)lien.Element("Emulator") == id;

            if (memeEmulateur && emulateur.Consoles.Contains((string?)lien.Element("Platform") ?? ""))
            {
                lien.SetElementValue("CommandLine", options);
            }
        }

        Enregistrer(document, fichier);
    }

    IEnumerable<string> FichesExistantes(Emulateur emulateur)
    {
        return emulateur.Consoles.Select(dossiers.FichesDe).Where(File.Exists);
    }

    void Enregistrer(XDocument document, string fichier)
    {
        var sauvegarde = Path.Combine(dossiers.Sauvegardes, $"GestionEmulateurs-{DateTime.Now:yyyyMMdd-HHmmss}");
        Directory.CreateDirectory(sauvegarde);
        File.Copy(fichier, Path.Combine(sauvegarde, Path.GetFileName(fichier)), overwrite: true);

        var format = new XmlWriterSettings
        {
            Indent = true,
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        };

        using var sortie = XmlWriter.Create(fichier, format);
        document.Save(sortie);
    }
}
