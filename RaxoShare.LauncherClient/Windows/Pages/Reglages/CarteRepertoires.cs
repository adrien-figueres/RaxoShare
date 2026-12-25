using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using RaxoShare.Network.Client;

namespace RaxoShare.LauncherClient;

/// <summary>Réglages : un répertoire par type de contenu, avec la place restante sur son disque.</summary>
sealed class CarteRepertoires : UserControl
{
    readonly Bureau _bureau;
    SessionLauncher S => _bureau.Session;

    public CarteRepertoires(Bureau bureau)
    {
        _bureau = bureau;
        Construire();
    }

    static string Icone(string type) =>
        type switch
        {
            RepertoiresLocaux.Games =>
                "M7 7h10a5 5 0 0 1 5 5v1a4 4 0 0 1-7 2.6H9A4 4 0 0 1 2 13v-1a5 5 0 0 1 5-5zM7 10v3M5.5 11.5h3M16 11h.01M18 13h.01",
            RepertoiresLocaux.Emulators => "M7 7h10v10H7zM10 3v4M14 3v4M10 17v4M14 17v4M3 10h4M3 14h4M17 10h4M17 14h4",
            RepertoiresLocaux.Images => "M3 5h18v14H3zM3 16l5-5 4 4 3-3 6 6M15.5 9h.01",
            RepertoiresLocaux.Videos => "M3 5h18v14H3zM10 9l5 3-5 3z",
            RepertoiresLocaux.Music =>
                "M9 18V6l11-2v12M9 18a3 3 0 1 1-6 0 3 3 0 0 1 6 0zM20 16a3 3 0 1 1-6 0 3 3 0 0 1 6 0z",
            RepertoiresLocaux.Documents => "M6 3h8l5 5v13H6zM14 3v5h5M9 13h7M9 17h5",
            RepertoiresLocaux.Captures => "M4 7h4l2-3h4l2 3h4v12H4zM15.5 13a3.5 3.5 0 1 1-7 0 3.5 3.5 0 0 1 7 0z",
            _ => "M4 4h16v5H4zM5.5 9v11h13V9M10 13h4",
        };

    void Construire()
    {
        var repertoires = S.Settings.Paths;

        var grille = new UniformGrid
        {
            Columns = 2,
            RowSpacing = 14,
            ColumnSpacing = 14,
        };

        grille.Children.AddRange(RepertoiresLocaux.All.Select(type => Tuile(type, repertoires)));

        var toutRanger = Ui.Button(
            "Un seul dossier pour tout",
            () =>
                _bureau.Run(async () =>
                {
                    if (await ChoisirAsync("Dossier qui contiendra tout", repertoires.Root) is { } chemin)
                    {
                        Definir(await Task.Run(() => repertoires.Everything(chemin)));
                    }
                }),
            true
        );

        Button? remettre = null;

        if (S.Settings.Folders is not null)
        {
            remettre = Ui.Button("Tout remettre par défaut", () => Definir(null));
        }

        Content = Ui.Card(
            Ui.Column(
                18,
                Ui.Title("Mes répertoires"),
                Ui.Text(
                    "Choisissez où ce PC range chaque type de contenu. Ce qui est déjà installé reste à sa place et continue de fonctionner.",
                    16,
                    Ui.Mut
                ),
                grille,
                Ui.Row(12, toutRanger, remettre),
                Ui.Text($"Dossier principal : {repertoires.Root}", 14, Ui.Mut)
            )
        );
    }

