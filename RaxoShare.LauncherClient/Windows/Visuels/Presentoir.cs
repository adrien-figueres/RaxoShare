using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>Présentoir du Store : la boîte du centre s'ouvre, les autres viennent au centre.</summary>
sealed class Presentoir : Panel // sans gabarit : rien ne rogne le halo, qui déborde jusqu'aux bords
{
    readonly SessionLauncher _session;
    readonly List<InfosJeu> _jeux;
    readonly Action<string> _affiches;
    readonly List<(Button Card, Boite3D Box)> _cartes = [];

    readonly Panel _lueur = new()
    {
        Opacity = .42,
        OpacityMask = VisuelsJeu.Band,
        Margin = new(-Page.Side, 0),
        IsHitTestVisible = false,
    };

    readonly TextBlock _titre = Ui.Title("", 34);
    readonly TextBlock _note = Ui.Text("", 16, Ui.Mut, true);

    int _position;

    public Presentoir(
        SessionLauncher session,
        List<InfosJeu> jeux,
        string? debut,
        Action<string> affiches,
        Action<InfosJeu> ouvrir
    )
    {
        _session = session;
        _jeux = jeux;
        _affiches = affiches;
        Height = 500;
        var socle = new Panel { Height = 370, VerticalAlignment = VerticalAlignment.Top };

        for (var i = 0; i < jeux.Count; i++)
        {
            var nombre = i;
            var boite = new Boite3D(session, jeux[i], 1.72);

            var bouton = VisuelsJeu.Bare(
                boite,
                () =>
                {
                    if (nombre == _position)
                    {
                        ouvrir(jeux[nombre]);
                    }
                    else
                    {
                        Afficher(nombre);
                    }
                },
                jeux[i].Title
            );

            bouton.Classes.Remove("pop");
            boite.Follow(bouton, .4);
            bouton.HorizontalAlignment = HorizontalAlignment.Center;
            bouton.VerticalAlignment = VerticalAlignment.Bottom;
            bouton.RenderTransformOrigin = new(.5, .9, RelativeUnit.Relative);

            if (FonctionsWindows.Animations)
            {
                bouton.Transitions =
                [
                    new TransformOperationsTransition
                    {
                        Property = RenderTransformProperty,
                        Duration = TimeSpan.FromMilliseconds(620),
                        Easing = new Avalonia.Animation.Easings.CubicEaseOut(),
                    },
                    new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(450) },
                ];
            }

            socle.Children.Add(bouton);
            _cartes.Add((bouton, boite));
        }

        Button gauche = VisuelsJeu.Round(VisuelsJeu.Left, "Jeu précédent", () => Afficher(_position - 1));
        Button droite = VisuelsJeu.Round(VisuelsJeu.Right, "Jeu suivant", () => Afficher(_position + 1));
        gauche.HorizontalAlignment = HorizontalAlignment.Left;
        droite.HorizontalAlignment = HorizontalAlignment.Right;

        foreach (var boutonCourant in new[] { gauche, droite })
        {
            boutonCourant.VerticalAlignment = VerticalAlignment.Top;
            boutonCourant.Margin = new(0, 190, 0, 0);
            boutonCourant.ZIndex = 30;
        }

        _titre.TextAlignment = _note.TextAlignment = TextAlignment.Center;
        var texte = Ui.Column(4, _titre, _note);
        texte.VerticalAlignment = VerticalAlignment.Bottom;
        texte.Margin = new(40, 0, 40, 18);
        Children.AddRange([_lueur, socle, texte, gauche, droite]);

        KeyDown += (_, evenement) =>
        {
            if (evenement.Key is not (Key.Left or Key.Right))
            {
                return;
            }

            Afficher(_position + (evenement.Key == Key.Right ? 1 : -1));
            _cartes[_position].Card.Focus(NavigationMethod.Directional);
            SonsInterface.Play(GesteInterface.Survol);
            evenement.Handled = true;
        };

        AttachedToVisualTree += (_, _) => Ambiance.Follow(_session, _jeux[_position]);
        Afficher(Math.Max(0, jeux.FindIndex(jeu => jeu.Id == debut)));
    }

    void Afficher(int i)
    {
        var nombre = _jeux.Count;
        _position = (i + nombre) % nombre;

        for (var rang = 0; rang < nombre; rang++)
        {
            var ecart = (rang - _position + nombre) % nombre;

            if (ecart > nombre / 2)
            {
                ecart -= nombre;
            }

            var loin = Math.Abs(ecart);
            var x = Math.Sign(ecart) * (loin == 0 ? 0 : 150 + loin * 165);
            var (bouton, boite) = _cartes[rang];

            bouton.RenderTransform = TransformOperations.Parse(
                string.Create(CultureInfo.InvariantCulture, $"translateX({x}px) scale({1 - Math.Min(loin, 4) * .09})")
            );

            bouton.Opacity = loin <= 3 ? 1 : 0;
            bouton.ZIndex = 20 - loin;
            bouton.IsHitTestVisible = loin <= 3;
            bouton.IsTabStop = loin == 0;
            boite.Turn(ecart == 0 ? 18 : -Math.Sign(ecart) * 50);
        }

        var jeu = _jeux[_position];
        _affiches(jeu.Id);
        _titre.Text = jeu.Title;
        _note.Text = $"{jeu.Platform}, {(_session.Games.IsInstalled(jeu.Id) ? "installé" : Ui.Size(jeu.Size))}";
        Fondus.Replace(_lueur, VisuelsJeu.Backdrop(_session, jeu, 1280));
        Ambiance.Follow(_session, jeu);
    }
}
