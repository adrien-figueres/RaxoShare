using Avalonia;
using Avalonia.Controls;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Place librement ses éléments. Chacun reste accroché à la gauche, au centre ou à la droite quand la fenêtre change de
/// largeur.
/// </summary>
/// <param name="debord">De combien un élément peut dépasser sur les côtés.</param>
sealed class PanneauLibre(double debord) : Panel
{
    readonly Dictionary<Control, ElementLibre> _places = [];

    public void Add(Control controle, ElementLibre place)
    {
        _places[controle] = place;
        Children.Add(controle);
    }

    protected override Size MeasureOverride(Size disponible)
    {
        foreach (var (controle, place) in _places)
        {
            double largeur = ALargeurImposee(place) ? Math.Min(place.W, disponible.Width) : disponible.Width;
            controle.Measure(new Size(largeur, double.PositiveInfinity));
        }

        return new Size(double.IsInfinity(disponible.Width) ? 0 : disponible.Width, 0);
    }

    protected override Size ArrangeOverride(Size finale)
    {
        foreach (var (controle, place) in _places)
        {
            double largeurVoulue = ALargeurImposee(place) ? place.W : controle.DesiredSize.Width;
            double largeur = Math.Min(largeurVoulue, finale.Width);

            double gaucheVoulue = place.Anchor switch
            {
                "right" => finale.Width - largeur - place.X,
                "center" => (finale.Width - largeur) / 2 + place.X,
                _ => place.X,
            };

            double gaucheMaximale = Math.Max(-debord, finale.Width - largeur + debord);
            double gauche = Math.Clamp(gaucheVoulue, -debord, gaucheMaximale);

            controle.Arrange(new Rect(gauche, place.Y, largeur, controle.DesiredSize.Height));
        }

        return finale;
    }

    /// <summary>Seuls les textes ont une largeur imposée ; elle se réduit dans une fenêtre étroite.</summary>
    static bool ALargeurImposee(ElementLibre place)
    {
        return place.Kind == TypesElementLibre.Text && place.W > 0;
    }
}