    Border Tuile(TypeContenu type, RepertoiresLocaux repertoires)
    {
        var dossier = repertoires.For(type.Id);

        var icone = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(Icone(type.Id)),
            Stroke = Ui.Acc,
            StrokeThickness = 2,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Width = 30,
            Height = 30,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var chemin = Ui.Text(dossier, 14, null, true);
        chemin.TextWrapping = TextWrapping.NoWrap;
        chemin.TextTrimming = TextTrimming.PrefixCharacterEllipsis;
        chemin.MaxLines = 1;
        ToolTip.SetTip(chemin, dossier);

        var barre = new ProgressBar
        {
            Minimum = 0,
            Maximum = 1,
            MinWidth = 0,
            Height = 6,
            MinHeight = 6,
            CornerRadius = new(3),
            Foreground = Ui.Acc,
            Background = Ui.Veil(.12),
        };

        var place = Ui.Text("…", 13, Ui.Mut);
        AfficherPlace(dossier, barre, place);

        Button? remettre = null;

        if (repertoires.Custom(type.Id) is not null)
        {
            remettre = PetitBouton("Par défaut", type, () => Definir(repertoires.With(type.Id, null)));
        }

        return new Border
        {
            Background = Ui.Veil(.06),
            CornerRadius = Ui.R(20),
            Padding = new(20),
            Child = Ui.Column(
                12,
                Entete(type, icone),
                chemin,
                Ui.Column(5, barre, place),
                Ui.Wrap(
                    8,
                    new Control?[]
                    {
                        PetitBouton("Changer", type, () => Changer(type, repertoires)),
                        PetitBouton("Ouvrir", type, () => Ouvrir(dossier)),
                        remettre,
                    }.OfType<Control>()
                )
            ),
        };
    }

    static DockPanel Entete(TypeContenu type, Control icone)
    {
        icone.Margin = new(0, 0, 14, 0);
        DockPanel.SetDock(icone, Dock.Left);

        return new DockPanel
        {
            Children = { icone, Ui.Column(1, Ui.Title(type.Name, 20), Ui.Text(type.Description, 13, Ui.Mut)) },
        };
    }

    static Button PetitBouton(string texte, TypeContenu type, Action auClic)
    {
        var bouton = Ui.Button(texte, auClic);
        bouton.MinHeight = 38;
        bouton.Padding = new Thickness(16, 4);
        bouton.FontSize = 14;
        AutomationProperties.SetName(bouton, $"{texte} : {type.Name}");
        return bouton;
    }

    void Changer(TypeContenu type, RepertoiresLocaux repertoires) =>
        _bureau.Run(async () =>
        {
            if (await ChoisirAsync($"Répertoire : {type.Name}", repertoires.For(type.Id)) is not { } choisi)
            {
                return;
            }

            var retenu = await Task.Run(() => repertoires.Prepare(type.Id, choisi));
            Definir(repertoires.With(type.Id, retenu));
            S.Notify($"{type.Name} : {retenu}");
        });

    void Ouvrir(string dossier) =>
        _bureau.Run(async () =>
        {
            await Task.Run(() => Directory.CreateDirectory(dossier));
            Process.Start("explorer.exe", [dossier]).Dispose();
        });

    // Un disque réseau éteint peut mettre longtemps à répondre : jamais sur le thread de l'interface.
    static async void AfficherPlace(string dossier, ProgressBar barre, TextBlock texte)
    {
        var (libre, total) = await Task.Run(() => RepertoiresLocaux.Space(dossier));

        if (total > 0)
        {
            barre.Value = 1 - (double)libre / total;
            texte.Text = $"{Ui.Size(libre)} libres sur {Ui.Size(total)}";
        }
        else
        {
            barre.Value = 0;
            texte.Text = "Disque inaccessible";
        }
    }

    async Task<string?> ChoisirAsync(string titre, string depart)
    {
        var stockage = TopLevel.GetTopLevel(this)!.StorageProvider;

        var choisis = await stockage.OpenFolderPickerAsync(
            new() { Title = titre, SuggestedStartLocation = await stockage.TryGetFolderFromPathAsync(depart) }
        );

        return choisis.Count > 0 ? choisis[0].TryGetLocalPath() : null;
    }

    void Definir(Dictionary<string, string>? choisis)
    {
        S.SetFolders(choisis);
        Construire();
    }
}
