using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using static RaxoShare.Setup.Interface.Elements;
using Path = Avalonia.Controls.Shapes.Path;

namespace RaxoShare.Setup.Interface;

/// <summary>Fenêtre des installateurs : le parcours descend à gauche, l'étape en cours est à droite.</summary>
public abstract class FenetreParcours : Window
{
    /// <summary>Étape dont le bouton lance l'installation.</summary>
    protected const string NomInstallation = "Installation";

    const double ArrondiFenetre = 30;

    const string TraitReduire = "M1 7H13";
    const string TraitAgrandir = "M2 2H12V12H2Z";
    const string TraitRestaurer = "M1 5H9V13H1ZM5 5V1H13V9H9";
    const string TraitFermer = "M1 1 13 13M13 1 1 13";

    readonly List<EtapeParcours> _etapes = [];
    readonly StackPanel _rail = new();

    readonly TransitioningContentControl _page = new()
    {
        ClipToBounds = true,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
    };

    readonly Button _suivant = new() { Classes = { "main" } };
    readonly Button _retour = new() { Content = "Retour" };

    readonly PageSlide _diapositive = new(TimeSpan.FromMilliseconds(380), PageSlide.SlideAxis.Vertical)
    {
        SlideInEasing = new CubicEaseOut(),
        SlideOutEasing = new CubicEaseOut(),
    };

    readonly TextBlock _avis = new()
    {
        FontSize = 15,
        Foreground = Erreur,
        FontWeight = FontWeight.Bold,
        TextWrapping = TextWrapping.Wrap,
        MaxLines = 3,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new(18, 0),
    };

    readonly Border _cadre;
    readonly Button _agrandir;

    int _position;

    bool _occupe;
    bool _termine;
    bool _controleEnCours;

    /// <summary>Bouton de l'étape « Installation ».</summary>
    protected abstract string LibelleInstaller { get; }

    /// <summary>Bouton de la dernière page.</summary>
    protected abstract string LibelleFin { get; }

    /// <summary>Lance l'installation, avec ExecuterAsync.</summary>
    protected abstract Task InstallerAsync();

    /// <summary>Clic sur le bouton de la dernière page.</summary>
    protected abstract void Terminer();

    protected FenetreParcours(string titre, string sousTitre)
    {
        Title = titre;
        Width = LargeurFenetre;
        Height = HauteurFenetre;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = Corps;
        FontWeight = FontWeight.Medium;
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];

        // Colonne de gauche : logo et parcours
        var logo = new StackPanel
        {
            Spacing = 2,
            Margin = new(0, 0, 0, 34),
            Children =
            {
                Marque(),
                Texte(sousTitre, 14, Attenue),
            },
        };

        var gauche = new Border
        {
            Width = 312,
            Background = Hex("#38000000"),
            Padding = new(34, 34, 20, 20),
            Child = new StackPanel { Children = { logo, _rail } },
        };

        // Pied : retour et suite
        _suivant.Click += (_, _) => EtapeSuivante();
        _retour.Click += (_, _) => Go(_position - 1);
        _suivant.IsDefault = true;
        var pied = new DockPanel { Margin = new(56, 10, 44, 36), Children = { _suivant, _retour, _avis } };
        DockPanel.SetDock(_suivant, Dock.Right);
        DockPanel.SetDock(_retour, Dock.Left);

        // Boutons de la fenêtre, en haut à droite
        var reduire = BoutonFenetre("Réduire", TraitReduire);
        reduire.Click += (_, _) => WindowState = WindowState.Minimized;

        _agrandir = BoutonFenetre("Agrandir", TraitAgrandir);
        _agrandir.Click += (_, _) => BasculerAgrandissement();

        var fermer = BoutonFenetre("Fermer", TraitFermer);
        fermer.Click += (_, _) => Close();

