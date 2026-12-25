using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace RaxoShare.LauncherClient;

/// <summary>Étagère : aligne les boîtes sur une planche, en une seule rangée ou sur plusieurs.</summary>
sealed class Etagere : Panel
{
    readonly bool _repliable;
    readonly double _cote;
    readonly List<Control> _vignettes;
    readonly Planks _planches;
    readonly List<(double Top, double Height)> _lignes = [];

    double _socle;
    double _etape;

    int _colonnes = 1;

    const double Haut = 18;
    const double EcartEntre = 34;

    /// <param name="repliable">Plusieurs rangées ; sinon une seule, qui défile.</param>
    /// <param name="cote">Marge à gauche et à droite des boîtes ; la planche, elle, va d'un bord à l'autre.</param>
    public Etagere(IEnumerable<Control> vignettes, bool repliable, double cote = 0)
    {
        _repliable = repliable;
        _cote = cote;
        _vignettes = [.. vignettes];
        _planches = new(this);
        Children.Add(_planches);
        Children.AddRange(_vignettes);
    }

    protected override Size MeasureOverride(Size available)
    {
        var vignettes = _vignettes.OfType<VignetteJeu>().ToList();
        _socle = vignettes.Count == 0 ? 0 : vignettes.Max(vignette => vignette.BoxHeight);

        foreach (var vignetteCourante in vignettes)
        {
            vignetteCourante.Stand(_socle);
        }

        foreach (var controle in _vignettes)
        {
            controle.Measure(Size.Infinity);
        }

        if (_repliable && !double.IsInfinity(available.Width))
        {
            _colonnes = Math.Max(1, (int)((available.Width - 2 * _cote) / VignetteJeu.Wide));
        }
        else
        {
            _colonnes = Math.Max(1, _vignettes.Count);
        }

        _lignes.Clear();
        double y = 0;

        foreach (var ligne in _vignettes.Chunk(_colonnes))
        {
            var hauteur = Haut + ligne.Max(controleCourant => controleCourant.DesiredSize.Height);
            _lignes.Add((y, hauteur));
            y += hauteur + EcartEntre;
        }

        double largeur;

        if (_repliable && !double.IsInfinity(available.Width))
        {
            largeur = available.Width;
        }
        else
        {
            largeur = _vignettes.Count * VignetteJeu.Wide + 2 * _cote;
        }

        return new(largeur, Math.Max(0, y - EcartEntre));
    }

    protected override Size ArrangeOverride(Size final)
    {
        // Sur plusieurs rangées, les boîtes se répartissent sur toute la largeur.
        if (_repliable && _vignettes.Count >= _colonnes)
        {
            _etape = Math.Floor((final.Width - 2 * _cote) / _colonnes);
        }
        else
        {
            _etape = VignetteJeu.Wide;
        }

        _planches.Arrange(new Rect(final));
        _planches.InvalidateVisual();

        for (var i = 0; i < _vignettes.Count; i++)
        {
            var (haut, hauteur) = _lignes[i / _colonnes];

            _vignettes[i]
                .Arrange(
                    new Rect(
                        _cote + i % _colonnes * _etape + (_etape - VignetteJeu.Wide) / 2,
                        haut + Haut,
                        VignetteJeu.Wide,
                        hauteur - Haut
                    )
                );
        }

        return final;
    }

    /// <summary>Les planches, dessinées derrière les boîtes.</summary>
    sealed class Planks(Etagere etagere) : Control
    {
        // Couleurs du thème au moment où l'étagère est construite.
        readonly IBrush SousDossier = new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative),
            EndPoint = new(0, 1, RelativeUnit.Relative),
            GradientStops = { new(Color.Parse("#50000000"), 0), new(Color.Parse("#00000000"), 1) },
        }.ToImmutable();

        readonly IBrush Tableau = new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative),
            EndPoint = new(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new(ThemeLauncher.Alpha(ThemeLauncher.Current.Tint, .14), 0),
                new(ThemeLauncher.Alpha(ThemeLauncher.Current.Tint, .345), 1),
            },
        }.ToImmutable();

        readonly IBrush Devant = new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative),
            EndPoint = new(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new(ThemeLauncher.Alpha(ThemeLauncher.Current.Tint, .69), 0),
                new(ThemeLauncher.Alpha(ThemeLauncher.Current.Tint, .42), 1),
            },
        }.ToImmutable();

        public override void Render(DrawingContext c)
        {
            foreach (var (haut, _) in etagere._lignes)
            {
                var y = Math.Round(haut + Haut + etagere._socle) - 9;

                if (ThemeLauncher.Current.Line)
                {
                    c.FillRectangle(Ui.Mut, new Rect(0, y + 11, Bounds.Width, 2));
                }

                if (!ThemeLauncher.Current.Plank)
                {
                    continue;
                }

                c.FillRectangle(Ui.Solid, new Rect(0, y, Bounds.Width, 21));
                c.FillRectangle(Tableau, new Rect(0, y, Bounds.Width, 14));
                c.FillRectangle(Devant, new Rect(0, y + 14, Bounds.Width, 7));
                c.FillRectangle(SousDossier, new Rect(0, y + 21, Bounds.Width, 15));
            }
        }
    }
}
