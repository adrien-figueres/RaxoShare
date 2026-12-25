using Avalonia;
using Avalonia.Controls;

namespace RaxoShare.LauncherClient;

/// <summary>Cartes de même largeur qui remplissent la ligne, d'une marge à l'autre.</summary>
sealed class GrilleCartes : Panel
{
    readonly double _minimum;
    readonly double _ecart;

    int _colonnes = 1;
    double _largeur;

    public GrilleCartes(double minimum, IEnumerable<Control> elements, double ecart = 20)
    {
        _minimum = minimum;
        _ecart = ecart;
        Children.AddRange(elements);
    }

    protected override Size MeasureOverride(Size available)
    {
        var entier = double.IsInfinity(available.Width) ? _minimum * 3 + _ecart * 2 : available.Width;
        _colonnes = Math.Max(1, (int)((entier + _ecart) / (_minimum + _ecart)));
        _largeur = Math.Floor((entier - _ecart * (_colonnes - 1)) / _colonnes);

        foreach (var controle in Children)
        {
            controle.Measure(new Size(_largeur, double.PositiveInfinity));
        }

        return new(
            entier,
            Children
                .Chunk(_colonnes)
                .Sum(ligne => ligne.Max(controleCourant => controleCourant.DesiredSize.Height) + _ecart)
                - (Children.Count > 0 ? _ecart : 0)
        );
    }

    protected override Size ArrangeOverride(Size final)
    {
        double y = 0;

        foreach (var ligne in Children.Chunk(_colonnes))
        {
            var hauteur = ligne.Max(controle => controle.DesiredSize.Height);

            for (var i = 0; i < ligne.Length; i++)
            {
                ligne[i].Arrange(new Rect(i * (_largeur + _ecart), y, _largeur, hauteur));
            }

            y += hauteur + _ecart;
        }

        return final;
    }
}
