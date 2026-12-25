using System.Diagnostics;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.LauncherClient;

/// <summary>Bureau RaxoShare : fond d'écran, page en cours, et cadre composé par le thème (Chrome).</summary>
sealed class Bureau : UserControl
{
    static readonly (string Id, string Name, string Icon)[] Applications =
    [
        (
            "home",
            "Accueil",
            "M4 11.2 12 4l8 7.2V19a1.6 1.6 0 0 1-1.6 1.6H5.6A1.6 1.6 0 0 1 4 19zM9.6 20.4v-5.6h4.8v5.6"
        ),
        (
            "store",
            "Store",
            "M5.2 8.4h13.6l1 10.4a1.8 1.8 0 0 1-1.8 2H6a1.8 1.8 0 0 1-1.8-2zM8.4 11V7.4a3.6 3.6 0 0 1 7.2 0V11"
        ),
        ("library", "Bibliothèque", "M3.6 4.4h3.8v15.4H3.6zM7.4 7.4h4.2v12.4H7.4zM12.9 5.8l3.8-1 3.8 14-3.8 1z"),
        (
            "shares",
            "Dossiers",
            "M3.4 7.4A1.8 1.8 0 0 1 5.2 5.6h4.2l2 2.4h7.4a1.8 1.8 0 0 1 1.8 1.8v7.4a1.8 1.8 0 0 1-1.8 1.8H5.2a1.8 1.8 0 0 1-1.8-1.8z"
        ),
        (
            "community",
            "Communauté",
            "M9 11a3.6 3.6 0 1 0 0-7.2A3.6 3.6 0 0 0 9 11zM2.6 20a6.4 6.4 0 0 1 12.8 0M16 4.2a3.4 3.4 0 0 1 0 6.4M18 14.4a6 6 0 0 1 3.4 5.6"
        ),
        ("messages", "Messages", "M4 5h16v11.4H11L6.6 20v-3.6H4zM8 9.2h8M8 12.4h5"),
        (
            "captures",
            "Captures",
            "M4.6 7.4h2.8l1.7-2.6h5.8l1.7 2.6h2.8A1.6 1.6 0 0 1 21 9v9a1.6 1.6 0 0 1-1.6 1.6H4.6A1.6 1.6 0 0 1 3 18V9a1.6 1.6 0 0 1 1.6-1.6zM12 16.6a3.4 3.4 0 1 0 0-6.8 3.4 3.4 0 0 0 0 6.8z"
        ),
        .. RubriqueImport(),
        ("profile", "Profil", ""),
        (
            "settings",
            "Réglages",
            "M3.4 7h9.2M18.6 7h2M15.6 10a3 3 0 1 0 0-6 3 3 0 0 0 0 6zM20.6 17h-9.2M5.4 17h-2M8.4 20a3 3 0 1 0 0-6 3 3 0 0 0 0 6z"
        ),
    ];

    /// <summary>La rubrique n'existe que sur un PC qui a les scripts d'import.</summary>
    static (string Id, string Name, string Icon)[] RubriqueImport()
    {
        if (SessionLauncher.ImportRomStation is null)
        {
            return [];
        }

        return [("romstation", "Import RomStation", "M12 3.6v10.8M7.6 10.2l4.4 4.4 4.4-4.4M4 15.4v3a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-3")];
    }

    readonly FenetrePrincipale _fenetre;
    readonly FondEcran _mur = new();

