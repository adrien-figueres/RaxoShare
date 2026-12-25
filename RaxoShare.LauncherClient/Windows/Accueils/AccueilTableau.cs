using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

// ---------- Terminal : la liste complète, au clavier ----------
sealed class AccueilTableau : Grid
{
    sealed record Line(InfosJeu Game, string Text)
    {
        public override string ToString() => Text;
    }

    readonly ContexteAccueil _contexte;
    readonly ListBox _liste = new() { Classes = { "table" } };
    readonly ContentControl _carte = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };

    readonly TextBox _recherche = new()
    {
        PlaceholderText = "Filtrer (titre ou console)",
        MinHeight = 42,
        VerticalContentAlignment = VerticalAlignment.Center,
    };

    readonly TextBlock _compte = Ui.Text("", 14, Ui.Mut);

    public AccueilTableau(ContexteAccueil contexte)
    {
        _contexte = contexte;
        RowDefinitions = new("Auto,Auto,*");
        ColumnDefinitions = new("*,360");
        ColumnSpacing = 34;
        RowSpacing = 12;
        Margin = new(30, 18, 30, 14);

        static string Ajuster(string? texte, int longueur) =>
            (texte ?? "").Length > longueur ? texte![..(longueur - 1)] + "…" : (texte ?? "").PadRight(longueur);

        var tous = (contexte.S.AllGames.Count > 0 ? contexte.S.AllGames : contexte.Games)
            .OrderBy(jeu => jeu.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(jeu => new Line(
                jeu,
                $"{(contexte.Ready(jeu) ? "*" : " ")} {Ajuster(jeu.Title, 46)}  {Ajuster(jeu.Platform, 20)}  {Ajuster(jeu.Year, 5)} {(contexte.Ready(jeu) ? "installé" : Ui.Size(jeu.Size)), 9}"
            ))
            .ToList();

        _liste.ItemTemplate = new FuncDataTemplate<Line>(
            (ligne, _) =>
            {
                var texte = new TextBlock
                {
                    Text = ligne?.Text,
                    FontSize = 14.5,
                    FontFamily = Ui.Body,
                    TextWrapping = TextWrapping.NoWrap,
                };

                return texte;
            }
        );

        var entete = Ui.Text(
            $"  {"TITRE", -46}  {"CONSOLE", -20}  {"ANNÉE", -5} {"ÉTAT", 9}",
            14.5 / ThemeLauncher.Current.TextScale,
            Ui.Sun,
            true
        );

        entete.TextWrapping = TextWrapping.NoWrap;
        entete.Margin = new(10, 0);

        var haut = new Grid
        {
            ColumnDefinitions = new("*,Auto"),
            Children = { Ui.Column(4, Ui.Title($"> {contexte.Hello}_", 24), _compte), _recherche.Cell(0, 1) },
        };

        _recherche.Width = 360;
        Children.AddRange([haut.Cell(0, 0, 1, 2), entete.Cell(1), _liste.Cell(2), _carte.Cell(1, 1, 2)]);

        void Filtrer()
        {
            var recherche = _recherche.Text?.Trim() ?? "";

            var affiches = tous.Where(ligne =>
                    recherche == ""
                    || ligne.Game.Title.Contains(recherche, StringComparison.CurrentCultureIgnoreCase)
                    || ligne.Game.Platform.Contains(recherche, StringComparison.CurrentCultureIgnoreCase)
                )
                .ToList();

            _liste.ItemsSource = affiches;
            _compte.Text =
                $"{Ui.Plural(affiches.Count, "jeu", "jeux")}. * = installé sur ce PC. Entrée : ouvrir la fiche.";
            _liste.SelectedItem = affiches.FirstOrDefault(ligne => ligne.Game.Id == contexte.Start)
                ?? affiches.FirstOrDefault();
        }

        _recherche.TextChanged += (_, _) => Filtrer();
        _liste.SelectionChanged += (_, _) => Afficher();

        void Ouvrir()
        {
            if (_liste.SelectedItem is Line ligne)
            {
                contexte.Open(ligne.Game);
            }
        }

        _liste.DoubleTapped += (_, _) => Ouvrir();

        AddHandler(
            KeyDownEvent,
            (_, evenement) =>
            {
                if (evenement.Key == Key.Enter)
                {
                    Ouvrir();
                    evenement.Handled = true;
                }
                else if (evenement.Key is Key.Up or Key.Down && _liste.ItemCount > 0)
                {
                    _liste.SelectedIndex = Math.Clamp(
                        _liste.SelectedIndex + (evenement.Key == Key.Down ? 1 : -1),
                        0,
                        _liste.ItemCount - 1
                    );

                    _liste.ScrollIntoView(_liste.SelectedIndex);
                    SonsInterface.Play(GesteInterface.Survol);
                    evenement.Handled = true;
                }
            },
            Avalonia.Interactivity.RoutingStrategies.Tunnel
        );

        AttachedToVisualTree += (_, _) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(
                () =>
                {
                    _recherche.Focus();

                    if (_liste.SelectedIndex >= 0)
                    {
                        _liste.ScrollIntoView(_liste.SelectedIndex);
                    }
                },
                Avalonia.Threading.DispatcherPriority.Background
            );

        Filtrer();
    }

    void Afficher()
    {
        if (_liste.SelectedItem is not Line { Game: var jeu })
        {
            _carte.Content = null;
            return;
        }

        _contexte.Seen(jeu.Id);

        var jaquette = new Boite3D(_contexte.S, jeu, 1.5)
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new(0, 0, 0, 10),
        };

        _carte.Content = new Border
        {
            BorderBrush = Ui.Mut,
            BorderThickness = new(1),
            Padding = new(20),
            Child = new ScrollViewer
            {
                Content = Ui.Column(
                    12,
                    jaquette,
                    Ui.Title(jeu.Title, 21),
                    Ui.Text(VisuelsJeu.Facts(jeu with { HasLogo = false }), 14, Ui.Mut),
                    _contexte.Actions(jeu),
                    Accueils.Notes(jeu, 8, 13)
                ),
            },
        };
    }
}
