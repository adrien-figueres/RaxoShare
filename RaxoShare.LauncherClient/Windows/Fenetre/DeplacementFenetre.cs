using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Déplace la fenêtre par son fond, où que l'on clique hors d'un élément interactif. Un double clic en haut l'agrandit
/// ou la restaure, comme sur une barre de titre.
/// </summary>
sealed class DeplacementFenetre
{
    /// <summary>Hauteur de la zone qui réagit au double clic.</summary>
    const double HauteurTitre = 72;

    readonly Window _fenetre;
    readonly Action _basculerAgrandissement;

    public DeplacementFenetre(Window fenetre, Action basculerAgrandissement)
    {
        _fenetre = fenetre;
        _basculerAgrandissement = basculerAgrandissement;

        // Les boutons et les champs marquent leurs clics comme traités : ils n'arrivent pas jusqu'ici.
        _fenetre.PointerPressed += SurAppui;
    }

    void SurAppui(object? emetteur, PointerPressedEventArgs evenement)
    {
        PointerPoint point = evenement.GetCurrentPoint(_fenetre);

        if (!point.Properties.IsLeftButtonPressed || _fenetre.WindowState == WindowState.FullScreen)
        {
            return;
        }

        if (evenement.Source is not Visual source || !EstLeFond(source, evenement.Pointer.Type))
        {
            return;
        }

        if (evenement.ClickCount == 2 && point.Position.Y <= HauteurTitre)
        {
            _basculerAgrandissement();
            return;
        }

        _fenetre.BeginMoveDrag(evenement);
    }

    bool EstLeFond(Visual source, PointerType pointeur)
    {
        // Les menus ouverts font remonter leurs clics jusqu'à la fenêtre, sans en faire partie.
        if (TopLevel.GetTopLevel(source) != _fenetre)
        {
            return false;
        }

        foreach (Visual element in source.GetSelfAndVisualAncestors())
        {
            if (EstInteractif(element))
            {
                return false;
            }

            // Au doigt, glisser sur une page la fait défiler.
            if (pointeur == PointerType.Touch && element is ScrollViewer)
            {
                return false;
            }
        }

        return true;
    }

    static bool EstInteractif(Visual element)
    {
        return element
            is Button
                or TextBox
                or SelectableTextBlock
                or ListBoxItem
                or ComboBox
                or ScrollBar
                or Slider
                or Thumb;
    }
}
