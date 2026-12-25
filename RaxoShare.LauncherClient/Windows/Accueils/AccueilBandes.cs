using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

// ---------- Zone émeraude : bandes inclinées qui s'ouvrent ----------
sealed class AccueilBandes : Grid
{
    const double Inclinaison = 13;

    /// <summary>Partage la largeur selon des parts qui évoluent en douceur.</summary>
    sealed class Strips : Panel
    {
        readonly List<double> _maintenant = [];
        readonly Stopwatch _horloge = Stopwatch.StartNew();
        double _dernier;
        int _ouvrir;
        bool _enCours;

        public void Open(int i)
        {
            _ouvrir = i;

            if (_maintenant.Count != Children.Count || !FonctionsWindows.Animations)
            {
                _maintenant.Clear();
                _maintenant.AddRange(Children.Select((_, rang) => Objectif(rang)));
                InvalidateArrange();
                return;
            }

            if (_enCours)
            {
                return;
            }

            _enCours = true;
            _dernier = _horloge.Elapsed.TotalSeconds;
            Avancer();
        }

        double Objectif(int rang) => rang == _ouvrir ? 4.2 : 1;

        void Avancer()
        {
            if (TopLevel.GetTopLevel(this) is not { } haut)
            {
                _enCours = false;
                return;
            }

            haut.RequestAnimationFrame(_ =>
            {
                var temps = _horloge.Elapsed.TotalSeconds;
                var avancee = 1 - Math.Exp(-(temps - _dernier) * 11);
                _dernier = temps;
                _enCours = false;

                for (var rang = 0; rang < _maintenant.Count; rang++)
                {
                    _maintenant[rang] += (Objectif(rang) - _maintenant[rang]) * avancee;

                    if (Math.Abs(Objectif(rang) - _maintenant[rang]) > .004)
                    {
                        _enCours = true;
                    }
                }

                InvalidateArrange();

                if (_enCours)
                {
                    Avancer();
                }
            });
        }

        protected override Size MeasureOverride(Size available)
        {
            foreach (var controle in Children)
            {
                controle.Measure(available);
            }

            return new(available.Width, available.Height);
        }

        protected override Size ArrangeOverride(Size final)
        {
            double somme = _maintenant.Sum();
            double valeur = 0;

            for (var rang = 0; rang < Children.Count; rang++)
            {
                var largeur = final.Width * _maintenant[rang] / somme;
                Children[rang].Arrange(new Rect(valeur + 4, 0, Math.Max(0, largeur - 8), final.Height));
                valeur += largeur;
            }

            return final;
        }
    }

    readonly ContexteAccueil _contexte;
    readonly Strips _bandes = new();
    readonly List<InfosJeu> _jeux;
    readonly List<Border> _images = [];
    readonly ContentControl _infos = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    int _position = -1;

    public AccueilBandes(ContexteAccueil contexte)
    {
        _contexte = contexte;
        RowDefinitions = new("*,Auto");
        ClipToBounds = true;
        _jeux = [.. contexte.Games.Take(9)];

        for (var i = 0; i < _jeux.Count; i++)
        {
            var rang = i;
            var jeu = _jeux[i];

            // L'image est redressée à l'intérieur de la bande inclinée, et agrandie pour couvrir les coins.
            var visuel = new Panel
            {
                Children = { VisuelsJeu.Backdrop(contexte.S, jeu, 960) },
                RenderTransform = new TransformGroup
                {
                    Children = { new SkewTransform(Inclinaison, 0), new ScaleTransform(1.35, 1.02) },
                },
                MinWidth = 560,
                HorizontalAlignment = HorizontalAlignment.Center,
            };

            var cadre = new Border
            {
                BorderThickness = new(5),
                ClipToBounds = true,
                Child = visuel,
            };

            _images.Add(cadre);

            _bandes.Children.Add(
                Accueils.Plain(
                    cadre,
                    () =>
                    {
                        if (rang == _position)
                        {
                            contexte.Open(jeu);
                        }
                        else
                        {
                            Choisir(rang);
                        }
                    },
                    jeu.Title
                )
            );
        }

        _bandes.RenderTransform = new SkewTransform(-Inclinaison, 0);
        _bandes.Margin = new(76, 26, 76, 0);
        Children.AddRange([_bandes, _infos.Cell(1)]);

        this.Listen(cle =>
        {
            if (cle is Key.Left or Key.Right)
            {
                Choisir((_position + (cle == Key.Right ? 1 : -1) + _jeux.Count) % _jeux.Count);
            }
            else if (cle == Key.Enter)
            {
                contexte.Open(_jeux[_position]);
            }
            else
            {
                return false;
            }

            return true;
        });

        Choisir(Math.Min(contexte.First, _jeux.Count - 1));
    }

    void Choisir(int i)
    {
        _position = i;
        var jeu = _jeux[i];
        _contexte.Seen(jeu.Id);

        for (var rang = 0; rang < _images.Count; rang++)
        {
            _images[rang].BorderBrush = rang == i ? Ui.Acc : Ui.Hex("#ffffff");
            _images[rang].Opacity = rang == i ? 1 : .86;
        }

        _bandes.Open(i);
        var titre = Ui.Title(jeu.Title.ToUpper(), 44);
        titre.MaxLines = 1;
        titre.TextTrimming = TextTrimming.CharacterEllipsis;
        titre.TextWrapping = TextWrapping.NoWrap;

        var texte = Ui.Column(
            4,
            titre,
            Accueils.Short($"{VisuelsJeu.Facts(jeu with { HasLogo = false })}, {_contexte.State(jeu)}", 16, Ui.Mut)
        );

        texte.RenderTransform = new SkewTransform(-6, 0);
        var numero = Ui.Title($"{i + 1:00}", 66);
        numero.Foreground = Ui.Acc;
        var actions = _contexte.Actions(jeu);

        foreach (Control controle in new Control[] { texte, numero, actions })
        {
            controle.VerticalAlignment = VerticalAlignment.Center;
        }

        // Carton de titre : une bande bleue bordée de rouge et de jaune.
        _infos.Content = new Border
        {
            Margin = new(0, 24, 0, 30),
            Background = Ui.Hex("#E6061f5c"),
            BorderBrush = Ui.Hex("#ffd21f"),
            BorderThickness = new(0, 5, 0, 5),
            Padding = new(60, 14),
            Child = new Grid
            {
                ColumnDefinitions = new("Auto,*,Auto"),
                ColumnSpacing = 34,
                Children = { numero, texte.Cell(0, 1), actions.Cell(0, 2) },
            },
        };
    }
}
