using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

sealed class PageModifierProfil(Bureau bureau, Profil profil) : Page(bureau)
{
    sealed class Draft(VitrineProfil vitrine)
    {
        public string Kind = vitrine.Kind;
        public string Title = vitrine.Title;
        public string Text = vitrine.Text ?? "";
        public List<string> Items = [.. vitrine.Items];
    }

    readonly List<Draft> _vitrines = [.. profil.Showcases.Select(vitrine => new Draft(vitrine))];
    readonly StackPanel _liste = new() { Spacing = 20 };

    string _nom = profil.Name;
    string _presentation = profil.Bio;
    string _couleur = profil.Color;

    bool _visible = profil.Visible;
    bool _activite = profil.ShowActivity;

    public override string Section => "profile";

    protected override string Key() => "";

    static Control Champ(string libelle, Control controle) =>
        Ui.Column(9, Ui.Text(libelle, 15, Ui.Mut, true), controle);

    static TextBox Saisie(string valeur, int maximum, Action<string> definir, bool lignes = false)
    {
        var saisie = new TextBox
        {
            Text = valeur,
            MaxLength = maximum,
            MinHeight = lignes ? 110 : 50,
            AcceptsReturn = lignes,
            TextWrapping = lignes ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalContentAlignment = lignes ? VerticalAlignment.Top : VerticalAlignment.Center,
        };

        saisie.TextChanged += (_, _) => definir(saisie.Text ?? "");
        return saisie;
    }

    protected override Control Build()
    {
        var anneaux = new List<(string Color, Border Ring)>();

        void Marquer()
        {
            foreach (var (couleur, anneau) in anneaux)
            {
                anneau.BorderBrush = couleur == _couleur ? Ui.Ink : Brushes.Transparent;
            }
        }

        var couleurs = Ui.Row(
            6,
            [
                .. Palette.Colors.Select(couleur =>
                {
                    var anneau = new Border
                    {
                        BorderThickness = new(4),
                        CornerRadius = new(29),
                        Padding = new(4),
                        Child = new Border
                        {
                            Width = 42,
                            Height = 42,
                            CornerRadius = new(21),
                            Background = Ui.Hex(couleur),
                        },
                    };

                    anneaux.Add((couleur, anneau));

                    return (Control)
                        VisuelsJeu.Bare(
                            anneau,
                            () =>
                            {
                                _couleur = couleur;
                                Marquer();
                            },
                            "Couleur " + couleur
                        );
                }),
            ]
        );

        Marquer();

        Control Image(string libelle, bool banniere) =>
            Champ(libelle, Ui.Row(8, Ui.Button("Choisir une image", () => Choisir(banniere))));

        AfficherListe();

        var corps = Ui.Column(
            28,
            Ui.Title("Modifier mon profil", 50),
            Ui.Card(
                Ui.Column(
                    22,
                    Champ("Nom affiché", Saisie(_nom, 30, valeur => _nom = valeur)),
                    Champ("Présentation", Saisie(_presentation, 500, valeur => _presentation = valeur, true)),
                    Champ("Couleur", couleurs),
                    Ui.Row(30, Image("Photo", false), Image("Bannière", true))
                )
            ),
            Ui.Card(
                Ui.Column(
                    14,
                    Ui.Title("Confidentialité"),
                    Ui.Switch("Me montrer en ligne", _visible, valeur => _visible = valeur),
                    Ui.Switch("Montrer mes heures, mon historique et mes succès", _activite, valeur =>
                        _activite = valeur
                    )
                )
            ),
            Ui.Column(
                18,
                Ui.Title("Vitrines"),
                Ui.Text("Elles s'affichent en haut de votre profil, dans cet ordre.", 16, Ui.Mut),
                _liste,
                Ui.Wrap(
                    8,
                    [
                        BoutonAjouter("Jeux favoris", TypesVitrineProfil.Games),
                        BoutonAjouter("Captures", TypesVitrineProfil.Captures),
                        BoutonAjouter("Succès", TypesVitrineProfil.Achievements),
                        BoutonAjouter("Texte libre", TypesVitrineProfil.Text),
                    ]
                )
            ),
            Ui.Row(10, Ui.Button("Enregistrer", Enregistrer, true), Ui.Button("Annuler", Shell.Back))
        );

        corps.MinWidth = 700;
        corps.MaxWidth = 900;
        corps.HorizontalAlignment = HorizontalAlignment.Left;
        return corps;
    }

    Button BoutonAjouter(string texte, string genre) => Ui.Button("Ajouter : " + texte.ToLower(), () =>
        {
            if (_vitrines.Count >= 8)
            {
                S.Notify("Un profil peut avoir 8 vitrines au maximum.");
                return;
            }

            _vitrines.Add(new(new(genre, genre == TypesVitrineProfil.Text ? "" : texte, [])));
            AfficherListe();
        });

    void AfficherListe()
    {
        _liste.Children.Clear();

        foreach (var brouillon in _vitrines)
        {
            Control? boutonMonter;

            if (_vitrines[0] == brouillon)
            {
                boutonMonter = null;
            }
            else
            {
                boutonMonter = Ui.Button("Monter", () =>
                {
                    var i = _vitrines.IndexOf(brouillon);
                    _vitrines.RemoveAt(i);
                    _vitrines.Insert(i - 1, brouillon);
                    AfficherListe();
                });
            }

            var outils = Ui.Row(8, boutonMonter, Ui.Button("Retirer", () =>
                {
                    _vitrines.Remove(brouillon);
                    AfficherListe();
                }));

            _liste.Children.Add(
                Ui.Card(
                    Ui.Column(
                        20,
                        Champ("Titre", Saisie(brouillon.Title, 60, valeur => brouillon.Title = valeur)),
                        ListeDeChoix(brouillon),
                        outils
                    )
                )
            );
        }
    }

