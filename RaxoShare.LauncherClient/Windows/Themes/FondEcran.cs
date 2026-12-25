using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Fond d'écran du thème. Il ne bouge que si la fenêtre est active et si Windows autorise les animations.
/// </summary>
sealed class FondEcran : Control
{
    readonly ThemeLauncher _theme;
    readonly DispatcherTimer? _minuterie;
    double _temps = 12; // les décors sont déjà installés à la première image

    public FondEcran(ThemeLauncher? theme = null, bool immobile = false)
    {
        _theme = theme ?? ThemeLauncher.Current;
        ClipToBounds = true;

        if (immobile || _theme.Pace == 0)
        {
            return;
        }

        _minuterie = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(_theme.Pace) };

        _minuterie.Tick += (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is Window { IsActive: true, IsVisible: true })
            {
                _temps += _theme.Pace / 1000.0;
                InvalidateVisual();
            }
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Ambiance.Changed += InvalidateVisual;

        if (FonctionsWindows.Animations)
        {
            _minuterie?.Start();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Ambiance.Changed -= InvalidateVisual;
        _minuterie?.Stop();
    }

    public override void Render(DrawingContext c) => _theme.Wall(c, Bounds.Width, Bounds.Height, _temps);
}
