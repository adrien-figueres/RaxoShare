using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using RaxoShare.Commun;
using RaxoShare.Network.Client;
using Path = Avalonia.Controls.Shapes.Path;

namespace RaxoShare.Setup;

/// <summary>Fenêtre d'installation : le parcours descend à gauche, l'étape en cours est à droite.</summary>
sealed partial class FenetreAssistant : Window
{
    sealed record Step(
        string Name,
        string Hint,
        Func<Control> Build,
        Func<bool> Ready,
        Func<Task<string?>>? Leave = null
    );

    static readonly IBrush Encre = Hex("#fff8f1");
    static readonly IBrush Attenue = Hex("#dcc6d0");
    static readonly IBrush Accent = Hex("#ff7d55");
    static readonly IBrush Soleil = Hex("#ffc861");
    static readonly IBrush Correct = Hex("#86e5b4");
    static readonly IBrush Erreur = Hex("#ff9c8a");
    static readonly IBrush Panneau = Hex("#17FFF6EE");
    static readonly IBrush Sombre = Hex("#2b0d04");

    static readonly FontFamily Titrage = new("avares://RaxoShare-Serveur-Setup/Assets#Fredoka");
    static readonly FontFamily Corps = new("avares://RaxoShare-Serveur-Setup/Assets#Nunito");

    const string Coche = "M5 12.6 10 17.4 19 7.4";

    static IBrush Hex(string couleur) => new SolidColorBrush(Color.Parse(couleur)).ToImmutable();

    readonly ChoixInstallation _choix;
    readonly Installateur _installateur;
    readonly List<Step> _etapes;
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

    int _position;

    bool _occupe;
    bool _termine;
    bool _controleEnCours;

    public FenetreAssistant(ChoixInstallation choix)
    {
        _choix = choix;
        _installateur = new(choix);
        Title = "Installation du serveur RaxoShare";
        Width = 1060;
        Height = 720;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = Corps;
        FontWeight = FontWeight.Medium;
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        _etapes = [new("Bienvenue", "Avant de commencer", Accueil, () => Installateur.WindowsProblem is null)];

        if (!_choix.Installed)
        {
            _etapes.Add(
                new("Bibliothèque", "Vos jeux et émulateurs", Bibliotheque, () =>
                    Installateur.LaunchBoxProblem(_choix.LaunchBox) is null
                    && Installateur.EmulatorsProblem(_choix.Emulators) is null
                )
            );

            _etapes.Add(
                new("Sauvegardes", "Protéger vos données", Backup, () => Installateur.BackupsProblem(_choix) is null)
            );
        }

        _etapes.Add(
            new("Réseau", "Le port du serveur", Reseau, () =>
                _choix.Port is > 0 and < 65536 && Installateur.PortFree(_choix.Port)
            )
        );

        _etapes.Add(new("Accès", "Réseau local ou domaine", EtapeDomaine, DomainePret, VerifierDomaineAsync));
        _etapes.Add(new("Sécurité", "Certificat et chiffrement", EtapeSecurite, SecuritePrete));

        if (!_choix.HasAdmin)
        {
            _etapes.Add(new("Administrateur", "Votre compte, obligatoire", Administration, AdministrateurPret));
        }

        _etapes.Add(new("Installation", "Vérifier et installer", Resume, () => true));
        _etapes.Add(new("Terminé", "Ouvrir le backoffice", PageTerminee, () => true));

        // Colonne de gauche : logo et parcours
        var logo = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 13,
            Margin = new(0, 0, 0, 34),
            Children =
            {
                new Path
                {
                    Data = Geometry.Parse(
                        "M18 50V14h16a12 12 0 0 1 4 23l9 13H36l-8-12v12zM36 26a4 4 0 1 0-8 0 4 4 0 1 0 8 0z"
                    ),
                    Fill = Accent,
                    Stroke = Accent,
                    StrokeThickness = 1.6,
                    StrokeJoin = PenLineJoin.Round,
                    Width = 30,
                    Height = 38,
                    Stretch = Stretch.Uniform,
                },
                new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children = { TitrePrincipal("RaxoShare", 25), Texte("Installation du serveur", 14, Attenue) },
                },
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

        var fermer = new Button
        {
            Classes = { "fermer" },
            Content = new Path
            {
                Data = Geometry.Parse("M1 1 13 13M13 1 1 13"),
                Stroke = Encre,
                StrokeThickness = 2.4,
                StrokeLineCap = PenLineCap.Round,
                Width = 14,
                Height = 14,
            },
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new(18),
        };

        AutomationProperties.SetName(fermer, "Fermer");
        fermer.Click += (_, _) => Close();
        DockPanel.SetDock(pied, Dock.Bottom);
        DockPanel.SetDock(gauche, Dock.Left);
        var droite = new DockPanel { Children = { pied, _page } };
        var corps = new DockPanel { Children = { gauche, droite } };

        // La fenêtre n'a pas de barre de titre : on la déplace par son fond.
        var poignee = new Border { Background = Brushes.Transparent };

        poignee.PointerPressed += (_, evenement) =>
        {
            if (evenement.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                BeginMoveDrag(evenement);
            }
        };

        gauche.PointerPressed += (_, evenement) =>
        {
            if (evenement.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                BeginMoveDrag(evenement);
            }
        };

        Content = new Border
        {
            CornerRadius = new(30),
            ClipToBounds = true,
            Child = new Panel { Children = { Lueurs(), poignee, corps, fermer } },
        };

        Closing += (_, evenement) =>
        {
            if (_occupe)
            {
                evenement.Cancel = true;
            }
        }; // interrompre une installation la laisserait à moitié faite

        _page.PageTransition = _diapositive;
        Go(0);
    }

