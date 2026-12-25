using System.Diagnostics;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Transformation;
using Avalonia.Threading;

namespace RaxoShare.LauncherClient;

/// <summary>Mouvements communs.</summary>
static class Mouvements
{
    static readonly TransformOperations Dessous = TransformOperations.Parse("translateY(38px)");
    static readonly TransformOperations Accueil = TransformOperations.Parse("translateY(0px)");

    /// <summary>Les blocs montent en place l'un après l'autre à l'ouverture d'une page.</summary>
    public static void Enter(Panel corps)
    {
        if (!FonctionsWindows.Animations)
        {
            return;
        }

        var i = 0;

        foreach (var controle in corps.Children.Take(7))
        {
            controle.Opacity = 0;
            controle.RenderTransform = Dessous;
            var attente = TimeSpan.FromMilliseconds(40 + 70 * i++);

            controle.Transitions =
            [
                new DoubleTransition
                {
                    Property = Visual.OpacityProperty,
                    Duration = TimeSpan.FromMilliseconds(420),
                    Delay = attente,
                },
                new TransformOperationsTransition
                {
                    Property = Visual.RenderTransformProperty,
                    Duration = TimeSpan.FromMilliseconds(700),
                    Delay = attente,
                    Easing = new CubicEaseOut(),
                },
            ];

            Dispatcher.UIThread.Post(
                () =>
                {
                    controle.Opacity = 1;
                    controle.RenderTransform = Accueil;
                },
                DispatcherPriority.Loaded
            );
        }
    }

    /// <summary>Molette fluide : la page glisse jusqu'à sa cible au lieu de sauter.</summary>
    public static void SmoothWheel(ScrollViewer vue)
    {
        if (!FonctionsWindows.Animations)
        {
            return;
        }

        double cible = 0;
        double dernier = 0;
        var enCours = false;
        var horloge = Stopwatch.StartNew();

        vue.AddHandler(
            InputElement.PointerWheelChangedEvent,
            (_, evenement) =>
            {
                var maximum = Math.Max(0, vue.Extent.Height - vue.Viewport.Height);

                if (
                    evenement.Delta.Y == 0
                    || maximum == 0
                    || evenement.KeyModifiers != KeyModifiers.None
                )
                {
                    return;
                }

                evenement.Handled = true;

                if (!enCours)
                {
                    cible = vue.Offset.Y;
                }

                cible = Math.Clamp(cible - evenement.Delta.Y * 130, 0, maximum);

                if (enCours)
                {
                    return;
                }

                enCours = true;
                dernier = horloge.Elapsed.TotalSeconds;
                Avancer();
            },
            RoutingStrategies.Tunnel
        );

        // Attraper la barre de défilement interrompt la glissade.
        vue.AddHandler(
            InputElement.PointerPressedEvent,
            (_, _) => cible = vue.Offset.Y,
            RoutingStrategies.Tunnel,
            true
        );

        void Avancer()
        {
            if (TopLevel.GetTopLevel(vue) is not { } haut)
            {
                enCours = false;
                return;
            }

            haut.RequestAnimationFrame(_ =>
            {
                var maintenant = horloge.Elapsed.TotalSeconds;
                var y = vue.Offset.Y + (cible - vue.Offset.Y) * (1 - Math.Exp(-(maintenant - dernier) * 13));
                dernier = maintenant;
                cible = Math.Clamp(cible, 0, Math.Max(0, vue.Extent.Height - vue.Viewport.Height));

                if (Math.Abs(cible - y) < .6)
                {
                    vue.Offset = vue.Offset.WithY(cible);
                    enCours = false;
                    return;
                }

                vue.Offset = vue.Offset.WithY(y);
                Avancer();
            });
        }
    }
}
