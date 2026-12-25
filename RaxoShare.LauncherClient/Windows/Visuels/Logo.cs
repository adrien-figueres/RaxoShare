using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace RaxoShare.LauncherClient;

/// <summary>Logo RaxoShare. Au démarrage, ses pièces s'assemblent en suivant le son.</summary>
sealed class Logo : Control
{
    static readonly StreamGeometry Repere = StreamGeometry.Parse("M18 50V14h16a12 12 0 0 1 4 23l9 13H36l-8-12v12z");

    static readonly StreamGeometry Boucle = StreamGeometry.Parse("M28 14h6a12 12 0 0 1 0 24h-6z");
    static readonly StreamGeometry Jambe = StreamGeometry.Parse("M28 38 38 37 47 50H36z");

    // Un contour de la même couleur arrondit les angles.
    readonly IPen Arrondi = new Pen(Ui.Acc, 2.4, null, PenLineCap.Round, PenLineJoin.Round).ToImmutable();
    readonly Stopwatch _horloge = new();
    TaskCompletionSource? _termine;
    const double Longueur = 2.9;

    public Task PlayAsync()
    {
        _termine = new();
        _horloge.Restart();
        Avancer();
        return _termine.Task;
    }

    public void Skip() => _termine?.TrySetResult();

    void Avancer()
    {
        InvalidateVisual();

        if (_horloge.Elapsed.TotalSeconds >= Longueur)
        {
            _termine?.TrySetResult();
        }
        else if (TopLevel.GetTopLevel(this) is { } haut && _termine?.Task.IsCompleted == false)
        {
            haut.RequestAnimationFrame(_ => Avancer());
        }
        else
        {
            _termine?.TrySetResult();
        }
    }

    static double Adoucir(double temps, double debut, double longueur)
    {
        var x = Math.Clamp((temps - debut) / longueur, 0, 1);
        return 1 - Math.Pow(1 - x, 4);
    }

    public override void Render(DrawingContext c)
    {
        var temps = _horloge.IsRunning && _termine?.Task.IsCompleted != true ? _horloge.Elapsed.TotalSeconds : 99;
        const double echelleSeul = 2.9;
        double tailleTexte = 108 * ThemeLauncher.Current.TitleScale;
        FormattedText nom = SymboleRaxo.Ecrire(SymboleRaxo.SuiteDuNom, tailleTexte);

        // Le symbole apparaît seul au centre, puis devient la première lettre du nom.
        var ouvrir = Adoucir(temps, 1.25, .7);
        double echelleLettre = SymboleRaxo.HauteurPour(tailleTexte) / SymboleRaxo.Hauteur;
        double echelle = echelleSeul + (echelleLettre - echelleSeul) * ouvrir;
        double largeurRepere = 30 * echelle;
        double ecart = tailleTexte * .05;
        double total = largeurRepere + (ecart + nom.Width) * ouvrir;
        double x = (Bounds.Width - total) / 2;
        double y = Bounds.Height / 2 - 32 * echelle;
        double ligneDeBase = y + 51 * echelle;

        using (c.PushTransform(Matrix.CreateScale(echelle, echelle) * Matrix.CreateTranslation(x - 17 * echelle, y)))
        {
            if (temps >= 1.2)
            {
                c.DrawGeometry(Ui.Acc, Arrondi, Repere);
            }
            else
            {
                var barre = Adoucir(temps, .1, .35);

                if (barre > 0)
                {
                    c.DrawRectangle(Ui.Acc, Arrondi, new Rect(18, 50 - 36 * barre, 10, 36 * barre));
                }

                var boucle = Adoucir(temps, .45, .35);

                using (c.PushOpacity(boucle))
                {
                    using (c.PushTransform(Matrix.CreateTranslation(22 * (1 - boucle), 0)))
                    {
                        c.DrawGeometry(Ui.Acc, Arrondi, Boucle);
                    }
                }

                var jambe = Adoucir(temps, .75, .3);

                using (c.PushOpacity(jambe))
                {
                    using (c.PushTransform(Matrix.CreateTranslation(0, 20 * (1 - jambe))))
                    {
                        c.DrawGeometry(Ui.Acc, Arrondi, Jambe);
                    }
                }
            }

            var point = 4 * Adoucir(temps, 1.05, .25);

            if (point > 0)
            {
                c.DrawEllipse(Ui.Bg, null, new Point(32, 26), point, point);
            }
        }

        if (ouvrir <= 0)
        {
            return;
        }

        using (c.PushOpacity(ouvrir))
        {
            using (c.PushClip(new Rect(x + largeurRepere + ecart - 4, 0, (nom.Width + 8) * ouvrir, Bounds.Height)))
            {
                c.DrawText(nom, new Point(x + largeurRepere + ecart, ligneDeBase - nom.Baseline));
            }
        }
    }
}
