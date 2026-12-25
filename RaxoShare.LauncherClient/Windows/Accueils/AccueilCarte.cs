using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RaxoShare.LauncherClient;

// ---------- Monde des blocs : une carte, un jeu par niveau ----------
sealed class AccueilCarte : Grid
{
    const double Ecart = 208;
    readonly ContexteAccueil _contexte;
    readonly ScrollViewer _vue;

    readonly ContentControl _signature = new()
    {
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new(40, 0, 40, 0),
        MinHeight = 178,
    };

    readonly List<Button> _noeuds = [];
    readonly Control _temoin;
    int _position = -1;

    static double Y(int i) => 246 + 58 * Math.Sin(i * 1.15);

    sealed class Trail(int compte) : Control
    {
        static readonly IBrush Pierre = Ui.Hex("#fff4cf");
        static readonly IBrush Bord = Ui.Hex("#5a2a06");

        public override void Render(DrawingContext c)
        {
            for (var i = 0; i < compte - 1; i++)
            {
                for (var rang = 1; rang < 8; rang++)
                {
                    double avancee = rang / 8.0;
                    double x = 130 + (i + avancee) * Ecart;
                    double y = Y(i) + (Y(i + 1) - Y(i)) * avancee;
                    c.FillRectangle(Bord, new Rect(x - 8, y - 5, 16, 14));
                    c.FillRectangle(Pierre, new Rect(x - 5, y - 2, 10, 8));
                }
            }
        }
    }

    public AccueilCarte(ContexteAccueil contexte)
    {
        _contexte = contexte;
        RowDefinitions = new("Auto,*");
        var largeur = 260 + (contexte.Games.Count - 1) * Ecart;
        var carte = new Canvas { Width = largeur, Height = 350 };
        carte.Children.Add(new Trail(contexte.Games.Count) { Width = largeur, Height = 350 });

        for (var i = 0; i < contexte.Games.Count; i++)
        {
            var rang = i;
            var jeu = contexte.Games[i];

            var boite = new Boite3D(contexte.S, jeu, .84)
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new(0, 0, 0, 34),
            };

            var marge = new Border
            {
                Width = 84,
                Height = 30,
                CornerRadius = new(15),
                BorderThickness = new(4),
                BorderBrush = Ui.Hex("#5a2a06"),
                Background = contexte.Ready(jeu) ? Ui.Hex("#ffc22e") : Ui.Hex("#d3261f"),
            }.At(HorizontalAlignment.Center, VerticalAlignment.Bottom, new(0, 0, 0, 10));

            var bouton = Accueils.Plain(
                new Panel
                {
                    Width = 150,
                    Height = 220,
                    Background = Brushes.Transparent,
                    Children = { marge, boite },
                },
                () => contexte.Open(jeu),
                jeu.Title
            );

            boite.Follow(bouton);
            bouton.PointerEntered += (_, _) => Choisir(rang, false);
            bouton.GotFocus += (_, _) => Choisir(rang, false);
            Canvas.SetLeft(bouton, 130 + i * Ecart - 75);
            Canvas.SetTop(bouton, Y(i) - 188);
            carte.Children.Add(bouton);
            _noeuds.Add(bouton);
        }

        _temoin = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M14 0 28 14H20V28H8V14H0z"),
            Fill = Ui.Acc,
            IsHitTestVisible = false,
        };

        carte.Children.Add(_temoin);

        _vue = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = carte,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new(0, 0, 0, 62),
        };

        if (FonctionsWindows.Animations)
        {
            _vue.Transitions =
            [
                new VectorTransition
                {
                    Property = ScrollViewer.OffsetProperty,
                    Duration = TimeSpan.FromMilliseconds(420),
                    Easing = new CubicEaseOut(),
                },
            ];
        }

        _vue.AddHandler(
            PointerWheelChangedEvent,
            (_, evenement) =>
            {
                Defiler(_vue.Offset.X - evenement.Delta.Y * Ecart);
                evenement.Handled = true;
            },
            Avalonia.Interactivity.RoutingStrategies.Tunnel
        );

        Children.AddRange([_signature, _vue.Cell(1)]);

        this.Listen(cle =>
        {
            if (cle is Key.Left or Key.Right)
            {
                Choisir(_position + (cle == Key.Right ? 1 : -1), true);
            }
            else if (cle == Key.Enter)
            {
                contexte.Open(contexte.Games[_position]);
            }
            else
            {
                return false;
            }

            return true;
        });

        Choisir(contexte.First, false);

        _vue.AttachedToVisualTree += (_, _) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(
                () => Choisir(_position, true),
                Avalonia.Threading.DispatcherPriority.Background
            );
    }

    void Defiler(double x) =>
        _vue.Offset = new(Math.Clamp(x, 0, Math.Max(0, _vue.Extent.Width - _vue.Viewport.Width)), 0);

    void Choisir(int i, bool suivre)
    {
        i = Math.Clamp(i, 0, _noeuds.Count - 1);

        if (suivre)
        {
            Defiler(130 + i * Ecart - _vue.Viewport.Width / 2);
        }

        if (i == _position)
        {
            return;
        }

        _position = i;
        var jeu = _contexte.Games[i];
        _contexte.Seen(jeu.Id);
        Canvas.SetLeft(_temoin, 130 + i * Ecart - 14);
        Canvas.SetTop(_temoin, Y(i) + 34);
        var titre = Ui.Title(jeu.Title, 34);
        titre.MaxLines = 2;
        titre.TextTrimming = TextTrimming.CharacterEllipsis;
        titre.LineHeight = 30;

        var texte = Ui.Column(
            12,
            new TextBlock
            {
                Text = $"MONDE {i / 4 + 1}-{i % 4 + 1}",
                FontFamily = Ui.Display,
                FontSize = 13,
                Foreground = Ui.Sun,
            },
            titre,
            Accueils.Short($"{VisuelsJeu.Facts(jeu with { HasLogo = false })}, {_contexte.State(jeu)}", 15, Ui.Mut)
        );

        texte.VerticalAlignment = VerticalAlignment.Center;
        var actions = _contexte.Actions(jeu);
        actions.VerticalAlignment = VerticalAlignment.Center;

        _signature.Content = new Border
        {
            Background = Ui.Solid,
            BorderBrush = Ui.Hex("#5a2a06"),
            BorderThickness = new(5),
            CornerRadius = new(6),
            Padding = new(26, 20),
            Child = new Grid
            {
                ColumnDefinitions = new("520,Auto"),
                ColumnSpacing = 34,
                Children = { texte, actions.Cell(0, 1) },
            },
        };
    }
}
