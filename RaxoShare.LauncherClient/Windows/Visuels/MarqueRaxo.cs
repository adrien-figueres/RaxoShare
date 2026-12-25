using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace RaxoShare.LauncherClient;

/// <summary>Nom RaxoShare dont le premier R est le symbole de couleur, posé sur la même ligne que le texte.</summary>
sealed class MarqueRaxo : Control
{
    readonly FormattedText _suite;
    readonly double _hauteurSymbole;
    readonly double _largeurSymbole;
    readonly double _ligneDeBase;
    readonly IPen _contour = new Pen(Ui.Acc, SymboleRaxo.Contour, null, PenLineCap.Round, PenLineJoin.Round);

    public MarqueRaxo(double taille)
    {
        double tailleTexte = taille * ThemeLauncher.Current.TitleScale;

        _suite = SymboleRaxo.Ecrire(SymboleRaxo.SuiteDuNom, tailleTexte);
        _hauteurSymbole = SymboleRaxo.HauteurPour(tailleTexte);
        _largeurSymbole = _hauteurSymbole * SymboleRaxo.Largeur / SymboleRaxo.Hauteur + tailleTexte * .05;
        _ligneDeBase = Math.Max(_suite.Baseline, _hauteurSymbole);
    }

    protected override Size MeasureOverride(Size disponible)
    {
        double hauteur = _ligneDeBase + _suite.Height - _suite.Baseline;
        return new Size(_largeurSymbole + _suite.Width, hauteur);
    }

    public override void Render(DrawingContext dessin)
    {
        Matrix place = SymboleRaxo.Placer(0, _ligneDeBase - _hauteurSymbole, _hauteurSymbole);

        using (dessin.PushTransform(place))
        {
            dessin.DrawGeometry(Ui.Acc, _contour, SymboleRaxo.Forme);
        }

        dessin.DrawText(_suite, new Point(_largeurSymbole, _ligneDeBase - _suite.Baseline));
    }
}