    readonly TransitioningContentControl _contenu = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
    };

    readonly TextBlock _horloge = Ui.Text("", 15, null, true);
    readonly TextBlock _enLigne = Ui.Text("", 15, null, true);
    readonly TextBlock _partieEnCours = Ui.Text("", 15, Ui.Ok, true);
    readonly TextBlock _tache = Ui.Text("", 15, null, true);

    readonly ProgressBar _barreTache = new()
    {
        Maximum = 1,
        Width = 90,
        MinWidth = 90,
        VerticalAlignment = VerticalAlignment.Center,
    };

    readonly Border _cadreTache;
    readonly Border _cadrePartie;

    readonly SolidColorBrush _pointEnLigne = new(Colors.Gray);
    readonly Border _bandeau;
    readonly BandeauMiseAJour _bandeauMiseAJour;
    readonly Panel _racine = new();
    EcranMiseAJour? _miseAJour;
    EcranChargement? _chargement;
    readonly TextBlock _texteBandeau = Ui.Text("", 16, Ui.Deep, true);

    readonly Panel _superposition = new()
    {
        IsVisible = false,
        Background = new SolidColorBrush(Color.FromArgb(236, 16, 7, 14)),
    };

    readonly Dictionary<string, Button> _dock = [];
    readonly ContentControl _avatarDock = new();
    readonly ElementsCadre _parties;
    readonly Control _cadre;
    string? _rubrique;
    bool _remplace;
    readonly TextBlock _texteNonLus = Ui.Text("", 12, Ui.AccInk, true);
    readonly Border _nonLus;
    readonly DispatcherTimer _minuterieBandeau = new() { Interval = TimeSpan.FromSeconds(6) };
    readonly Stack<Page> _retour = [];
    readonly HashSet<string> _signale = [];
    Page _page;
    string? _moi;

    public SessionLauncher Session { get; }

    public static IReadOnlyList<(string Id, string Name, string Icon)> Sections => Applications;

    /// <summary>Avancement affiché par l'écran de chargement ; null s'il n'est pas à l'écran.</summary>
    public double? LoadingShown => _chargement?.Shown;

    /// <param name="chargement">Avancement à reprendre, si le bureau remplacé était encore en chargement.</param>
    public Bureau(
        FenetrePrincipale fenetre,
        SessionLauncher session,
        Func<Bureau, Page>? debut = null,
        double? chargement = null
    )
    {
        _fenetre = fenetre;
        Session = session;
        _contenu.PageTransition = FonctionsWindows.Animations ? new CrossFade(TimeSpan.FromMilliseconds(260)) : null;

        // Barre d'état
        foreach (var texte in new[] { _horloge, _enLigne, _partieEnCours, _tache })
        {
            texte.VerticalAlignment = VerticalAlignment.Center;
            texte.TextWrapping = TextWrapping.NoWrap;
        }

        static Border Pastille(Control controle) =>
            new()
            {
                Child = controle,
                Background = Ui.Shade,
                CornerRadius = Ui.R(20),
                Height = 40,
                Padding = new(17, 0),
            };

        _cadreTache = Pastille(Ui.Row(12, _tache, _barreTache));
        _cadrePartie = Pastille(_partieEnCours);
        var horloge = Pastille(_horloge);

        var personnes = Ui.Tile(
            Pastille(
                Ui.Row(
                    10,
                    new Border
                    {
                        Width = 9,
                        Height = 9,
                        CornerRadius = new(5),
                        Background = _pointEnLigne,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                    _enLigne
                )
            ),
            () => Open("community"),
            "Voir qui est en ligne"
        );

        var chevron = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M1 1 6 6 11 1"),
            Stroke = Ui.Ink,
            StrokeThickness = 2.4,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Width = 12,
            Height = 7,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var marque = new MarqueRaxo(24) { VerticalAlignment = VerticalAlignment.Center };

        var menu = new Button
        {
            Content = Ui.Row(11, marque, chevron),
            Classes = { "tile" },
            Padding = new(8, 6),
        };

        Avalonia.Automation.AutomationProperties.SetName(menu, "Menu RaxoShare");

        menu.Flyout = new MenuFlyout
        {
            ItemsSource = new[]
            {
                EntreeDeMenu("Plein écran", BasculerPleinEcran),
                EntreeDeMenu("Changer d'utilisateur", SwitchUser),
                EntreeDeMenu("Réduire", _fenetre.HideToTray),
                EntreeDeMenu("Quitter RaxoShare", _fenetre.QuitApp),
            },
        };

        _texteNonLus.HorizontalAlignment = HorizontalAlignment.Center;

        _nonLus = new()
        {
            Child = _texteNonLus,
            Background = Ui.Acc,
            CornerRadius = new(10),
            MinWidth = 20,
            Height = 20,
            Padding = new(5, 1),
            Margin = new(12, -13, -9, 0),
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
        };

        _parties = new(
            _contenu,
            menu,
            _cadrePartie,
            _cadreTache,
            personnes,
            horloge,
            [.. Applications.Select(application => (application.Id, application.Name))],
            FabriquerBouton,
            ChangerRubrique,
            () => Open("home")
        );

        var cadre = CadreNavigation.Build(_parties);

        if (!ThemeLauncher.Current.FollowsGame)
        {
            cadre = Ajuster(cadre);
        }

        _cadre = cadre;
        ReserveWindowButtons();

        _bandeau = new()
        {
            Child = _texteBandeau,
            Background = Ui.Ink,
            CornerRadius = Ui.R(26),
            Padding = new(26, 15),
            Margin = new(20, 0, 20, 112),
            BoxShadow = BoxShadows.Parse("0 18 44 0 #66000000"),
            MaxWidth = 640,
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
        };

        _minuterieBandeau.Tick += (_, _) =>
        {
            _bandeau.IsVisible = false;
            _minuterieBandeau.Stop();
        };

        _superposition.PointerPressed += (_, evenement) =>
        {
            SonsInterface.Play(GesteInterface.Retour);
            _superposition.IsVisible = false;
            evenement.Handled = true; // ce clic ferme l'image, il ne déplace pas la fenêtre
        };

        _bandeauMiseAJour = new(InstallUpdate, Session.PostponeUpdate);
        DockPanel.SetDock(_bandeauMiseAJour, Avalonia.Controls.Dock.Top);

        var ecran = new Panel { Children = { _mur, cadre, _bandeau, _superposition }, ClipToBounds = true };

        _racine.Children.Add(new DockPanel { Children = { _bandeauMiseAJour, ecran } });
        Content = _racine;

        _page = debut?.Invoke(this) ?? new PageAccueil(this);
        _contenu.Content = _page;
        Session.Changed += Actualiser;
        Session.Notice += Notify;
        Session.Revoked += SurRevocation;
        Actualiser();

        if (Session.Loading || chargement is not null)
        {
            AfficherChargement(chargement ?? 0);
        }
    }

    /// <summary>Laisse la place des boutons de la fenêtre, qui disparaissent en plein écran.</summary>
    public void ReserveWindowButtons()
    {
        bool visibles = _fenetre.WindowState != WindowState.FullScreen;

        if (_parties.WindowButtons is not null)
        {
            _parties.WindowButtons(visibles);
        }
        else if (visibles)
        {
            _cadre.Margin = new(0, DecorationFenetre.Bande, 0, 0);
        }
        else
        {
            _cadre.Margin = new(0);
        }
    }

    // ---------- premier chargement ----------
    void AfficherChargement(double avancement)
    {
        _chargement = new EcranChargement(Session, avancement);
        _chargement.Finished += TerminerChargement;
        _racine.Children.Add(_chargement);
    }

    async void TerminerChargement()
    {
        EcranChargement? ecran = _chargement;

        if (ecran is null)
        {
            return;
        }

        _chargement = null;
        Actualiser();
        await ecran.FadeOutAsync();
        _racine.Children.Remove(ecran);
    }

    /// <summary>
    /// Met le cadre d'un thème à l'échelle de la fenêtre : rien ne déborde dans une petite, rien ne se perd sur un
    /// grand écran.
    /// </summary>
    Control Ajuster(Control cadre)
    {
        var echelle = new ScaleTransform();
        var boite = new LayoutTransformControl { LayoutTransform = echelle, Child = cadre };

        SizeChanged += (_, evenement) =>
        {
            var largeur = evenement.NewSize.Width;
            var hauteur = evenement.NewSize.Height;

            var echelleCourante = Math.Round(
                Math.Clamp(Math.Min(largeur / 1400, hauteur / 780), .7, 1)
                    * Math.Clamp(Math.Min(largeur / 1700, hauteur / 1000), 1, 1.7),
                3
            );

            echelle.ScaleX = echelleCourante;
            echelle.ScaleY = echelleCourante;
        };

        return boite;
    }

    /// <summary>Bouton d'une rubrique, à l'habillage choisi par le thème.</summary>
    Button FabriquerBouton(string id, string classe, bool avecIcone)
    {
        var application = Applications.First(rubrique => rubrique.Id == id);

        string titre;

        if (ThemeLauncher.Current.Caps || classe is "pause" or "plaque")
        {
            titre = application.Name.ToUpper();
        }
        else
        {
            titre = application.Name;
        }

        var nom = new TextBlock
        {
            Text = titre,
            Classes = { "nom" },
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center,
        };

        Control icone;

        if (!avecIcone)
        {
            icone = new Panel();
        }
        else if (id == "profile")
        {
            icone = _avatarDock;
        }
        else
        {
            icone = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(application.Icon),
                StrokeThickness = 2.1,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round,
                Width = 24,
                Height = 24,
                Stretch = Stretch.None,
            };
        }

        icone.VerticalAlignment = VerticalAlignment.Center;

        if (id == "messages")
        {
            icone = new Panel { Children = { icone, _nonLus }, VerticalAlignment = VerticalAlignment.Center };

            if (!avecIcone)
            {
                _nonLus.Margin = new(0, 0, 7, 0); // la pastille précède le nom
            }
        }

        Control contenu;

        if (classe == "cote")
        {
            contenu = Ui.Row(14, icone, nom);
        }
        else if (classe == "dock" || !avecIcone)
        {
            contenu = Ui.Row(0, icone, new Border { Child = nom, ClipToBounds = classe == "dock" });
        }
        else
        {
            contenu = icone;
        }

        var bouton = new Button { Classes = { "nav", classe }, Content = contenu };
        Avalonia.Automation.AutomationProperties.SetName(bouton, application.Name);

        if (avecIcone && classe != "cote")
        {
            ToolTip.SetTip(bouton, application.Name);
            ToolTip.SetPlacement(bouton, classe == "signet" ? PlacementMode.Right : PlacementMode.Top);
            ToolTip.SetShowDelay(bouton, 250);
        }

        bouton.Click += (_, _) => Open(id);
        return _dock[id] = bouton;
    }

    /// <summary>Rubrique précédente ou suivante, en boucle.</summary>
    void ChangerRubrique(int sens)
    {
        var affiches = Applications
            .Where(application => !_dock.TryGetValue(application.Id, out var bouton) || bouton.IsVisible)
            .Select(application => application.Id)
            .ToList();

        Open(affiches[(Math.Max(0, affiches.IndexOf(_page.Section)) + sens + affiches.Count) % affiches.Count]);
    }

    static MenuItem EntreeDeMenu(string texte, Action action)
    {
        var entree = new MenuItem { Header = texte };
        entree.Click += (_, _) => action();
        return entree;
    }

    public void Close()
    {
        Session.Changed -= Actualiser;
        Session.Notice -= Notify;
        Session.Revoked -= SurRevocation;
        _minuterieBandeau.Stop();

        if (_miseAJour is not null)
        {
            _miseAJour.Closed -= FermerMiseAJour;
            _miseAJour.Cancel();
        }
    }

    void Actualiser()
    {
        // Une mise à jour en cours garde son écran : le bureau attend dessous.
        if (_remplace || _miseAJour is not null)
        {
            return;
        }

        // Le thème est enregistré dans le compte : il peut venir d'un autre PC, ou d'un changement d'utilisateur.
        if (Session.Me is { } utilisateur && ThemeLauncher.Of(utilisateur.Theme) != ThemeLauncher.Current)
        {
            _remplace = true;
            Dispatcher.UIThread.Post(() => _fenetre.UseTheme(utilisateur.Theme));
            return;
        }

        _bandeauMiseAJour.Update(Session);
        _horloge.Text = DateTime.Now.ToString("HH:mm");
        var enLigne = Session.Community?.Online.Count ?? 0;

        if (Session.Agent.Connecting)
        {
            _enLigne.Text = "Connexion…";
        }
        else if (!Session.Online)
        {
            _enLigne.Text = "Hors ligne";
        }
        else if (Session.Community is null)
        {
            _enLigne.Text = "Connexion…";
        }
        else
        {
            _enLigne.Text = $"{enLigne} en ligne";
        }

        _pointEnLigne.Color = Color.Parse(Session.Online ? "#86e5b4" : "#b9a9b4");
        _cadrePartie.IsVisible = Session.Games.Tracker.PlayingTitle is not null;
        _partieEnCours.Text = Session.Games.Tracker.PlayingTitle is { } titre ? $"Joue à {titre}" : "";

        var taches = Session.Games.State().Jobs;
        var tache = taches.FirstOrDefault(tacheCourante => tacheCourante.State == EtatsTache.Running);
        _cadreTache.IsVisible = tache is not null;

        if (tache is not null)
        {
            _tache.Text = $"{tache.Title} : {tache.Step.ToLower()}";
            _barreTache.Value = tache.Total > 0 ? (double)tache.Done / tache.Total : 0;
        }

        foreach (
            var tacheVoulue in taches.Where(tacheCourante =>
                tacheCourante.State == EtatsTache.Failed && _signale.Add(tacheCourante.GameId + tacheCourante.Error)
            )
        )
        {
            Notify($"{tacheVoulue.Title} : {tacheVoulue.Error}");
        }

        var moi = Session.Me?.ToString() ?? "";

        if (moi != _moi)
        {
            _moi = moi;
            var couleur = Session.Me?.Color ?? Palette.Colors[0];
            Ambiance.Profile(Session.Me?.Guest == true ? "#a3216b" : couleur);
            _avatarDock.Content = Ui.Avatar(Session, Session.Me?.Name ?? "?", couleur, Session.Me?.Avatar, 28);
        }

        var nonLus = Session.Me?.Unread ?? 0;

        _nonLus.IsVisible = nonLus > 0;
        _texteNonLus.Text = nonLus > 99 ? "99+" : nonLus.ToString();

        foreach (var (id, bouton) in _dock)
        {
            if (id == "messages")
            {
                bouton.IsVisible = Session.Me is not { Messages: false };
            }

            var actif = id == _page.Section;
            bouton.Classes.Set("on", actif);
            ToolTip.SetServiceEnabled(bouton, !actif);

            if (bouton.Classes.Contains("dock") && bouton.Content is StackPanel { Children: [_, Border nom] })
            {
                nom.Margin = new(actif ? 9 : 0, 0, 0, 0);
            }
        }

        if (_rubrique != _page.Section)
        {
            _rubrique = _page.Section;
            _parties.Moved?.Invoke(_rubrique);
        }

        _page.Update();
    }

    // ---------- navigation ----------
    public void Open(string rubrique)
    {
        SonsInterface.Play(GesteInterface.Rubrique);
        _retour.Clear();

        Afficher(
            rubrique switch
            {
                "store" => new PageStore(this),
                "library" => new PageBibliotheque(this),
                "shares" => new PageRepertoires(this),
                "community" => new PageCommunaute(this),
                "messages" => new PageMessages(this),
                "captures" => new PageCaptures(this),
                "romstation" when SessionLauncher.ImportRomStation is { } atelier => new PageImport(this, atelier),
                "settings" => new PageReglages(this),
                "profile" when Session.Me?.Id is { } id => new PageProfil(this, id),
                "profile" => new PageReglages(this), // invité ou hors ligne : proposer le compte
                _ => new PageAccueil(this),
            }
        );
    }

    /// <summary>Vrai si la fenêtre est affichée et au premier plan.</summary>
    public bool Watched => _fenetre.Watched;

    /// <summary>Ouvre la page dont parle une notification ; Retour ramène à sa rubrique.</summary>
    public void Open(Nouveaute nouveaute)
    {
        _superposition.IsVisible = false;

        Open(
            nouveaute.Kind switch
            {
                TypesNouveaute.Message => "messages",
                TypesNouveaute.Game => "store",
                TypesNouveaute.Forum => "community",
                TypesNouveaute.Install => "library",
                TypesNouveaute.Deployment => "library",
                TypesNouveaute.Update => "settings",
                _ => "home",
            }
        );

        if (nouveaute.Target is not { } id)
        {
            return;
        }

        Page? page = nouveaute.Kind switch
        {
            TypesNouveaute.Message => new PageConversation(this, id),
            TypesNouveaute.Game or TypesNouveaute.Install => new PageJeu(this, id),
            TypesNouveaute.Forum => new PageSujet(this, id),
            TypesNouveaute.News => new PageArticle(this, id),
            TypesNouveaute.Deployment => new PageEnvois(this),
            _ => null,
        };

        if (page is not null)
        {
            Go(page);
        }
    }

    /// <summary>Vrai si la page en cours montre déjà cette nouveauté.</summary>
    public bool AlreadyShows(Nouveaute nouveaute)
    {
        return nouveaute.Kind switch
        {
            TypesNouveaute.Message => _page is PageMessages or PageConversation,
            TypesNouveaute.Forum => _page.Section == "community",
            TypesNouveaute.Deployment => _page is PageEnvois,
            TypesNouveaute.Update => _bandeauMiseAJour.IsVisible || _miseAJour is not null,
            _ => false,
        };
    }

    /// <summary>Annonce dans la fenêtre ; les échecs y sont déjà signalés par Actualiser.</summary>
    public void Announce(Nouveaute nouveaute)
    {
        if (!nouveaute.Failed)
        {
            Notify($"{nouveaute.Title} : {nouveaute.Text}");
        }
    }

    public void Go(Page page)
    {
        SonsInterface.Play(GesteInterface.Ouverture);
        _retour.Push(_page);
        Afficher(page);
    }

    public void Back()
    {
        SonsInterface.Play(GesteInterface.Retour);

        if (_retour.TryPop(out var page))
        {
            Afficher(page);
        }
        else
        {
            Open("home");
        }
    }

    void Afficher(Page page)
    {
        _page = page;
        _contenu.Content = page;
        Actualiser();
    }

    public bool HandleKey(KeyEventArgs evenement)
    {
        if (evenement.Key == Key.F11)
        {
            BasculerPleinEcran();
            return true;
        }

        if (_chargement is not null)
        {
            return true;
        }

        if (_miseAJour is not null)
        {
            // Le bureau est recouvert : ses raccourcis attendent.
            return evenement.Key == Key.Escape;
        }

        if (
            ThemeLauncher.Current.Nav == TypeNavigation.Keys
            && evenement.Key is >= Key.F1 and <= Key.F10
            && evenement.Key - Key.F1 < Applications.Length
        )
        {
            Open(Applications[evenement.Key - Key.F1].Id);
            return true;
        }

        if (ThemeLauncher.Current.Nav == TypeNavigation.Tabs && evenement.Key is (Key.PageUp or Key.PageDown))
        {
            ChangerRubrique(evenement.Key == Key.PageUp ? -1 : 1);
            return true;
        }

        if (_superposition.IsVisible && evenement.Key is (Key.Left or Key.Right))
        {
            _tour?.Invoke(evenement.Key == Key.Right ? 1 : -1);
            SonsInterface.Play(GesteInterface.Survol);
            return true;
        }

        if (evenement.Key != Key.Escape)
        {
            return false;
        }

        if (_superposition.IsVisible)
        {
            SonsInterface.Play(GesteInterface.Retour);
            _superposition.IsVisible = false;
        }
        else
        {
            Back();
        }

        return true;
    }

    // ---------- actions ----------
    public void Notify(string texte)
    {
        _texteBandeau.Text = texte;
        _bandeau.IsVisible = true;

        if (FonctionsWindows.Animations)
        {
            Depiler(_bandeau);
        }

        _minuterieBandeau.Stop();
        _minuterieBandeau.Start();
    }

    /// <summary>Le message arrive d'en bas avec un léger rebond.</summary>
    static void Depiler(Control controle)
    {
        controle.Transitions = null;

        controle.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse(
            "translateY(46px) scale(0.86)"
        );

        Dispatcher.UIThread.Post(
            () =>
            {
                controle.Transitions =
                [
                    new TransformOperationsTransition
                    {
                        Property = RenderTransformProperty,
                        Duration = TimeSpan.FromMilliseconds(420),
                        Easing = new Avalonia.Animation.Easings.BackEaseOut(),
                    },
                ];

                controle.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse(
                    "translateY(0px) scale(1)"
                );
            },
            DispatcherPriority.Loaded
        );
    }

    public static string Explain(Exception erreur) =>
        erreur switch
        {
            ErreurServeurException
            or ArgumentException
            or InvalidOperationException
            or IOException { InnerException: null } => erreur.Message,
            System.Security.Authentication.AuthenticationException
            or HttpRequestException { InnerException: System.Security.Authentication.AuthenticationException } =>
                "Connexion sécurisée impossible. Soit le certificat du serveur a changé, soit ce Windows ne gère pas TLS 1.3 (Windows 11 est nécessaire).",
            _ => "Serveur injoignable. Vérifiez que le PC serveur est allumé et sur le même réseau.",
        };

    public async void Run(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception erreur)
        {
            Notify(Explain(erreur));
        }
    }

    public void Play(InfosJeu jeu)
    {
        if (Session.Games.Tracker.PlayingTitle is { } titre)
        {
            Notify($"{titre} est déjà en cours. Quittez-le d'abord.");
            return;
        }

        Notify($"Lancement de {jeu.Title}…");

        // Le premier lancement peut décompresser une archive : pas sur le thread de l'interface.
        Run(() =>
            Task.Run(() =>
            {
                try
                {
                    Session.Games.Launch(jeu.Id);
                }
                catch (System.ComponentModel.Win32Exception erreur)
                {
                    throw new InvalidOperationException(erreur.Message);
                }
            })
        );
    }

    Action<int>? _tour;

    /// <summary>Images en grand ; les flèches passent de l'une à l'autre.</summary>
    public void ShowImages(IReadOnlyList<Func<Task<Bitmap?>>> images, int position)
    {
        var image = new ContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };

        var compte = Ui.Text("", 14, Ui.Mut);
        compte.HorizontalAlignment = HorizontalAlignment.Center;
        compte.VerticalAlignment = VerticalAlignment.Bottom;
        compte.Margin = new(0, 0, 0, 14);

        void Show(int i)
        {
            position = (i + images.Count) % images.Count;
            var imageCourante = Ui.Picture(images[position](), Stretch.Uniform);
            imageCourante.Margin = new(90, 40);
            image.Content = imageCourante;
            compte.Text = images.Count > 1 ? $"{position + 1} sur {images.Count}" : "";
        }

        _tour = sens => Show(position + sens);
        _superposition.Children.Clear();
        _superposition.Children.Add(image);
        _superposition.Children.Add(compte);

        if (images.Count > 1)
        {
            Button gauche = VisuelsJeu.Round(VisuelsJeu.Left, "Image précédente", () => _tour(-1));
            Button droite = VisuelsJeu.Round(VisuelsJeu.Right, "Image suivante", () => _tour(1));
            gauche.HorizontalAlignment = HorizontalAlignment.Left;
            droite.HorizontalAlignment = HorizontalAlignment.Right;
            gauche.Margin = new(24);
            droite.Margin = new(24);
            gauche.VerticalAlignment = droite.VerticalAlignment = VerticalAlignment.Center;
            _superposition.Children.Add(gauche);
            _superposition.Children.Add(droite);
        }

        _superposition.IsVisible = true;
        Show(position);
    }

    /// <summary>Enregistre le thème dans le compte puis l'applique aussitôt, sans quitter la page des thèmes.</summary>
    public void ChooseTheme(string id) =>
        Run(async () =>
        {
            if (Session.Me is not { Guest: false })
            {
                throw new InvalidOperationException("Connectez-vous avec un compte pour choisir un thème.");
            }

            await Session.SetThemeAsync(id);
            _remplace = true;
            _fenetre.UseTheme(id, bureau => new PageThemes(bureau));
            SonsInterface.Play(GesteInterface.Rubrique); // un aperçu des sons du nouveau thème
        });

    public void Fullscreen(bool actif) => _fenetre.WindowState = actif ? WindowState.FullScreen : WindowState.Normal;

    void BasculerPleinEcran()
    {
        var actif = _fenetre.WindowState != WindowState.FullScreen;
        Fullscreen(actif);
        Session.Save(Session.Settings with { Fullscreen = actif });
    }

    void SurRevocation() =>
        _fenetre.EndSession("Ce PC a été révoqué ou les invités ne sont plus acceptés. Reconnectez-vous.");

    public async void SwitchUser()
    {
        string? message = null;

        try
        {
            await Session.Server.LogoutAsync();
        }
        catch (Exception)
        {
            message = "Le serveur n'a pas répondu : révoquez aussi ce PC depuis les réglages d'un autre launcher.";
        }

        _fenetre.EndSession(message);
    }

    /// <summary>
    /// Copie la vidéo ou la notice d'un jeu dans un dossier temporaire, puis l'ouvre avec le programme choisi dans
    /// Windows.
    /// </summary>
    public void OpenExtra(InfosJeu jeu, string genre) =>
        Run(async () =>
        {
            Notify(genre == ImagesJeu.Video ? "Chargement de la vidéo…" : "Chargement de la notice…");
            var dossier = Path.Combine(Path.GetTempPath(), "RaxoShare-medias");

            // Les fichiers des fois précédentes ne servent plus, sauf s'ils sont encore ouverts.
            if (Directory.Exists(dossier))
            {
                foreach (var ancien in Directory.EnumerateFiles(dossier))
                {
                    try
                    {
                        File.Delete(ancien);
                    }
                    catch (IOException) { }
                }
            }

            var fichier = await Session.Server.DownloadExtraAsync(jeu.Id, genre, dossier);

            try
            {
                Process.Start(new ProcessStartInfo(fichier) { UseShellExecute = true })?.Dispose();
            }
            catch (System.ComponentModel.Win32Exception)
            {
                throw new InvalidOperationException("Aucun programme de ce PC n'ouvre ce type de fichier.");
            }
        });

    /// <summary>Ouvre l'écran de mise à jour, qui commence aussitôt le téléchargement.</summary>
    public void InstallUpdate()
    {
        if (_miseAJour is not null)
        {
            return;
        }

        _miseAJour = new EcranMiseAJour(_fenetre, Session);
        _miseAJour.Closed += FermerMiseAJour;
        _racine.Children.Add(_miseAJour);
        _miseAJour.Start();
    }

    void FermerMiseAJour()
    {
        if (_miseAJour is null)
        {
            return;
        }

        _racine.Children.Remove(_miseAJour);
        _miseAJour = null;
        Actualiser();
    }
}