    Control ListeDeChoix(Draft brouillon)
    {
        if (brouillon.Kind == TypesVitrineProfil.Text)
        {
            return Champ("Texte", Saisie(brouillon.Text, 1000, valeur => brouillon.Text = valeur, true));
        }

        IEnumerable<(string Id, Control Face)> tous = brouillon.Kind switch
        {
            TypesVitrineProfil.Games => profil
                .Games
                .Select(jeuJoue => jeuJoue.GameId)
                .Concat(S.Games.InstalledGames().Select(jeu => jeu.Id))
                .Concat(brouillon.Items)
                .Distinct()
                .Select(S.Game)
                .OfType<InfosJeu>()
                .Select(jeu =>
                    (
                        jeu.Id,
                        (Control)
                            Ui.Column(
                                12,
                                new Panel
                                {
                                    Width = 104,
                                    Height = 108,
                                    Children =
                                    {
                                        new Boite3D(S, jeu, .56)
                                        {
                                            HorizontalAlignment = HorizontalAlignment.Center,
                                            VerticalAlignment = VerticalAlignment.Bottom,
                                        },
                                    },
                                },
                                new TextBlock
                                {
                                    Text = jeu.Title,
                                    Width = 104,
                                    FontSize = 14,
                                    FontWeight = FontWeight.SemiBold,
                                    Foreground = Ui.Ink,
                                    TextAlignment = TextAlignment.Center,
                                    TextTrimming = TextTrimming.CharacterEllipsis,
                                }
                            )
                    )
                ),
            TypesVitrineProfil.Captures => profil.Captures.Select(capture =>
                (
                    capture.Media,
                    (Control)
                        new Border
                        {
                            Width = 176,
                            Height = 99,
                            CornerRadius = Ui.R(12),
                            ClipToBounds = true,
                            Child = Ui.Picture(S.Media(capture.Media, 720)),
                        }
                )
            ),
            _ => profil
                .Achievements.Where(succes => succes.Unlocked is not null)
                .Select(succes => (succes.Id, (Control)Ui.Text(succes.Name, 14))),
        };

        var boutons = tous.Select(entree =>
            {
                var bouton = new ToggleButton
                {
                    Content = entree.Face,
                    IsChecked = brouillon.Items.Contains(entree.Id),
                    Padding = new(12),
                    CornerRadius = Ui.R(20),
                    Classes = { "choix" },
                };

                bouton.Click += (_, _) =>
                {
                    if (bouton.IsChecked != true)
                    {
                        brouillon.Items.Remove(entree.Id);
                    }
                    else if (brouillon.Items.Count < 8)
                    {
                        brouillon.Items.Add(entree.Id);
                    }
                    else
                    {
                        bouton.IsChecked = false;
                        S.Notify("8 éléments au maximum par vitrine.");
                    }
                };

                return (Control)bouton;
            })
            .ToList();

        if (boutons.Count > 0)
        {
            return Ui.Wrap(12, boutons);
        }

        return Ui.Text(
            brouillon.Kind switch
            {
                TypesVitrineProfil.Games => "Installez ou jouez à un jeu pour pouvoir le choisir ici.",
                TypesVitrineProfil.Captures => "Publiez une capture pour pouvoir la choisir ici.",
                _ => "Obtenez un succès pour pouvoir le choisir ici.",
            },
            14,
            Ui.Mut
        );
    }

    void Choisir(bool banniere) =>
        Shell.Run(async () =>
        {
            var fichiers = await TopLevel
                .GetTopLevel(this)!
                .StorageProvider.OpenFilePickerAsync(
                    new()
                    {
                        Title = "Choisir une image",
                        FileTypeFilter =
                        [
                            new FilePickerFileType("Images") { Patterns = ["*.jpg", "*.jpeg", "*.png", "*.bmp"] },
                        ],
                    }
                );

            if (fichiers.Count == 0 || fichiers[0].TryGetLocalPath() is not { } chemin)
            {
                return;
            }

            byte[] donnees;

            try
            {
                donnees = await Task.Run(() =>
                {
                    if (banniere)
                    {
                        return FonctionsWindows.PrepareImage(chemin, 1500, 400);
                    }

                    return FonctionsWindows.PrepareImage(chemin, 512, 512);
                });
            }
            catch (Exception)
            {
                throw new ArgumentException("Cette image est illisible.");
            }

            await S.Server.SetImageAsync(banniere, donnees);
            S.ProfileChanged();
            S.Notify(banniere ? "Bannière mise à jour." : "Photo mise à jour.");
        });

    void Enregistrer() =>
        Shell.Run(async () =>
        {
            await S.Server.EditProfileAsync(
                new(
                    _nom,
                    _presentation,
                    _couleur,
                    _visible,
                    _activite,
                    [
                        .. _vitrines.Select(brouillon => new VitrineProfil(
                            brouillon.Kind,
                            brouillon.Title,
                            brouillon.Items,
                            brouillon.Text
                        )),
                    ]
                )
            );

            S.ProfileChanged();
            Shell.Open("profile");
        });
}
