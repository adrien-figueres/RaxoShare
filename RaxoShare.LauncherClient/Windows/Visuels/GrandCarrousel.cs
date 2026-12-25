using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Grand carrousel de l'accueil. Il avance seul, sauf sous la souris, au clavier ou si Windows réduit les animations.
/// </summary>
sealed class GrandCarrousel : UserControl
{
    /// <summary>Un jeu, ou bien une image, une actualité ou un événement (Item).</summary>
    public sealed record Slide(InfosJeu? Game, string Kick, ElementAffiche? Item = null)
    {
        public string Id => Game?.Id ?? Item!.Id;
        public string Title => Game?.Title ?? Item!.Title;
    }

    const double SecondesParDiapositive = 9;
    const double LargeurDeVignette = 84;

    readonly SessionLauncher _session;
    readonly List<Slide> _diapositives;
    readonly List<ElementLibre> _elements;
    readonly ConstructeurElements _dessinateur;
    readonly Action<string> _signalerAffichee;
    readonly Action<InfosJeu> _ouvrirJeu;
    readonly Panel _decors = new();
    readonly Panel _boites = new();

    readonly ContentControl _textes = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
    };

    readonly List<(Button Bouton, Border Progression)> _vignettes = [];
    readonly DispatcherTimer _minuterie = new() { Interval = TimeSpan.FromMilliseconds(50) };
    int _rang;
    double _secondesEcoulees;

    /// <param name="elements">Textes, boutons, logo, boîte et vignettes, à leur place.</param>
    /// <param name="depart">Identifiant de la diapositive à montrer d'abord, ou null.</param>
    public GrandCarrousel(
        SessionLauncher session,
        List<Slide> diapositives,
        List<ElementLibre> elements,
        ConstructeurElements dessinateur,
        double hauteur,
        string? depart,
        Action<string> signalerAffichee,
        Action<InfosJeu> ouvrirJeu
    )
    {
        _session = session;
        _diapositives = diapositives;
        _elements = elements;
        _dessinateur = dessinateur;
        _signalerAffichee = signalerAffichee;
        _ouvrirJeu = ouvrirJeu;
        Height = hauteur;
        ClipToBounds = true;

        var premierPlan = new Panel
        {
            MaxWidth = Page.Wide - 2 * Page.Side,
            Margin = new Thickness(Page.Side, 0),
            Children = { _boites, _textes },
        };

        AjouterVignettes(premierPlan);
        Content = new Panel { Children = { _decors, premierPlan } };

        _minuterie.Tick += (_, _) => Avancer();
        AttachedToVisualTree += (_, _) => Demarrer();
        DetachedFromVisualTree += (_, _) => _minuterie.Stop();

        int rangDeDepart = diapositives.FindIndex(diapositive => diapositive.Id == depart);
        Afficher(Math.Max(0, rangDeDepart));
    }

    // ---------- vignettes ----------
    void AjouterVignettes(Panel premierPlan)
    {
        var place = _elements.FirstOrDefault(element => element.Kind == TypesElementLibre.Thumbs && !element.Hidden);

        if (_diapositives.Count < 2 || place is null)
        {
            return;
        }

        var rangee = Ui.Row(8);
        rangee.VerticalAlignment = VerticalAlignment.Bottom;

        for (int rang = 0; rang < _diapositives.Count; rang++)
        {
            rangee.Children.Add(Vignette(rang));
        }

        var calque = new PanneauLibre(Page.Side);
        calque.Add(new Panel { Height = DispositionsOrigine.ThumbsHeight, Children = { rangee } }, place);
        premierPlan.Children.Add(calque);
    }

    Button Vignette(int rang)
    {
        var diapositive = _diapositives[rang];
        var boite = diapositive.Game is { } jeu ? new Boite3D(_session, jeu, .37) : null;

        if (boite is not null)
        {
            boite.HorizontalAlignment = HorizontalAlignment.Center;
        }

        var progression = new Border
        {
            Background = Ui.Sun,
            Height = 5,
            Width = 0,
            HorizontalAlignment = HorizontalAlignment.Left,
            CornerRadius = new CornerRadius(3),
        };

        var piste = new Border
        {
            Width = LargeurDeVignette,
            Height = 5,
            CornerRadius = new CornerRadius(3),
            Background = new SolidColorBrush(ThemeLauncher.Alpha(ThemeLauncher.Current.Tint, .28)),
            Child = progression,
        };

        Control dessin = boite is not null ? boite : ImageReduite(diapositive.Item);
        var bouton = VisuelsJeu.Bare(Ui.Column(13, dessin, piste), () => Afficher(rang), diapositive.Title);
        bouton.VerticalAlignment = VerticalAlignment.Bottom;
        boite?.Follow(bouton, .5);
        _vignettes.Add((bouton, progression));

        return bouton;
    }

    Border ImageReduite(ElementAffiche? element)
    {
        return new Border
        {
            Width = 76,
            Height = 50,
            CornerRadius = Ui.R(10),
            ClipToBounds = true,
            Background = Ui.Shade,
            Child = element?.Image is { } adresse ? Ui.Picture(_session.Picture(adresse, 320)) : null,
        };
    }

    // ---------- défilement ----------
    void Demarrer()
    {
        if (_diapositives.Count > 1 && FonctionsWindows.Animations)
        {
            _minuterie.Start();
        }

        SuivreCouleur();
    }

    void SuivreCouleur()
    {
        if (_diapositives[_rang].Game is { } jeu)
        {
            Ambiance.Follow(_session, jeu);
        }
        else
        {
            Ambiance.Rest();
        }
    }

    void Avancer()
    {
        bool fenetreActive = TopLevel.GetTopLevel(this) is Window { IsVisible: true, IsActive: true };

        if (
            IsPointerOver
            || IsKeyboardFocusWithin
            || !fenetreActive
        )
        {
            return;
        }

        _secondesEcoulees += _minuterie.Interval.TotalSeconds;

        if (_secondesEcoulees >= SecondesParDiapositive)
        {
            Afficher(_rang + 1);
        }
        else if (_vignettes.Count > 0)
        {
            _vignettes[_rang].Progression.Width = LargeurDeVignette * _secondesEcoulees / SecondesParDiapositive;
        }
    }

    // ---------- affichage ----------
    void Afficher(int rang)
    {
        bool premierAffichage = _decors.Children.Count == 0;
        _rang = (rang + _diapositives.Count) % _diapositives.Count;
        _secondesEcoulees = 0;
        var diapositive = _diapositives[_rang];

        MarquerVignette();
        _signalerAffichee(diapositive.Id);

        var textes = Textes(diapositive);
        _textes.Content = textes;

        if (!premierAffichage)
        {
            Mouvements.Enter(textes);
        }

        Fondus.Replace(_boites, Boite(diapositive));
        Fondus.Replace(_decors, Decor(diapositive));
        SuivreCouleur();
        PreparerDecorSuivant();
    }

    void MarquerVignette()
    {
        for (int rang = 0; rang < _vignettes.Count; rang++)
        {
            bool estAffichee = rang == _rang;
            _vignettes[rang].Bouton.Opacity = estAffichee ? 1 : .62;
            // Sans animation, la barre est pleine : elle indique seulement la diapositive affichée.
            _vignettes[rang].Progression.Width = estAffichee && !FonctionsWindows.Animations ? LargeurDeVignette : 0;
        }
    }

    PanneauLibre Textes(Slide diapositive)
    {
        var calque = new PanneauLibre(Page.Side);

        foreach (var element in _elements)
        {
            if (element.Kind is TypesElementLibre.Box or TypesElementLibre.Thumbs)
            {
                continue;
            }

            if (_dessinateur.Build(element, diapositive) is { } controle)
            {
                calque.Add(controle, element);
            }
        }

        return calque;
    }

    /// <summary>
    /// La boîte entre en tournant sur elle-même. Les petits formats sont agrandis pour tenir la scène.
    /// </summary>
    PanneauLibre Boite(Slide diapositive)
    {
        var calque = new PanneauLibre(Page.Side);

        var place = _elements.FirstOrDefault(element =>
            element.Kind == TypesElementLibre.Box && ConstructeurElements.Shows(element, diapositive)
        );

        if (diapositive.Game is not { } jeu || place is null)
        {
            return calque;
        }

        double echelle = (place.Size > 0 ? place.Size : 100) / 100;
        bool estPetitFormat = Boitier.For(jeu.Platform).H < 140;
        var boite = new Boite3D(_session, jeu, (estPetitFormat ? 2.7 : 2.15) * echelle) { Floating = true };
        boite.Turn(32, true);
        boite.AttachedToVisualTree += (_, _) => boite.Spin(-230);

        var bouton = VisuelsJeu.Bare(boite, () => _ouvrirJeu(jeu), jeu.Title);
        bouton.Classes.Remove("pop");
        bouton.VerticalAlignment = VerticalAlignment.Bottom;
        bouton.HorizontalAlignment = HorizontalAlignment.Center;
        boite.Follow(bouton, 0);

        var socle = new Panel
        {
            Width = DispositionsOrigine.BoxWidth * echelle,
            Height = DispositionsOrigine.BoxHeight * echelle,
            Children = { bouton },
        };

        calque.Add(socle, place);

        return calque;
    }

    Control Decor(Slide diapositive)
    {
        if (diapositive.Game is { } jeu)
        {
            return VisuelsJeu.Scenery(_session, jeu);
        }

        if (diapositive.Item!.Image is { } adresse)
        {
            return VisuelsJeu.Scenery(_session.Picture(adresse, 1600));
        }

        return new Panel();
    }

    /// <summary>Le décor suivant est chargé avant d'être affiché.</summary>
    void PreparerDecorSuivant()
    {
        var suivante = _diapositives[(_rang + 1) % _diapositives.Count];

        if (suivante.Game is { HasBackdrop: true } jeu)
        {
            _ = _session.Art(jeu, ImagesJeu.Background, 1600);
        }
    }
}
