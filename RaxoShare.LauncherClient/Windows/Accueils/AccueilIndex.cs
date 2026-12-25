using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RaxoShare.LauncherClient;

// ---------- Nuit : les titres en grand, l'image à droite ----------
sealed class AccueilIndex : Grid
{
    readonly ContexteAccueil _contexte;
    readonly List<(Button Button, TextBlock Text)> _noms = [];

    readonly Panel _visuel = new()
    {
        IsHitTestVisible = false,
        OpacityMask = new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative),
            EndPoint = new(1, 0, RelativeUnit.Relative),
            GradientStops = { new(Color.Parse("#00000000"), 0), new(Colors.Black, .5) },
        },
    };

    readonly ContentControl _note = new()
    {
        VerticalAlignment = VerticalAlignment.Bottom,
        HorizontalAlignment = HorizontalAlignment.Right,
        Margin = new(0, 0, 60, 48),
    };

    int _position = -1;

    public AccueilIndex(ContexteAccueil contexte)
    {
        _contexte = contexte;
        ColumnDefinitions = new("7*,5*");
        var liste = Ui.Column(2);
        liste.Margin = new(Page.Side, 24, 0, 70);

        for (var i = 0; i < contexte.Games.Count; i++)
        {
            var rang = i;
            var jeu = contexte.Games[i];

            var texte = new TextBlock
            {
                Text = jeu.Title,
                FontSize = 44,
                FontFamily = Ui.Display,
                FontWeight = FontWeight.Light,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = Ui.Ink,
            };

            if (FonctionsWindows.Animations)
            {
                texte.Transitions =
                [
                    new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(180) },
                ];
            }

            var bouton = Accueils.Plain(
                new Border
                {
                    Padding = new(0, 4),
                    Background = Brushes.Transparent,
                    Child = texte,
                },
                () => contexte.Open(jeu),
                jeu.Title
            );

            bouton.HorizontalAlignment = HorizontalAlignment.Stretch;
            bouton.PointerMoved += (_, _) => Choisir(rang);
            bouton.GotFocus += (_, _) => Choisir(rang);
            liste.Children.Add(bouton);
            _noms.Add((bouton, texte));
        }

        var vue = new ScrollViewer { Content = liste };
        Mouvements.SmoothWheel(vue);
        Children.AddRange([_visuel.Cell(0, 1), vue.Cell(0, 0, 1, 2), _note.Cell(0, 1)]);

        this.Listen(cle =>
        {
            if (cle is Key.Up or Key.Down)
            {
                Choisir(Math.Clamp(_position + (cle == Key.Down ? 1 : -1), 0, _noms.Count - 1));
                _noms[_position].Button.BringIntoView();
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

        Choisir(contexte.First);
    }

    void Choisir(int i)
    {
        if (i == _position)
        {
            return;
        }

        _position = i;
        var jeu = _contexte.Games[i];
        _contexte.Seen(jeu.Id);

        for (var rang = 0; rang < _noms.Count; rang++)
        {
            _noms[rang].Text.Opacity = rang == i ? 1 : .42;
        }

        Fondus.Replace(_visuel, VisuelsJeu.Backdrop(_contexte.S, jeu, 1280));
        var faits = Ui.Text($"{VisuelsJeu.Facts(jeu with { HasLogo = false })}, {_contexte.State(jeu)}", 16);

        _note.Content = new Border
        {
            Background = Ui.Hex("#CC000000"),
            Padding = new(20, 16),
            Child = Ui.Column(14, faits, _contexte.Actions(jeu)),
        };
    }
}
