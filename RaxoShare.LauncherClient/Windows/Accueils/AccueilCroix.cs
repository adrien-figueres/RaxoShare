using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

// ---------- XMB : une rangée d'icônes, une colonne ----------
sealed class AccueilCroix : Panel
{
    sealed record Entry(string Title, string Note, Func<Control> Picture, Action Open, InfosJeu? Game = null);

    const double Etape = 158;
    const double Rangee = 84;
    const double X = 250;

    readonly ContexteAccueil _contexte;
    readonly List<(string Id, string Name)> _onglets;
    readonly List<(Button Button, Control Icon, TextBlock Name)> _icones = [];

    readonly Canvas _rangee = new();
    readonly Canvas _colonne = new();

    readonly Panel _scene = new()
    {
        IsHitTestVisible = false,
        Opacity = .5,
        OpacityMask = new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative),
            EndPoint = new(1, 0, RelativeUnit.Relative),
            GradientStops = { new(Color.Parse("#00000000"), .34), new(Colors.Black, .8) },
        },
    };

    List<Entry> _elements = [];
    readonly List<(Button Button, TextBlock Title, TextBlock Note, Control Picture)> _rangees = [];
    static int _onglet = 1;
    static readonly Dictionary<int, int> Memoire = [];
    int _position;

    public AccueilCroix(ContexteAccueil contexte)
    {
        _contexte = contexte;
        ClipToBounds = true;

        _onglets =
        [
            ("profile", contexte.S.Me?.Name ?? "Profil"),
            ("home", "Jeux"),
            ("store", "Store"),
            ("library", "Bibliothèque"),
            ("community", "Communauté"),
            .. contexte.S.Me is { Messages: false } ? [] : new[] { ("messages", "Messages") },
            .. Bureau
                .Sections.Where(rubrique =>
                    rubrique.Id
                        is not ("profile" or "home" or "store" or "library" or "community" or "messages" or "settings")
                )
                .Select(rubrique => (rubrique.Id, rubrique.Name)),
            ("settings", "Réglages"),
        ];

        _onglet = Math.Min(_onglet, _onglets.Count - 1);

        for (var i = 0; i < _onglets.Count; i++)
        {
            var rang = i;
            var icone = _onglets[i].Id == "home" ? IconeJeux(48) : Accueils.Glyph(_onglets[i].Id, 48, Ui.Ink);
            icone.HorizontalAlignment = HorizontalAlignment.Center;
            var nom = Accueils.Short(_onglets[i].Name, 16);
            nom.HorizontalAlignment = HorizontalAlignment.Center;
            nom.MaxWidth = Etape - 12;

            var bouton = Accueils.Plain(
                new StackPanel
                {
                    Width = Etape,
                    Spacing = 10,
                    Background = Brushes.Transparent,
                    Children = { icone, nom },
                },
                () =>
                {
                    if (rang == _onglet)
                    {
                        Appuyer(Key.Enter);
                    }
                    else
                    {
                        ChoisirOnglet(rang);
                    }
                },
                _onglets[i].Name
            );

            if (FonctionsWindows.Animations)
            {
                bouton.Transitions = Accueils.Glide();
            }

            _rangee.Children.Add(bouton);
            _icones.Add((bouton, icone, nom));
        }

        // Le décor du jeu se fond aussi vers le haut, sinon son bord se verrait sous la barre.
        var fondu = new Panel
        {
            IsHitTestVisible = false,
            Children = { _scene },
            OpacityMask = new LinearGradientBrush
            {
                StartPoint = new(0, 0, RelativeUnit.Relative),
                EndPoint = new(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new(Color.Parse("#00000000"), 0),
                    new(Colors.Black, .3),
                    new(Colors.Black, .75),
                    new(Color.Parse("#00000000"), 1),
                },
            },
        };

        Children.AddRange([fondu, _colonne, _rangee]);

        PointerWheelChanged += (_, evenement) =>
        {
            ChoisirElement(_position + (evenement.Delta.Y < 0 ? 1 : -1));
            SonsInterface.Play(GesteInterface.Survol);
            evenement.Handled = true;
        };

        SizeChanged += (_, _) => Placer();
        this.Listen(Appuyer);
        ChoisirOnglet(_onglet);
    }

    static Avalonia.Controls.Shapes.Path IconeJeux(double taille) =>
        new()
        {
            Data = Geometry.Parse(
                "M7.4 7.4h9.2a4.8 4.8 0 0 1 4.7 5.8l-.7 3a2.4 2.4 0 0 1-4.1 1L14.6 15H9.4l-1.9 2.2a2.4 2.4 0 0 1-4.1-1l-.7-3a4.8 4.8 0 0 1 4.7-5.8zM8 9.8v3.2M6.4 11.4h3.2M15.6 11.4h.1M17.6 10h.1"
            ),
            Stroke = Ui.Ink,
            StrokeThickness = 1.8 * taille / 24,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Width = taille,
            Height = taille,
            Stretch = Stretch.Uniform,
        };

    bool Appuyer(Key cle)
    {
        switch (cle)
        {
            case Key.Left:
                ChoisirOnglet(_onglet - 1);
                return true;
            case Key.Right:
                ChoisirOnglet(_onglet + 1);
                return true;
            case Key.Up:
                ChoisirElement(_position - 1);
                return true;
            case Key.Down:
                ChoisirElement(_position + 1);
                return true;
            case Key.Enter:
                if (_elements.Count > 0)
                {
                    _elements[_position].Open();
                }

                return true;
            default:
                return false;
        }
    }

    List<Entry> Remplir(string id)
    {
        Entry Lien(string titre, string note, string icone, Action ouvrir) =>
            new(titre, note, () => Accueils.Glyph(icone, 40, Ui.Ink), ouvrir);

        Entry Jeu(InfosJeu jeu) =>
            new(
                jeu.Title,
                $"{jeu.Platform}, {_contexte.State(jeu)}",
                () => new Boite3D(_contexte.S, jeu, .36),
                () => _contexte.Open(jeu),
                jeu
            );

        var session = _contexte.S;
        var communaute = session.Community;

        string resumeMessages;

        if (session.Me is { Unread: > 0 } moi)
        {
            resumeMessages = Ui.Plural(moi.Unread, "message non lu", "messages non lus");
        }
        else
        {
            resumeMessages = "Aucun nouveau message";
        }

        return id switch
        {
            "home" => [.. _contexte.Games.Select(Jeu)],
            "store" =>
            [
                Lien(
                    "Parcourir le Store",
                    session.Catalog is { } catalogue ? Ui.Plural(catalogue.Games.Count, "jeu", "jeux") : "Hors ligne",
                    "store",
                    () => _contexte.Shell.Open("store")
                ),
                .. (session.Catalog?.Games ?? [])
                    .GroupBy(jeu => jeu.Platform)
                    .Select(plateforme => new Entry(
                        plateforme.Key,
                        Ui.Plural(plateforme.Count(), "jeu", "jeux"),
                        () =>
                            new Boite3D(
                                session,
                                plateforme.FirstOrDefault(jeu => jeu.HasCover) ?? plateforme.First(),
                                .36
                            ),
                        () => _contexte.Shell.Go(new PageStore(_contexte.Shell, plateforme.Key))
                    )),
            ],
            "library" =>
            [
                Lien(
                    "Tous les jeux de ce PC",
                    Ui.Plural(session.Games.InstalledGames().Count, "jeu installé", "jeux installés"),
                    "library",
                    () => _contexte.Shell.Open("library")
                ),
                .. session
                    .Games
                    .InstalledGames()
                    .OrderBy(jeu => jeu.Title)
                    .Select(jeu => Jeu(session.Game(jeu.Id) ?? jeu)),
            ],
            "community" =>
            [
                Lien(
                    "Forums et membres",
                    communaute is null ? "Hors ligne" : $"{communaute.Online.Count} en ligne",
                    "community",
                    () => _contexte.Shell.Open("community")
                ),
                .. (communaute?.Members ?? [])
                    .Where(membre => membre.Id != session.Me?.Id)
                    .OrderByDescending(membre => membre.Online)
                    .Take(40)
                    .Select(membre => new Entry(
                        membre.Name,
                        membre.Online ? "En ligne" : "Hors ligne",
                        () => Ui.Avatar(session, membre.Name, membre.Color, membre.Avatar, 48),
                        () => _contexte.Shell.Go(new PageProfil(_contexte.Shell, membre.Id))
                    )),
            ],
            "profile" =>
            [
                new(
                    "Mon profil",
                    session.Me is { Guest: false } ? "Heures, succès, vitrines" : "Créer un compte",
                    () =>
                        Ui.Avatar(
                            session,
                            session.Me?.Name ?? "?",
                            session.Me?.Color ?? Palette.Colors[0],
                            session.Me?.Avatar,
                            48
                        ),
                    () => _contexte.Shell.Open("profile")
                ),
                Lien("Thèmes", "Changer l'apparence du launcher", "settings", () =>
                    _contexte.Shell.Go(new PageThemes(_contexte.Shell))
                ),
                Lien("Changer d'utilisateur", "Fermer cette session", "community", _contexte.Shell.SwitchUser),
            ],
            "messages" =>
            [
                Lien("Boîte de réception", resumeMessages, "messages", () => _contexte.Shell.Open("messages")),
            ],
            "captures" =>
            [
                Lien(
                    "Mes captures",
                    Ui.Plural(session.Games.Tracker.Captures().Count, "image", "images"),
                    "captures",
                    () => _contexte.Shell.Open("captures")
                ),
            ],
            "settings" =>
            [
                Lien("Réglages", "Affichage, son, machines, mot de passe", "settings", () =>
                    _contexte.Shell.Open("settings")
                ),
                Lien("Thèmes", "Changer l'apparence du launcher", "settings", () =>
                    _contexte.Shell.Go(new PageThemes(_contexte.Shell))
                ),
            ],
            _ =>
            [
                Lien(Bureau.Sections.First(rubrique => rubrique.Id == id).Name, "Ouvrir", id, () =>
                    _contexte.Shell.Open(id)
                ),
            ],
        };
    }

    void ChoisirOnglet(int i)
    {
        _onglet = (i + _onglets.Count) % _onglets.Count;
        _elements = Remplir(_onglets[_onglet].Id);
        _colonne.Children.Clear();
        _rangees.Clear();

        for (var rang = 0; rang < _elements.Count; rang++)
        {
            var position = rang;
            var image = _elements[rang].Picture();
            image.HorizontalAlignment = HorizontalAlignment.Center;
            image.VerticalAlignment = VerticalAlignment.Center;
            TextBlock titre = Accueils.Short(_elements[rang].Title, 19);
            TextBlock note = Accueils.Short(_elements[rang].Note, 15, Ui.Mut, 1, FontWeight.Normal);
            var texte = Ui.Column(2, titre, note);
            texte.VerticalAlignment = VerticalAlignment.Center;

            var bouton = Accueils.Plain(
                new Grid
                {
                    Height = Rangee,
                    Width = 720,
                    Background = Brushes.Transparent,
                    ColumnDefinitions = new($"{Etape},*"),
                    Children = { image, texte.Cell(0, 1) },
                },
                () =>
                {
                    if (position == _position)
                    {
                        Appuyer(Key.Enter);
                    }
                    else
                    {
                        ChoisirElement(position);
                    }
                },
                _elements[rang].Title
            );

            if (FonctionsWindows.Animations)
            {
                bouton.Transitions = Accueils.Glide(240);
            }

            _colonne.Children.Add(bouton);
            _rangees.Add((bouton, titre, note, image));
        }

        if (_onglets[_onglet].Id == "home")
        {
            _position = _contexte.First;
        }
        else
        {
            _position = Math.Min(Memoire.GetValueOrDefault(_onglet), Math.Max(0, _elements.Count - 1));
        }

        ChoisirElement(_position);
    }

    void ChoisirElement(int i)
    {
        if (_elements.Count == 0)
        {
            return;
        }

        Memoire[_onglet] = _position = Math.Clamp(i, 0, _elements.Count - 1);

        if (_elements[_position].Game is { } jeu)
        {
            if (_onglets[_onglet].Id == "home")
            {
                _contexte.Seen(jeu.Id);
            }

            if (VisuelsJeu.IsWide(jeu))
            {
                Fondus.Replace(_scene, VisuelsJeu.Backdrop(_contexte.S, jeu, 1280));
            }
            else
            {
                _scene.Children.Clear();
            }
        }
        else
        {
            _scene.Children.Clear();
        }

        Placer();
    }

    void Placer()
    {
        double y = Math.Max(130, Bounds.Height * .24);
        double premier = y + 124;

        for (var i = 0; i < _icones.Count; i++)
        {
            var actif = i == _onglet;

            _icones[i].Button.RenderTransform = Accueils.Move(
                X + (i - _onglet) * Etape,
                y - (actif ? 10 : 0),
                actif ? 1.18 : .82
            );

            if (actif)
            {
                _icones[i].Button.Opacity = 1;
            }
            else if (i < _onglet - 2)
            {
                _icones[i].Button.Opacity = 0;
            }
            else
            {
                _icones[i].Button.Opacity = .6;
            }

            _icones[i].Name.Opacity = actif ? 1 : 0;
        }

        for (var i = 0; i < _rangees.Count; i++)
        {
            var ecart = i - _position;

            // La ligne choisie est sous l'icône ; les précédentes remontent au-dessus de la rangée.
            _rangees[i].Button.RenderTransform = Accueils.Move(
                X,
                ecart >= 0 ? premier + ecart * Rangee : y - 26 + ecart * Rangee
            );

            if (ecart == 0)
            {
                _rangees[i].Button.Opacity = 1;
            }
            else if (ecart is < 0 and >= -2)
            {
                _rangees[i].Button.Opacity = .35;
            }
            else if (ecart is > 0 and < 9)
            {
                _rangees[i].Button.Opacity = .6;
            }
            else
            {
                _rangees[i].Button.Opacity = 0;
            }

            _rangees[i].Button.IsHitTestVisible = ecart is >= -2 and < 9;
            _rangees[i].Title.FontSize = ecart == 0 ? 25 : 19;
            _rangees[i].Note.IsVisible = ecart == 0;
        }
    }
}