    // ---------- éléments ----------
    static TextBlock Texte(string texte, double taille = 16, IBrush? couleur = null, bool gras = false) =>
        new()
        {
            Text = texte,
            FontSize = taille,
            Foreground = couleur ?? Encre,
            TextWrapping = TextWrapping.Wrap,
            FontWeight = gras ? FontWeight.Bold : FontWeight.Medium,
        };

    static TextBlock TitrePrincipal(string texte, double taille) =>
        new()
        {
            Text = texte,
            FontSize = taille,
            Foreground = Encre,
            FontFamily = Titrage,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        };

    static StackPanel Colonne(double ecart, params Control?[] elements)
    {
        var panneau = new StackPanel { Spacing = ecart };

        foreach (var element in elements)
        {
            if (element is not null)
            {
                panneau.Children.Add(element);
            }
        }

        return panneau;
    }

    static Path Repere(string donnees, double taille, IBrush couleur) =>
        new()
        {
            Data = Geometry.Parse(donnees),
            Stroke = couleur,
            StrokeThickness = 2.6,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Width = taille,
            Height = taille,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

    static Border Carte(Control enfant) =>
        new()
        {
            Child = enfant,
            Background = Panneau,
            CornerRadius = new(24),
            Padding = new(26, 22),
        };

    static Panel Lueurs()
    {
        static Border Lumiere(string couleur, double taille, Thickness marge) =>
            new()
            {
                Width = taille,
                Height = taille,
                Margin = marge,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new RadialGradientBrush
                {
                    GradientStops = { new(Color.Parse("#B0" + couleur), 0), new(Color.Parse("#00" + couleur), 1) },
                },
            };

        return new Panel
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new(0, 0, RelativeUnit.Relative),
                EndPoint = new(1, 1, RelativeUnit.Relative),
                GradientStops = { new(Color.Parse("#54304a"), 0), new(Color.Parse("#2a1a26"), 1) },
            },
            Children =
            {
                Lumiere("9c3f63", 900, new(-380, -480, 0, 0)),
                Lumiere("a5482f", 800, new(620, 180, 0, 0)),
                Lumiere("5a3f96", 720, new(140, 380, 0, 0)),
            },
        };
    }

    static Control Page(string titre, string introduction, params Control?[] elements)
    {
        var corps = Colonne(
            22,
            [Colonne(10, TitrePrincipal(titre, 42), Texte(introduction, 17, Attenue)), .. elements]
        );

        return new ScrollViewer { Content = corps, Padding = new(56, 54, 56, 20) };
    }

    static TextBox Saisie(string nom, string valeur, Action<string> definir, bool secret = false)
    {
        var saisie = new TextBox { Text = valeur, PasswordChar = secret ? '•' : default };
        AutomationProperties.SetName(saisie, nom);
        saisie.TextChanged += (_, _) => definir(saisie.Text ?? "");
        return saisie;
    }

    static Control Champ(string libelle, Control saisie) => Colonne(8, Texte(libelle, 15, Attenue, true), saisie);

    /// <summary>Ligne « vérifié / à corriger » sous un champ.</summary>
    static (Control Line, Action<string?, string> Set) Verifier()
    {
        var texte = Texte("", 15, null, true);

        void Definir(string? probleme, string correct)
        {
            texte.Text = probleme ?? correct;
            texte.Foreground = probleme is null ? Correct : Erreur;
        }

        return (texte, Set: Definir);
    }

    Control ChampDossier(string libelle, string valeur, Action<string> definir, Func<string?> probleme, string correct)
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
                saisie.Text = chemin;
            }
        };

        DockPanel.SetDock(parcourir, Dock.Right);
        Update();
        return Colonne(8, Texte(libelle, 15, Attenue, true), new DockPanel { Children = { parcourir, saisie } }, ligne);
    }

    Control Interrupteur(string texte, bool valeur, Action<bool> definir)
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

    void Actualiser()
    {
        if (_etapes is null)
        {
            return;
        }

        var nom = _etapes[_position].Name;

        _retour.IsVisible =
            _position > 0
            && !_occupe
            && !_termine;

        _suivant.IsVisible = !_occupe;

        if (_termine)
        {
            _suivant.Content = "Ouvrir le backoffice";
        }
        else if (nom == "Installation")
        {
            if (_choix.Installed)
            {
                _suivant.Content = "Mettre à jour";
            }
            else
            {
                _suivant.Content = "Installer";
            }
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
            Ouvrir();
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

        if (_etapes[_position].Name != "Installation")
        {
            Go(_position + 1);
            return;
        }

        // Dernier filet : rien ne s'installe sans administrateur ni avec une étape incomplète.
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

    // ---------- étapes ----------
    Control Accueil()
    {
        static Control Rangee(string icone, string titre, string texte) =>
            new DockPanel
            {
                Children =
                {
                    AlignerAGauche(
                        new Border
                        {
                            Width = 50,
                            Height = 50,
                            CornerRadius = new(17),
                            Background = Hex("#33000000"),
                            Child = Repere(icone, 23, Soleil),
                            Margin = new(0, 0, 18, 0),
                        }
                    ),
                    Colonne(2, Texte(titre, 17, null, true), Texte(texte, 15, Attenue)),
                },
            };

        static Control AlignerAGauche(Control controle)
        {
            DockPanel.SetDock(controle, Dock.Left);
            controle.VerticalAlignment = VerticalAlignment.Top;
            return controle;
        }

        if (Installateur.WindowsProblem is { } probleme)
        {
            return Page("Ce PC ne convient pas", probleme);
        }

        if (_choix.Installed)
        {
            return Page(
                "Mettre à jour le serveur",
                "Un serveur RaxoShare est déjà installé sur ce PC. Vos comptes, vos réglages et vos sauvegardes sont conservés.",
                Carte(
                    Texte(
                        "Le serveur s'arrête quelques instants pendant la mise à jour. Les téléchargements en cours reprendront ensuite d'eux-mêmes.",
                        16
                    )
                )
            );
        }

        return Page(
            "Installons votre serveur",
            "Quelques réponses suffisent. Vous pourrez tout changer ensuite dans le backoffice.",
            Carte(
                Colonne(
                    22,
                    Rangee(
                        "M4 4.6h16v6H4zM4 13.4h16v6H4zM7.4 7.6h.1M7.4 16.4h.1",
                        "Un service Windows",
                        "Il démarre avec le PC, même sans session ouverte."
                    ),
                    Rangee(
                        "M3.4 7.4A1.8 1.8 0 0 1 5.2 5.6h4.2l2 2.4h7.4a1.8 1.8 0 0 1 1.8 1.8v7.4a1.8 1.8 0 0 1-1.8 1.8H5.2a1.8 1.8 0 0 1-1.8-1.8z",
                        "Votre bibliothèque, sans la modifier",
                        "Les dossiers de LaunchBox et des émulateurs sont seulement lus."
                    ),
                    Rangee(
                        "M12 2.8 19.6 5.6v5.6c0 4.8-3.2 8.2-7.6 10-4.4-1.8-7.6-5.2-7.6-10V5.6zM8.6 11.8l2.4 2.4 4.4-4.6",
                        "Un compte administrateur",
                        "C'est vous : il ouvre le backoffice et gère tout le serveur."
                    )
                )
            )
        );
    }

    Control Bibliotheque() =>
        Page(
            "Où sont vos jeux ?",
            "Le serveur lit ces deux dossiers pour proposer vos jeux aux autres machines.",
            ChampDossier(
                "Dossier de LaunchBox",
                _choix.LaunchBox,
                valeur => _choix.LaunchBox = valeur,
                () => Installateur.LaunchBoxProblem(_choix.LaunchBox),
                "Bibliothèque LaunchBox trouvée"
            ),
            ChampDossier(
                "Dossier des émulateurs et des jeux",
                _choix.Emulators,
                valeur => _choix.Emulators = valeur,
                () => Installateur.EmulatorsProblem(_choix.Emulators),
                "Dossier trouvé"
            ),
            Texte(
                "Images, vidéos, notices et captures : leurs emplacements se règlent ensuite dans le backoffice.",
                15,
                Attenue
            )
        );

    Control Backup() =>
        Page(
            "Vos sauvegardes",
            "Comptes, profils, forums, messages et captures sont copiés dans ce dossier. Un autre disque que celui du serveur est préférable.",
            ChampDossier(
                "Dossier des sauvegardes",
                _choix.Backups,
                valeur => _choix.Backups = valeur,
                () => Installateur.BackupsProblem(_choix),
                "Ce dossier convient. Il sera créé s'il n'existe pas."
            ),
            Carte(
                Colonne(
                    8,
                    Interrupteur("Sauvegarder tous les jours à 4 h", _choix.AutoBackup, valeur =>
                        _choix.AutoBackup = valeur
                    ),
                    Texte(
                        "Les sept dernières sauvegardes sont gardées. Le backoffice permet aussi de copier la bibliothèque.",
                        15,
                        Attenue
                    )
                )
            )
        );

    Control Reseau()
    {
        var (ligne, afficher) = Verifier();

        void Update()
        {
            string? probleme;

            if (_choix.Port is < 1 or > 65535)
            {
                probleme = "Entrez un nombre entre 1 et 65535.";
            }
            else if (Installateur.PortFree(_choix.Port))
            {
                probleme = null;
            }
            else
            {
                probleme = "Ce port est déjà utilisé par un autre programme.";
            }

            afficher(probleme, "Ce port est disponible");

            Actualiser();
        }

        var port = Saisie("Port", _choix.Port.ToString(), valeur =>
        {
            _choix.Port = int.TryParse(valeur, out var portCourant) ? portCourant : 0;
            Update();
        });

        port.Width = 150;
        port.MaxLength = 5;
        port.HorizontalAlignment = HorizontalAlignment.Left;
        Update();

        return Page(
            "Le réseau",
            "Vos appareils joindront ce PC par ce port. 8443 convient, sauf s'il est déjà pris.",
            Colonne(8, Champ("Port", port), ligne),
            Texte(
                "Le pare-feu de Windows est ouvert pour les réseaux privés seulement, jamais sur un Wi-Fi public.",
                15,
                Attenue
            )
        );
    }

    bool AdministrateurPret() =>
        _choix.User.Trim().Length is > 0 and <= 30
        && _choix.Password.Length >= 10
        && _choix.Password == _choix.Confirm;

    Control Administration()
    {
        var regles = new (Func<bool> Done, string Text)[]
        {
            (() => _choix.User.Trim().Length is > 0 and <= 30, "Un identifiant (30 caractères au plus)"),
            (() => _choix.Password.Length >= 10, "10 caractères au moins"),
            (
                () => _choix.Password != "" && _choix.Password == _choix.Confirm,
                "Les deux mots de passe sont identiques"
            ),
        };

        var liste = Colonne(9);

        void Update()
        {
            liste.Children.Clear();

            foreach (var regle in regles)
            {
                var correct = regle.Done();
                var texte = Texte(regle.Text, 15, correct ? Correct : Attenue, true);

                Control repere;

                if (correct)
                {
                    repere = Repere(Coche, 14, Correct);
                }
                else
                {
                    repere = new Ellipse
                    {
                        Width = 8,
                        Height = 8,
                        Margin = new(3, 0),
                        Fill = Hex("#66FFF6EE"),
                        VerticalAlignment = VerticalAlignment.Center,
                    };
                }

                liste.Children.Add(
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 11,
                        Children = { repere, texte },
                    }
                );
            }

            Actualiser();
        }

        var utilisateur = Saisie("Identifiant", _choix.User, valeur =>
        {
            _choix.User = valeur;
            Update();
        });

        Control motDePasse = Champ(
            "Mot de passe",
            Saisie(
                "Mot de passe",
                _choix.Password,
                valeur =>
                {
                    _choix.Password = valeur;
                    Update();
                },
                true
            )
        );

        Control confirmer = Champ(
            "Confirmez",
            Saisie(
                "Confirmez le mot de passe",
                _choix.Confirm,
                valeur =>
                {
                    _choix.Confirm = valeur;
                    Update();
                },
                true
            )
        );

        Grid.SetColumn(confirmer, 1);
        Update();

        // Après l'affichage : pendant la construction, le champ serait perdu pour les lecteurs d'écran.
        utilisateur.AttachedToVisualTree += (_, _) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(
                () => utilisateur.Focus(),
                Avalonia.Threading.DispatcherPriority.Background
            );

        return Page(
            "Votre compte administrateur",
            "Il ouvre le backoffice : emplacements, comptes, forums, sauvegardes. Il sert aussi à vous connecter au launcher.",
            Champ("Identifiant", utilisateur),
            new Grid
            {
                ColumnDefinitions = new("*,*"),
                ColumnSpacing = 18,
                Children = { motDePasse, confirmer },
            },
            liste
        );
    }

    Control Resume()
    {
        static Control Rangee(string libelle, string valeur)
        {
            var nom = Texte(libelle, 16, Attenue);
            nom.Width = 150;
            DockPanel.SetDock(nom, Dock.Left);
            return new DockPanel { Children = { nom, Texte(valeur, 16, null, true) } };
        }

        var rangees = Colonne(15);

        if (!_choix.Installed)
        {
            rangees.Children.AddRange([
                Rangee("LaunchBox", _choix.LaunchBox),
                Rangee("Émulateurs", _choix.Emulators),
                Rangee("Sauvegardes", _choix.Backups + (_choix.AutoBackup ? ", chaque nuit" : ", à la demande")),
            ]);
        }

        rangees.Children.Add(Rangee("Port", _choix.Port + (_choix.Tls12 ? ", Windows 10 accepté" : "")));

        string acces;

        if (_choix.UseDomain)
        {
            acces = $"{_choix.CleanDomain} ({FournisseurDns.Info(_choix.Provider)!.Name})";
        }
        else
        {
            acces = "Réseau local seulement";
        }

        rangees.Children.Add(Rangee("Accès", acces));

        if (_choix.UseDomain)
        {
            string certificat;

            if (_choix.Certificate)
            {
                certificat = "Let's Encrypt, renouvelé tout seul";
            }
            else
            {
                certificat = "Celui du serveur, à vérifier par empreinte";
            }

            rangees.Children.Add(Rangee("Certificat", certificat));
        }

        rangees.Children.Add(
            Rangee(
                "Chiffrement",
                "TLS 1.3" + (_choix.Tls12 ? " et 1.2" : "") + (_choix.EncryptBackups ? ", sauvegardes en AES-256" : "")
            )
        );

        rangees.Children.Add(
            Rangee("Administrateur", _choix.HasAdmin ? "Compte existant conservé" : _choix.User.Trim())
        );

        return Page(
            _choix.Installed ? "Prêt à mettre à jour" : "Tout est prêt",
            "Vérifiez vos choix. « Retour » permet de les corriger.",
            Carte(rangees)
        );
    }

    async Task InstallerAsync()
    {
        _occupe = true;
        var rangees = Colonne(0);

        void Afficher(int etape, bool echec = false)
        {
            rangees.Children.Clear();

            for (var i = 0; i < _installateur.Stages.Length; i++)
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
                var texte = Texte(_installateur.Stages[i], 18, i > etape ? Attenue : Encre, i == etape);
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

        string duree;

        if (_choix is { UseDomain: true, Certificate: true })
        {
            duree = "Cela prend deux à cinq minutes, le temps d'obtenir le certificat. Gardez cette fenêtre ouverte.";
        }
        else
        {
            duree = "Cela prend une ou deux minutes. Gardez cette fenêtre ouverte.";
        }

        _page.Content = Page(
            _choix.Installed ? "Mise à jour en cours" : "Installation en cours",
            duree,
            Carte(rangees)
        );

        Actualiser();

        try
        {
            await _installateur.RunAsync(progression);
            _choix.Password = "";
            _choix.Confirm = "";
            _choix.BackupPassword = "";
            _choix.BackupConfirm = "";
            _choix.Keys.Clear();
            _occupe = false;
            _termine = true;
            Go(_position + 1);
        }
        catch (Exception erreur)
        {
            _occupe = false;
            Afficher(position, true);
            string message;

            if (erreur is ErreurServeurException or InvalidOperationException)
            {
                message = erreur.Message;
            }
            else
            {
                message = $"{erreur.Message} ({erreur.GetType().Name})";
            }

            rangees.Children.Add(
                new Border
                {
                    Margin = new(0, 14, 0, 0),
                    Padding = new(20, 16),
                    CornerRadius = new(18),
                    Background = Hex("#38FF9C8A"),
                    Child = new SelectableTextBlock
                    {
                        Text = message,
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

    string Adresse => $"https://localhost:{_choix.Port}/admin.html";

    void Ouvrir()
    {
        Parcourir(Adresse);
        Close();
    }

    Control PageTerminee()
    {
        var noms = (_choix.UseDomain ? new[] { _choix.CleanDomain! } : [])
            .Concat(AdressesLocales())
            .Append(Environment.MachineName);

        var copie = new Button
        {
            Content = "Copier",
            VerticalAlignment = VerticalAlignment.Top,
            MinHeight = 40,
            Padding = new(18, 4),
            FontSize = 14,
        };

        copie.Click += async (_, _) =>
        {
            if (Clipboard is { } tableau)
            {
                await tableau.SetTextAsync(_installateur.Fingerprint);
                copie.Content = "Copié";
            }
        };

        DockPanel.SetDock(copie, Dock.Right);

        Control? avertissement;

        if (_installateur.Warning is { } mot)
        {
            avertissement = new Border
            {
                Padding = new(22, 18),
                CornerRadius = new(20),
                Background = Hex("#33FFC861"),
                Child = Texte(mot, 16),
            };
        }
        else
        {
            avertissement = null;
        }

        string titreEmpreinte;

        if (_choix.UseDomain)
        {
            titreEmpreinte = "Empreinte, à comparer si vous n'utilisez pas le nom de domaine";
        }
        else
        {
            titreEmpreinte = "Empreinte, à comparer lors de la première connexion";
        }

        return Page(
            "Votre serveur est prêt",
            "Le service tourne et démarrera avec Windows. Le raccourci « Serveur RaxoShare » du menu Démarrer redonne ces informations.",
            avertissement,
            RouterCard(),
            Carte(
                Colonne(
                    6,
                    Texte("Adresse à entrer dans le launcher", 15, Attenue, true),
                    new SelectableTextBlock
                    {
                        Text = string.Join(
                            "\n",
                            noms.Select(nom => _choix.Port == 8443 ? nom : $"{nom}:{_choix.Port}")
                        ),
                        FontSize = 20,
                        FontFamily = Titrage,
                        Foreground = Encre,
                    }
                )
            ),
            Carte(
                Colonne(
                    8,
                    new DockPanel { Children = { copie, Texte(titreEmpreinte, 15, Attenue, true) } },
                    new SelectableTextBlock
                    {
                        Text = _installateur.Fingerprint,
                        FontFamily = new("Consolas"),
                        FontSize = 14,
                        LineHeight = 21,
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = Encre,
                    }
                )
            ),
            Texte(
                "Le navigateur signalera un certificat inconnu : c'est celui que votre serveur vient de créer. Choisissez « Avancé » puis « Continuer ».",
                15,
                Attenue
            )
        );
    }
}
