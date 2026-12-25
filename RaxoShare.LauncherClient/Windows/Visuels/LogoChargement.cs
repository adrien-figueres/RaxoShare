using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace RaxoShare.LauncherClient;

/// <summary>Symbole RaxoShare qui respire et se remplit de bas en haut avec l'avancement.</summary>
sealed class LogoChargement : Control
{
    const double HauteurSymbole = 130;
    const double DureeReflet = 1.8;

    readonly Stopwatch _horloge = Stopwatch.StartNew();
    readonly bool _anime = FonctionsWindows.Animations;
    readonly IPen _contour = new Pen(Ui.Acc, SymboleRaxo.Contour, null, PenLineCap.Round, PenLineJoin.Round);

    readonly IBrush _reflet = new LinearGradientBrush
    {
        StartPoint = new(0, 0, RelativeUnit.Relative),
        EndPoint = new(1, 0, RelativeUnit.Relative),
        GradientStops =
        {
            new(Color.Parse("#00FFFFFF"), 0),
            new(Color.Parse("#99FFFFFF"), .5),
            new(Color.Parse("#00FFFFFF"), 1),
        },
    }.ToImmutable();

    double _avancement;

    public LogoChargement()
    {
        Width = 160;
        Height = 160;
    }

    /// <summary>Redessine le symbole, rempli de 0 à 1.</summary>
    public void Montrer(double avancement)
    {
        _avancement = avancement;
        InvalidateVisual();
    }

    public override void Render(DrawingContext dessin)
    {
        double temps = _horloge.Elapsed.TotalSeconds;
        double hauteur = HauteurSymbole;

        if (_anime)
        {
            hauteur *= 1 + .05 * Math.Sin(temps * 3.2);
        }

        double largeur = hauteur * SymboleRaxo.Largeur / SymboleRaxo.Hauteur;
        double gauche = (Bounds.Width - largeur) / 2;
        double haut = (Bounds.Height - hauteur) / 2;
        double niveau = SymboleRaxo.Hauteur * Math.Clamp(_avancement, 0, 1);

        // Dans les coordonnées du tracé.
        var rempli = new Rect(
            SymboleRaxo.Gauche,
            SymboleRaxo.Haut + SymboleRaxo.Hauteur - niveau,
            SymboleRaxo.Largeur,
            niveau
        );

        using (dessin.PushTransform(SymboleRaxo.Placer(gauche, haut, hauteur)))
        {
            using (dessin.PushOpacity(.24))
            {
                dessin.DrawGeometry(Ui.Acc, _contour, SymboleRaxo.Forme);
            }

            using (dessin.PushClip(rempli))
            {
                dessin.DrawGeometry(Ui.Acc, _contour, SymboleRaxo.Forme);

                if (_anime)
                {
                    DessinerReflet(dessin, temps);
                }
            }
        }
    }

    void DessinerReflet(DrawingContext dessin, double temps)
    {
        const double LargeurReflet = 14;
        double passage = temps % DureeReflet / DureeReflet;
        double course = SymboleRaxo.Largeur + 2 * LargeurReflet;
        double x = SymboleRaxo.Gauche - LargeurReflet + course * passage - LargeurReflet / 2;

        using (dessin.PushGeometryClip(SymboleRaxo.Forme))
        {
            dessin.DrawRectangle(_reflet, null, new Rect(x, SymboleRaxo.Haut, LargeurReflet, SymboleRaxo.Hauteur));
        }
    }
}
