using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Donne un son aux boutons et aux listes de toute la fenêtre, à la souris comme au clavier. Les changements de page sont
/// signalés par Bureau, les flèches des accueils par Accueils.Listen.
/// </summary>
sealed class SonsNavigation
{
    readonly Window _fenetre;
    Point _souris;

    public SonsNavigation(Window fenetre)
    {
        _fenetre = fenetre;

        InputElement.PointerEnteredEvent.AddClassHandler<Button>(SurEntree);
        InputElement.PointerEnteredEvent.AddClassHandler<ListBoxItem>(SurEntree);
        Button.ClickEvent.AddClassHandler<Button>(SurClic);
        MenuItem.ClickEvent.AddClassHandler<MenuItem>(SurClic);

        fenetre.AddHandler(InputElement.PointerMovedEvent, SurMouvement, RoutingStrategies.Tunnel, true);
        fenetre.AddHandler(InputElement.GotFocusEvent, SurFocus, RoutingStrategies.Bubble, true);
    }

    void SurEntree(Control controle, PointerEventArgs evenement)
    {
        Point position = evenement.GetPosition(_fenetre);

        // Une page qui défile ou se reconstruit sous une souris immobile ne fait pas de bruit.
        if (position == _souris)
        {
            return;
        }

        _souris = position;

        if (_fenetre.IsActive)
        {
            SonsInterface.Play(GesteInterface.Survol);
        }
    }

    void SurMouvement(object? emetteur, PointerEventArgs evenement)
    {
        _souris = evenement.GetPosition(_fenetre);
    }

    static void SurClic(Control controle, RoutedEventArgs evenement)
    {
        SonsInterface.Play(GesteInterface.Validation);
    }

    /// <summary>Tabulation et flèches ; le focus donné par un clic ou par le programme reste muet.</summary>
    static void SurFocus(object? emetteur, FocusChangedEventArgs evenement)
    {
        if (evenement.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional)
        {
            SonsInterface.Play(GesteInterface.Survol);
        }
    }
}
