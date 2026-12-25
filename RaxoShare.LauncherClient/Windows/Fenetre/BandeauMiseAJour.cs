using Avalonia.Controls;
using Avalonia.Layout;

namespace RaxoShare.LauncherClient;

/// <summary>Bandeau en haut de l'écran quand le serveur propose un launcher plus récent.</summary>
sealed class BandeauMiseAJour : Border
{
    readonly TextBlock _texte = Ui.Text("", 16, null, true);

    public BandeauMiseAJour(Action installer, Action reporter)
    {
        var precision = Ui.Text("L'installation prend moins d'une minute.", 14, Ui.Mut);
        var annonce = Ui.Tile(Ui.Column(2, _texte, precision), installer, "Mettre à jour le launcher");
        var boutons = Ui.Row(
            10,
            Ui.Button("Mettre à jour", installer, true),
            Ui.Button("Plus tard", reporter)
        );

        annonce.Padding = new(10, 4);
        annonce.VerticalAlignment = VerticalAlignment.Center;
        boutons.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(boutons, Dock.Right);

        IsVisible = false;
        Background = Ui.Solid;
        BorderBrush = Ui.Acc;
        BorderThickness = new(0, 0, 0, 3);
        Padding = new(24, 10, DecorationFenetre.Largeur, 10); // les boutons de la fenêtre sont à droite
        Child = new DockPanel { Children = { boutons, annonce } };
    }

    public void Update(SessionLauncher session)
    {
        IsVisible = session.ShowUpdateBanner;

        if (IsVisible)
        {
            _texte.Text = $"Une nouvelle version du launcher est disponible : {session.Info!.LauncherVersion}";
        }
    }
}