        var boutonsFenetre = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new(18),
            Children = { reduire, _agrandir, fermer },
        };

        DockPanel.SetDock(pied, Dock.Bottom);
        DockPanel.SetDock(gauche, Dock.Left);
        var droite = new DockPanel { Children = { pied, _page } };
        var corps = new DockPanel { Children = { gauche, droite } };

        // La fenêtre n'a pas de barre de titre : on la déplace par son fond, page et colonne comprises.
        // Les boutons et les champs gardent leurs clics : ils les marquent comme traités.
        _cadre = new Border
        {
            Background = Brushes.Transparent,
            CornerRadius = new(ArrondiFenetre),
            ClipToBounds = true,
            Child = new Panel { Children = { Lueurs(), corps, boutonsFenetre } },
        };

        _cadre.PointerPressed += DeplacerParLeFond;
        Content = _cadre;

        Closing += (_, evenement) =>
        {
            if (_occupe)
            {
                evenement.Cancel = true;
            }
        }; // interrompre une installation la laisserait à moitié faite

        _page.PageTransition = _diapositive;
    }

    /// <summary>À appeler une fois la fenêtre prête : la première page est aussitôt construite.</summary>
    protected void Demarrer(IEnumerable<EtapeParcours> etapes)
    {
        _etapes.AddRange(etapes);
        Go(0);
    }

    // ---------- fenêtre ----------
    static Button BoutonFenetre(string nom, string trait)
    {
        var bouton = new Button
        {
            Classes = { "fenetre" },
            Content = new Path
            {
                Data = Geometry.Parse(trait),
                Stroke = Encre,
                StrokeThickness = 2.4,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round,
                Width = 14,
                Height = 14,
            },
        };

        AutomationProperties.SetName(bouton, nom);
        return bouton;
    }

    void DeplacerParLeFond(object? emetteur, PointerPressedEventArgs evenement)
    {
        if (!evenement.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (evenement.ClickCount == 2)
        {
            BasculerAgrandissement();
            return;
        }

        BeginMoveDrag(evenement);
    }

    void BasculerAgrandissement()
    {
        if (WindowState == WindowState.Maximized)
        {
            WindowState = WindowState.Normal;
        }
        else
        {
            WindowState = WindowState.Maximized;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs changement)
    {
        base.OnPropertyChanged(changement);

        if (changement.Property == WindowStateProperty)
        {
            AdapterAgrandissement();
        }
    }

    /// <summary>Agrandie, la fenêtre perd ses coins ronds et son bouton propose de la restaurer.</summary>
    void AdapterAgrandissement()
    {
        string nom;
        string trait;
        double arrondi;

        if (WindowState == WindowState.Maximized)
        {
            nom = "Restaurer";
            trait = TraitRestaurer;
            arrondi = 0;
        }
        else
        {
            nom = "Agrandir";
            trait = TraitAgrandir;
            arrondi = ArrondiFenetre;
        }

        _cadre.CornerRadius = new(arrondi);
        AutomationProperties.SetName(_agrandir, nom);

        if (_agrandir.Content is Path dessin)
        {
            dessin.Data = Geometry.Parse(trait);
        }
    }

    protected virtual string MessageErreur(Exception erreur)
    {
        if (erreur is InvalidOperationException)
        {
            return erreur.Message;
        }

        return $"{erreur.Message} ({erreur.GetType().Name})";
    }

    protected Control Interrupteur(string texte, bool valeur, Action<bool> definir)
    {
        var interrupteur = new ToggleSwitch
        {
            IsChecked = valeur,
            OnContent = null,
            OffContent = null,
            VerticalAlignment = VerticalAlignment.Center,
        };

        AutomationProperties.SetName(interrupteur, texte);

        interrupteur.IsCheckedChanged += (_, _) =>
        {
            definir(interrupteur.IsChecked == true);
            Actualiser();
        };

        var libelle = Texte(texte, 16);
        libelle.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(interrupteur, Dock.Right);
        return new DockPanel { Children = { interrupteur, libelle } };
    }

    /// <summary>Chemin d'un dossier, à saisir ou à désigner avec « Parcourir », vérifié à chaque changement.</summary>
    /// <param name="completer">Retouche facultative du dossier désigné avec « Parcourir ».</param>
    protected Control ChampDossier(
        string libelle,
        string valeur,
        Action<string> definir,
        Func<string?> probleme,
        string correct,
        Func<string, string>? completer = null
    )
    {
        var (ligne, afficher) = Verifier();

        void Update()
        {
            afficher(probleme(), correct);
            Actualiser();
        }

        var saisie = Saisie(libelle, valeur, valeurCourante =>
        {
            definir(valeurCourante.Trim().Trim('"'));
            Update();
        });

        var parcourir = new Button { Content = "Parcourir", Margin = new(12, 0, 0, 0) };
        AutomationProperties.SetName(parcourir, "Parcourir : " + libelle);

        parcourir.Click += async (_, _) =>
        {
            var choisis = await StorageProvider.OpenFolderPickerAsync(new() { Title = libelle });

            if (choisis.Count > 0 && choisis[0].TryGetLocalPath() is { } chemin)
            {
                if (completer is not null)
                {
                    chemin = completer(chemin);
                }

                saisie.Text = chemin;
            }
        };

        DockPanel.SetDock(parcourir, Dock.Right);
        Update();
        return Colonne(8, Texte(libelle, 15, Attenue, true), new DockPanel { Children = { parcourir, saisie } }, ligne);
    }

    // ---------- parcours ----------
    void AfficherRail()
    {
        _rail.Children.Clear();

        for (var i = 0; i < _etapes.Count; i++)
        {
            bool passee = i < _position || _termine;

            bool maintenant =
                i == _position && !_termine
                || _termine && i == _etapes.Count - 1;

            IBrush fond;

            if (maintenant)
            {
                fond = Accent;
            }
            else if (passee)
            {
                fond = Hex("#3386e5b4");
            }
            else
            {
                fond = Hex("#1FFFF6EE");
            }

            Control repere;

            if (passee && !maintenant)
            {
                repere = Repere(Coche, 17, Correct);
            }
            else
            {
                repere = new TextBlock
                {
                    Text = (i + 1).ToString(),
                    FontFamily = Titrage,
                    FontSize = 18,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = maintenant ? Sombre : Attenue,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };
            }

            var point = new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new(20),
                Background = fond,
                VerticalAlignment = VerticalAlignment.Top,
                Child = repere,
            };

            Border? ligne;

            if (i == _etapes.Count - 1)
            {
                ligne = null;
            }
            else
            {
                ligne = new Border
                {
                    Width = 3,
                    CornerRadius = new(2),
                    Background = i < _position || _termine ? Hex("#8086e5b4") : Hex("#26FFF6EE"),
                    Margin = new(0, 46, 0, 6),
                    HorizontalAlignment = HorizontalAlignment.Center,
                };
            }

            IBrush encre;

            if (maintenant)
            {
                encre = Encre;
            }
            else if (passee)
            {
                encre = Encre;
            }
            else
            {
                encre = Attenue;
            }

            var nom = Texte(_etapes[i].Name, 17, encre, true);

            var texte = Colonne(1, nom, Texte(_etapes[i].Hint, 14, Attenue));
            texte.Margin = new(16, maintenant ? 0 : 1, 0, 0);
            texte.Opacity = maintenant || passee ? 1 : .75;
            var repereCourant = new Panel { Width = 40, Children = { point } };

            if (ligne is not null)
            {
                repereCourant.Children.Add(ligne);
            }

            DockPanel.SetDock(repereCourant, Dock.Left);

            double hauteur;

            if (i == _etapes.Count - 1)
            {
                hauteur = 48;
            }
            else if (_etapes.Count > 8)
            {
                hauteur = 64;
            }
            else if (_etapes.Count > 6)
            {
                hauteur = 76;
            }
            else
            {
                hauteur = 88;
            }

            _rail.Children.Add(new DockPanel { Height = hauteur, Children = { repereCourant, texte } });
        }
    }

    public void Go(int i)
    {
        _page.IsTransitionReversed = i < _position;
        _position = i;
        _avis.Text = "";
        AfficherRail();
        _page.Content = _etapes[i].Build();
        Actualiser();
    }

    protected void Actualiser()
    {
        var nom = _etapes[_position].Name;

        _retour.IsVisible =
            _position > 0
            && !_occupe
            && !_termine;

        _suivant.IsVisible = !_occupe;

        if (_termine)
        {
            _suivant.Content = LibelleFin;
        }
        else if (nom == NomInstallation)
        {
            _suivant.Content = LibelleInstaller;
        }
        else if (_position == 0)
        {
            _suivant.Content = "Commencer";
        }
        else
        {
            _suivant.Content = "Continuer";
        }

        _suivant.IsEnabled = !_controleEnCours && _etapes[_position].Ready();
        _retour.IsEnabled = !_controleEnCours;
    }

    async void EtapeSuivante()
    {
        if (_termine)
        {
            Terminer();
            return;
        }

        if (
            _controleEnCours
            || _occupe
            || !_etapes[_position].Ready()
        )
        {
            return;
        }

        if (_etapes[_position].Leave is { } quitter)
        {
            // Pendant la vérification, ni saisie ni second clic : une étape ne peut pas être sautée.
            _controleEnCours = true;
            _page.IsEnabled = false;
            Actualiser();
            _suivant.Content = "Vérification…";
            string? probleme;

            try
            {
                probleme = await quitter();
            }
            finally
            {
                _controleEnCours = false;
                _page.IsEnabled = true;
                Actualiser();
            }

            _avis.Text = probleme ?? "";

            if (probleme is not null)
            {
                return;
            }
        }

        if (_etapes[_position].Name != NomInstallation)
        {
            Go(_position + 1);
            return;
        }

        // Dernier filet : rien ne s'installe avec une étape incomplète.
        var manquants = _etapes.FindIndex(0, _position, etape => !etape.Ready());

        if (manquants >= 0)
        {
            Go(manquants);
        }
        else
        {
            await InstallerAsync();
        }
    }

    // ---------- installation ----------
    /// <summary>Montre les étapes de l'installation pendant qu'elle se fait, puis la dernière page ou l'erreur.</summary>
    protected async Task ExecuterAsync(string titre, string duree, string[] travaux, Func<IProgress<int>, Task> installer)
    {
        _occupe = true;
        var rangees = Colonne(0);

        void Afficher(int etape, bool echec = false)
        {
            rangees.Children.Clear();

            for (var i = 0; i < travaux.Length; i++)
            {
                Control repere;

                if (i < etape)
                {
                    repere = Repere(Coche, 17, Correct);
                }
                else if (i > etape)
                {
                    repere = new Ellipse
                    {
                        Width = 9,
                        Height = 9,
                        Fill = Hex("#4DFFF6EE"),
                    };
                }
                else if (echec)
                {
                    repere = Repere("M7 7 17 17M17 7 7 17", 14, Erreur);
                }
                else
                {
                    repere = new AnneauAttente { Width = 24, Height = 24 };
                }

                repere.HorizontalAlignment = HorizontalAlignment.Center;
                repere.VerticalAlignment = VerticalAlignment.Center;
                var boite = new Panel { Width = 40, Children = { repere } };
                var texte = Texte(travaux[i], 18, i > etape ? Attenue : Encre, i == etape);
                texte.VerticalAlignment = VerticalAlignment.Center;
                texte.Margin = new(12, 0, 0, 0);
                DockPanel.SetDock(boite, Dock.Left);
                rangees.Children.Add(new DockPanel { Height = 54, Children = { boite, texte } });
            }
        }

        var position = 0;

        var progression = new Progress<int>(etape =>
        {
            if (_occupe)
            {
                Afficher(position = etape);
            }
        });

        Afficher(0);
        _page.IsTransitionReversed = false;

        _page.Content = Page(titre, duree, Carte(rangees));

        Actualiser();

        try
        {
            await installer(progression);
            _occupe = false;
            _termine = true;
            Go(_position + 1);
        }
        catch (Exception erreur)
        {
            _occupe = false;
            Afficher(position, true);

            rangees.Children.Add(
                new Border
                {
                    Margin = new(0, 14, 0, 0),
                    Padding = new(20, 16),
                    CornerRadius = new(18),
                    Background = Hex("#38FF9C8A"),
                    Child = new SelectableTextBlock
                    {
                        Text = MessageErreur(erreur),
                        FontSize = 16,
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = Encre,
                    },
                }
            );

            Actualiser();
            _suivant.Content = "Réessayer";
        }
    }
}
