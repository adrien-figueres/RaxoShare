using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RaxoShare.Network.Client.ImportRomStation;

namespace RaxoShare.LauncherClient;

/// <summary>Un émulateur de ce PC. Des jeux peuvent être déposés dessus.</summary>
sealed class CarteEmulateurImport : Border
{
    public Emulateur Emulateur { get; }

    public CarteEmulateurImport(AtelierImport atelier, Emulateur emulateur, Action modifier, Action retirer)
    {
        Emulateur = emulateur;
        Background = Ui.Panel;
        CornerRadius = Ui.R(26);
        Padding = new(24);

        var programme = atelier.Dossiers.ProgrammeDe(emulateur);
        var icone = Ui.Picture(LireIcone(programme), Stretch.Uniform);
        icone.Width = 48;
        icone.Height = 48;

        var nombre = atelier.NombreJeux(emulateur);
        var note = Ui.Plural(nombre, "jeu dans LaunchBox", "jeux dans LaunchBox");
        var couleur = Ui.Ok;

        if (nombre == 0)
        {
            note = "Aucun jeu dans LaunchBox";
            couleur = Ui.Mut;
        }

        if (!File.Exists(programme))
        {
            note = "Programme introuvable";
            couleur = Ui.Bad;
        }

        var textes = Ui.Column(
            3,
            Ui.Text(emulateur.Nom, 18, null, true),
            Ui.Text(string.Join(", ", emulateur.Consoles), 14, Ui.Mut),
            Ui.Text(note, 14, couleur)
        );

        textes.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(textes, 1);

        var entete = new Grid
        {
            ColumnDefinitions = new("Auto,*"),
            ColumnSpacing = 18,
            Children = { icone, textes },
        };

        var boutons = Ui.Row(
            8,
            ElementsForum.Small("Ses jeux", () => OuvrirDossier(atelier.Dossiers.JeuxDe(emulateur))),
            ElementsForum.Small("Modifier", modifier),
            ElementsForum.Confirm(
                "Retirer",
                "Ses fichiers et ses jeux restent sur le disque et dans LaunchBox.",
                retirer
            )
        );

        Child = Ui.Column(18, entete, boutons);
    }

    static void OuvrirDossier(string dossier)
    {
        Directory.CreateDirectory(dossier);
        System.Diagnostics.Process.Start("explorer.exe", [dossier])?.Dispose();
    }

    static Task<Bitmap?> LireIcone(string programme)
    {
        return Task.Run(() =>
        {
            if (!File.Exists(programme))
            {
                return null;
            }

            using var icone = System.Drawing.Icon.ExtractAssociatedIcon(programme);

            if (icone is null)
            {
                return null;
            }

            using var image = icone.ToBitmap();
            using var memoire = new MemoryStream();
            image.Save(memoire, System.Drawing.Imaging.ImageFormat.Png);
            memoire.Position = 0;

            return new Bitmap(memoire);
        });
    }
}
