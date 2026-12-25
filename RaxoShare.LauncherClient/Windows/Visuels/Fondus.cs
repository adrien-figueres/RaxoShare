using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Threading;

namespace RaxoShare.LauncherClient;

static class Fondus
{
    /// <summary>Remplace le contenu par un fondu, sans jamais laisser voir le vide.</summary>
    public static async void Replace(Panel cadre, Control suivant)
    {
        var anciens = cadre.Children.ToList();
        cadre.Children.Add(suivant);

        if (anciens.Count == 0)
        {
            return;
        }

        if (FonctionsWindows.Animations)
        {
            suivant.Opacity = 0;
            suivant.Transitions = [FonduDe(700)];

            // Une boîte s'efface vite ; un décor reste dessous jusqu'à la fin du fondu.
            foreach (var ancien in anciens.Where(ancien => ancien is PanneauLibre))
            {
                ancien.Transitions = [FonduDe(300)];
                ancien.Opacity = 0;
            }

            Dispatcher.UIThread.Post(() => suivant.Opacity = 1, DispatcherPriority.Background);
            await Task.Delay(900);
        }

        foreach (var ancien in anciens)
        {
            cadre.Children.Remove(ancien);
        }
    }

    static DoubleTransition FonduDe(int millisecondes)
    {
        return new DoubleTransition
        {
            Property = Visual.OpacityProperty,
            Duration = TimeSpan.FromMilliseconds(millisecondes),
        };
    }
}
