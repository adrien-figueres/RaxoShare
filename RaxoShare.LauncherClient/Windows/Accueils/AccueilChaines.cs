using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

// ---------- Chaînes : grille de douze, par pages ----------
sealed class AccueilChaines : Grid
{
    const int Colonnes = 4;
    const int Rangees = 3;

    static readonly IBrush Contour = Ui.Hex("#c3ced4");
    static readonly IBrush Lueur = Ui.Hex("#2fb4e6");

    readonly List<Control> _tous;
    readonly Grid _grille = new() { ColumnSpacing = 18, RowSpacing = 18 };

    readonly Button _gauche;
    readonly Button _droite;

    static int _page;

    public AccueilChaines(ContexteAccueil contexte)
    {
        ColumnDefinitions = new("92,*,92");
        Margin = new(0, 30, 0, 20);

        for (var i = 0; i < Colonnes; i++)
        {
            _grille.ColumnDefinitions.Add(new(GridLength.Star));
        }

        for (var i = 0; i < Rangees; i++)
        {
            _grille.RowDefinitions.Add(new(GridLength.Star));
        }

        string[] tons = ["#2fa8dc", "#f08a2c", "#58b368", "#e2568c", "#8a6ad6", "#3fb5a5", "#d9a21b", "#6d7f8a"];

        var liens = Bureau
            .Sections.Where(rubrique => rubrique.Id is not ("home" or "messages"))
            .Select(
                (rubrique, i) =>
                    Chaine(
                        new Panel
                        {
                            Background = new SolidColorBrush(Color.Parse(tons[i % tons.Length])),
                            Children =
                            {
                                Accueils
                                    .Glyph(rubrique.Id, 74, Brushes.White)
                                    .At(HorizontalAlignment.Center, VerticalAlignment.Center, new(0, 0, 0, 26)),
                                Libelle(rubrique.Name),
                            },
                        },
                        rubrique.Name,
                        () => contexte.Shell.Open(rubrique.Id)
                    )
            );

        _tous =
        [
            .. contexte.Games.Take(1).Select(jeu => Jeu(contexte, jeu)),
            .. liens,
            .. contexte.Games.Skip(1).Select(jeu => Jeu(contexte, jeu)),
        ];

        _gauche = VisuelsJeu.Round(VisuelsJeu.Left, "Page précédente", () => Afficher(_page - 1));
        _droite = VisuelsJeu.Round(VisuelsJeu.Right, "Page suivante", () => Afficher(_page + 1));

        foreach (var bouton in new[] { _gauche, _droite })
        {
            bouton.At(HorizontalAlignment.Center, VerticalAlignment.Center);
        }

        Children.AddRange([_gauche, _grille.Cell(0, 1), _droite.Cell(0, 2)]);

        this.Listen(cle =>
            cle switch
            {
                Key.Left or Key.PageUp => Afficher(_page - 1),
                Key.Right or Key.PageDown => Afficher(_page + 1),
                _ => false,
            }
        );

        Afficher(_page);
    }

    static Border Libelle(string texte) =>
        new()
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Background = Ui.Hex("#F2FFFFFF"),
            Padding = new(16, 9),
            Child = Accueils.Short(texte, 15, null, 1, FontWeight.Bold),
        };

    static Control Jeu(ContexteAccueil contexte, InfosJeu jeu) =>
        Chaine(
            new Panel { Children = { VisuelsJeu.Backdrop(contexte.S, jeu, 640), Libelle(jeu.Title) } },
            jeu.Title,
            () =>
            {
                contexte.Seen(jeu.Id);
                contexte.Open(jeu);
            }
        );

    static Button Chaine(Control contenu, string nom, Action ouvrir)
    {
        var cadre = new Border
        {
            CornerRadius = new(26),
            BorderThickness = new(4),
            BorderBrush = Contour,
            Background = Contour,
            BoxShadow = BoxShadows.Parse("0 4 12 0 #26000000"),
            Child = new Border
            {
                CornerRadius = new(22),
                ClipToBounds = true,
                Child = contenu,
            },
        };

        var bouton = Accueils.Plain(cadre, ouvrir, nom, "grandit");

        void Marquer(bool actif) => cadre.BorderBrush = cadre.Background = actif ? Lueur : Contour;

        bouton.PointerEntered += (_, _) => Marquer(true);
        bouton.PointerExited += (_, _) => Marquer(bouton.IsFocused);
        bouton.GotFocus += (_, _) => Marquer(true);
        bouton.LostFocus += (_, _) => Marquer(false);
        return bouton;
    }

    bool Afficher(int page)
    {
        const int taille = Colonnes * Rangees;
        var pages = (_tous.Count + taille - 1) / taille;
        _page = Math.Clamp(page, 0, pages - 1);
        _grille.Children.Clear();

        var affiches = _tous
            .Skip(_page * taille)
            .Take(taille)
            .ToList();

        for (var i = 0; i < taille; i++) // une chaîne vide garde sa place, comme sur la console
        {
            Control chaine;

            if (i < affiches.Count)
            {
                chaine = affiches[i];
            }
            else
            {
                chaine = new Border
                {
                    CornerRadius = new(26),
                    BorderThickness = new(4),
                    BorderBrush = Ui.Hex("#d3dce1"),
                    Background = Ui.Hex("#e6ebee"),
                };
            }

            _grille.Children.Add(chaine.Cell(i / Colonnes, i % Colonnes));
        }

        _gauche.IsVisible = _page > 0;
        _droite.IsVisible = _page < pages - 1;
        return true;
    }
}
