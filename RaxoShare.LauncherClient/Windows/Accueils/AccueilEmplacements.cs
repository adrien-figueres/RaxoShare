using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RaxoShare.LauncherClient;

// ---------- Parchemin : inventaire à gauche, objet en main à droite ----------
sealed class AccueilEmplacements : Grid
{
    static readonly IBrush Or = Ui.Hex("#b07a1e");
    static readonly IBrush Bois = Ui.Hex("#8a6a3a");

    readonly ContexteAccueil _contexte;
    readonly List<Border> _emplacements = [];

    readonly ContentControl _jeuChoisi = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
    };

    const int Colonnes = 5;
    int _position = -1;

    public AccueilEmplacements(ContexteAccueil contexte)
    {
        _contexte = contexte;
        ColumnDefinitions = new("6*,5*");
        ColumnSpacing = 40;
        Margin = new(28, 4, 44, 20);

        var grille = new UniformGrid
        {
            Columns = Colonnes,
            ColumnSpacing = 12,
            RowSpacing = 12,
        };

        for (var i = 0; i < 20; i++)
        {
            var emplacement = new Border
            {
                Height = 132,
                CornerRadius = new(6),
                BorderThickness = new(3),
                BorderBrush = Bois,
                Background = Ui.Hex("#38785020"),
            };

            if (i < contexte.Games.Count)
            {
                var nombre = i;
                var jeu = contexte.Games[i];

                var boite = new Boite3D(contexte.S, jeu, .60)
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };

                emplacement.Child = boite;

                var bouton = Accueils.Plain(
                    emplacement,
                    () =>
                    {
                        if (nombre == _position)
                        {
                            contexte.Open(jeu);
                        }
                        else
                        {
                            Choisir(nombre);
                        }
                    },
                    jeu.Title
                );

                boite.Follow(bouton);
                grille.Children.Add(bouton);
            }
            else
            {
                grille.Children.Add(emplacement);
            }

            _emplacements.Add(emplacement);
        }

        Children.AddRange([
            Ui.Column(
                18,
                Ui.Title("Votre inventaire", 40),
                new ScrollViewer { Content = grille, ClipToBounds = false }
            ),
            _jeuChoisi.Cell(0, 1),
        ]);

        this.Listen(cle =>
        {
            var deplacement = cle switch
            {
                Key.Left => -1,
                Key.Right => 1,
                Key.Up => -Colonnes,
                Key.Down => Colonnes,
                _ => 0,
            };

            if (deplacement != 0)
            {
                Choisir(Math.Clamp(_position + deplacement, 0, Math.Min(20, contexte.Games.Count) - 1));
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

        Choisir(Math.Min(contexte.First, 19));
    }

    void Choisir(int i)
    {
        if (i == _position)
        {
            return;
        }

        if (_position >= 0)
        {
            _emplacements[_position].BorderBrush = Bois;
            _emplacements[_position].BoxShadow = default;
        }

        _position = i;
        _emplacements[i].BorderBrush = Or;
        _emplacements[i].BoxShadow = BoxShadows.Parse("0 0 0 3 #e8b84a");
        var jeu = _contexte.Games[i];
        _contexte.Seen(jeu.Id);

        var boite = new Boite3D(_contexte.S, jeu, Boitier.For(jeu.Platform).H < 140 ? 1.95 : 1.5)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Floating = true,
        };

        boite.AttachedToVisualTree += (_, _) => boite.Spin(-160);
        TextBlock titre = Ui.Title(jeu.Title, 34);

        TextBlock faits = Ui.Text(
            $"{VisuelsJeu.Facts(jeu with { HasLogo = false })}, {_contexte.State(jeu)}",
            16,
            Ui.Sun,
            true
        );

        titre.TextAlignment = faits.TextAlignment = TextAlignment.Center;
        var actions = _contexte.Actions(jeu);
        actions.HorizontalAlignment = HorizontalAlignment.Center;
        var texte = Ui.Column(14, boite, titre, faits, Accueils.Notes(jeu, 4, 17), actions);
        boite.Margin = new(0, 14, 0, 22);
        texte.VerticalAlignment = VerticalAlignment.Center;

        _jeuChoisi.Content = new Border
        {
            BorderBrush = Or,
            BorderThickness = new(2),
            CornerRadius = new(6),
            Padding = new(6),
            Child = new Border
            {
                BorderBrush = Or,
                BorderThickness = new(1),
                CornerRadius = new(3),
                Background = Ui.Hex("#66fff9e6"),
                Padding = new(34, 16),
                Child = new ScrollViewer { Content = texte },
            },
        };
    }
}
