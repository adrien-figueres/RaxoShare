using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace RaxoShare.Setup.Interface;

/// <summary>Anneau qui tourne pendant une étape.</summary>
sealed class AnneauAttente : Control
{
    static readonly IPen Piste = new Pen(new SolidColorBrush(Color.Parse("#33FFF6EE")), 3.4).ToImmutable();

    static readonly IPen Arc = new Pen(
        new SolidColorBrush(Color.Parse("#ff7d55")),
        3.4,
        null,
        PenLineCap.Round
    ).ToImmutable();

    readonly Stopwatch _horloge = Stopwatch.StartNew();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Avancer();
    }

    void Avancer()
    {
        InvalidateVisual();

        if (TopLevel.GetTopLevel(this) is { } haut)
        {
            haut.RequestAnimationFrame(_ => Avancer());
        }
    }

    public override void Render(DrawingContext c)
    {
        var rayon = Bounds.Width / 2 - 2;
        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        c.DrawEllipse(null, Piste, centre, rayon, rayon);
        var angle = _horloge.Elapsed.TotalSeconds * 5;

        Point PointA(double x) => centre + new Point(Math.Cos(x) * rayon, Math.Sin(x) * rayon);

        var geometrie = new StreamGeometry();

        using (var trace = geometrie.Open())
        {
            trace.BeginFigure(PointA(angle), false);
            trace.ArcTo(PointA(angle + 1.8), new Size(rayon, rayon), 0, false, SweepDirection.Clockwise);
            trace.EndFigure(false);
        }

        c.DrawGeometry(null, Arc, geometrie);
    }
}
