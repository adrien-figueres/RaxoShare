using Avalonia.Controls;
using Avalonia.Layout;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Choix du thème, ouvert depuis le profil ou les réglages. Un clic l'applique et l'enregistre dans le compte.
/// </summary>
sealed class PageThemes(Bureau bureau) : Page(bureau)
{
    public override string Section => "profile";

    protected override string Key() => $"{S.Me?.Id}|{S.Online}";

    protected override Control Build()
    {
        Ambiance.Rest();
        var membre = S.Me is { Guest: false };

        string explication;

        if (membre)
        {
            explication =
                "Cliquez sur un thème pour l'appliquer. Il est enregistré dans votre compte et vous suit sur vos autres PC.";
        }
        else
        {
            explication = "Les thèmes sont enregistrés dans un compte. Connectez-vous pour en choisir un.";
        }

        var corps = Ui.Column(
            44,
            Ui.Column(
                18,
                Ui.Row(0, Ui.Button("Retour", Shell.Back)),
                Ui.Title("Thèmes", 50),
                Ui.Text(explication, 16, Ui.Mut)
            )
        );

        foreach (var groupe in ThemeLauncher.All.GroupBy(theme => theme.Group))
        {
            var cartes = groupe.Select(theme => Carte(theme, membre && S.Online)).ToList();

            if (cartes.Count == 1)
            {
                cartes[0].MaxWidth = 860;
                cartes[0].HorizontalAlignment = HorizontalAlignment.Left;
            }

            corps.Children.Add(Part(groupe.Key, cartes.Count == 1 ? cartes[0] : new GrilleCartes(290, cartes, 24)));
        }

        return corps;
    }

    /// <summary>
    /// Le thème par défaut est seul dans son groupe : sa miniature est à gauche du texte, pas au-dessus.
    /// </summary>
    static Control MettreEnPage(ThemeLauncher theme, Control texte)
    {
        if (theme != ThemeLauncher.All[0])
        {
            return Ui.Column(0, new ApercuTheme(theme), texte);
        }

        texte.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(texte, 1);
        return new Grid { ColumnDefinitions = new("400,*"), Children = { new ApercuTheme(theme), texte } };
    }

    Control Carte(ThemeLauncher theme, bool autorise)
    {
        var actif = theme == ThemeLauncher.Current;
        var nom = Ui.Title(theme.Name, 22);
        var entete = new DockPanel { LastChildFill = false, Children = { nom } };

        if (actif)
        {
            var repere = new Border
            {
                Background = Ui.Acc,
                CornerRadius = Ui.R(13),
                Padding = new(12, 4),
                VerticalAlignment = VerticalAlignment.Center,
                Child = Ui.Text("Utilisé", 13, Ui.AccInk, true),
            };

            DockPanel.SetDock(repere, Dock.Right);
            entete.Children.Insert(0, repere);
        }

        var texte = Ui.Column(6, entete, Ui.Text(theme.About, 15, Ui.Mut));
        texte.Margin = new(20, 16, 20, 20);

        var carte = new Border
        {
            CornerRadius = Ui.R(26),
            ClipToBounds = true,
            Background = Ui.Panel,
            BorderThickness = new(3),
            BorderBrush = actif ? Ui.Acc : Ui.Veil(.12),
            Child = MettreEnPage(theme, texte),
        };

        var bouton = VisuelsJeu.Bare(
            carte,
            () =>
            {
                if (!actif)
                {
                    Shell.ChooseTheme(theme.Id);
                }
            },
            actif ? $"Thème {theme.Name}, utilisé" : $"Appliquer le thème {theme.Name}"
        );

        bouton.IsEnabled = autorise;
        bouton.VerticalAlignment = VerticalAlignment.Top;
        return bouton;
    }
}
