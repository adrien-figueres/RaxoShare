using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

sealed class PageProfil(Bureau bureau, string id) : Page(bureau)
{
    Profil? _profil;
    string? _erreur;
    int _version = -1;
    DateTime _suivant;
    public override string Section => id == S.Me?.Id ? "profile" : "community";

    protected override string Key() => $"{_profil?.GetHashCode()}|{_erreur}";

    protected override void Tick()
    {
        if (_version == S.ProfileVersion && DateTime.UtcNow < _suivant)
        {
            return;
        }

        _version = S.ProfileVersion;
        _suivant = DateTime.UtcNow.AddSeconds(20);
        Charger();
    }

    async void Charger()
    {
        try
        {
            var profil = await S.Server.ProfileAsync(id);

            // Les listes d'un record se comparent par référence : on compare le contenu.
            if (System.Text.Json.JsonSerializer.Serialize(profil) != System.Text.Json.JsonSerializer.Serialize(_profil))
            {
                _profil = profil;
            }

            _erreur = null;
        }
        catch (Exception erreur)
        {
            _erreur = _profil is null ? Bureau.Explain(erreur) : null;
        }

        Update();
    }

    protected override Control Build()
    {
        if (_profil is not { } profil)
        {
            return Ui.Text(_erreur ?? "Chargement du profil…", 15, Ui.Mut);
        }

        Ambiance.Rest();

        var banniere = new Border
        {
            Height = 310,
            CornerRadius = Ui.R(36),
            ClipToBounds = true,
            Background = Ui.Hex(profil.Color),
        };

        // Sans bannière, le jeu préféré sert de décor.
        if (profil.Banner is not null)
        {
            banniere.Child = Ui.Picture(S.Media(profil.Banner, 1500));
        }
        else if (
            profil
                .Games.Select(jeuJoue => S.Game(jeuJoue.GameId))
                .FirstOrDefault(jeu => jeu is not null && VisuelsJeu.IsWide(jeu)) is
            { } haut
        )
        {
            banniere.Child = VisuelsJeu.Backdrop(S, haut, 1280);
        }

        string activite;

        if (profil.Playing is { } titreJeu)
        {
            activite = $"Joue à {titreJeu}";
        }
        else if (profil.Online)
        {
            activite = "En ligne";
        }
        else
        {
            activite = "Hors ligne";
        }

        var nom = Ui.Column(
            4,
            Ui.Title(profil.Name, 44),
            Ui.Row(
                16,
                Ui.Badge(profil.Role, profil.Badge, 16),
                Ui.Text(activite, 16, profil.Online ? Ui.Ok : Ui.Mut, profil.Online)
            )
        );

        nom.VerticalAlignment = VerticalAlignment.Bottom;
        var entete = new DockPanel { Margin = new(40, -64, 40, 0) };

        if (profil.Mine)
        {
            var modification = Ui.Row(
                10,
                Ui.Button("Changer de thème", () => Shell.Go(new PageThemes(Shell))),
                Ui.Button("Modifier mon profil", () => Shell.Go(new PageModifierProfil(Shell, profil)))
            );

            modification.VerticalAlignment = VerticalAlignment.Bottom;
            DockPanel.SetDock(modification, Dock.Right);
            entete.Children.Add(modification);
        }
        else if (profil.CanModerate)
        {
            var moderer = Moderation(profil);
            moderer.VerticalAlignment = VerticalAlignment.Bottom;
            DockPanel.SetDock(moderer, Dock.Right);
            entete.Children.Add(moderer);
        }

        if (!profil.Mine && S.Me is { Guest: false, Messages: true })
        {
            var ecrire = Ui.Button("Envoyer un message", () => Shell.Go(new PageConversation(Shell, id)), true);
            ecrire.VerticalAlignment = VerticalAlignment.Bottom;
            ecrire.Margin = new(0, 0, 12, 0);
            DockPanel.SetDock(ecrire, Dock.Right);
            entete.Children.Add(ecrire);
        }

        entete.Children.Add(
            Ui.Row(
                26,
                new Border
                {
                    Child = Ui.Avatar(S, profil.Name, profil.Color, profil.Avatar, 126),
                    BorderBrush = Ui.Bg,
                    BorderThickness = new(7),
                    CornerRadius = new(70),
                },
                nom
            )
        );

        TextBlock? presentation;

        if (profil.Bio == "")
        {
            presentation = null;
        }
        else
        {
            presentation = new TextBlock
            {
                Text = profil.Bio,
                FontSize = 18,
                LineHeight = 30,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 760,
                HorizontalAlignment = HorizontalAlignment.Left,
                Foreground = Ui.Ink,
                Margin = new(40, 28, 40, 0),
            };
        }

        var corps = Ui.Column(Between, Ui.Column(0, banniere, entete, presentation));

        if (profil.SuspendedUntil is { } jusqua)
        {
            string suspension;

            if (jusqua == DateTimeOffset.MaxValue)
            {
                suspension = "Compte suspendu sans date de fin.";
            }
            else
            {
                suspension = $"Compte suspendu jusqu'au {jusqua.LocalDateTime:d MMMM à HH:mm}.";
            }

            corps.Children.Add(Ui.Text(suspension, 16, Ui.Bad, true));
        }

        if (profil.ActivityHidden)
        {
            corps.Children.Add(Ui.Text($"{profil.Name} garde son activité privée.", 15, Ui.Mut));
        }
        else
        {
            corps.Children.Add(
                new GrilleCartes(
                    250,
                    [
                        Statistique(profil.Seconds > 0 ? Ui.Time(profil.Seconds) : "0 h", "de jeu"),
                        Statistique(
                            profil.Games.Count.ToString(),
                            profil.Games.Count < 2 ? "jeu essayé" : "jeux essayés"
                        ),
                        Statistique(
                            $"{profil.Achievements.Count(succes => succes.Unlocked is not null)} sur {profil.Achievements.Count}",
                            "succès"
                        ),
                        Statistique(
                            profil.Captures.Count.ToString(),
                            profil.Captures.Count < 2 ? "capture" : "captures"
                        ),
                    ]
                )
            );
        }

        foreach (var vitrine in profil.Showcases)
        {
            Control? contenu = vitrine.Kind switch
            {
                TypesVitrineProfil.Text when vitrine.Text is { Length: > 0 } => Ui.Text(vitrine.Text, 17),
                TypesVitrineProfil.Games when vitrine.Items.Count > 0 => new Etagere(
                    vitrine
                        .Items.Select(identifiant =>
                        {
                            if (S.Game(identifiant) is { } jeu)
                            {
                                string detail;

                                if (profil.Games.FirstOrDefault(jeuJoue => jeuJoue.GameId == identifiant) is { } joue)
                                {
                                    detail = Ui.Time(joue.Seconds);
                                }
                                else
                                {
                                    detail = jeu.Platform;
                                }

                                return GameTile(jeu, detail);
                            }

                            return null;
                        })
                        .OfType<Control>(),
                    true
                ),
                TypesVitrineProfil.Captures when vitrine.Items.Count > 0 => Captures(
                    profil.Captures.Where(capture => vitrine.Items.Contains(capture.Media)),
                    360
                ),
                TypesVitrineProfil.Achievements when vitrine.Items.Count > 0 => Medailles(
                    profil.Achievements.Where(succes =>
                        succes.Unlocked is not null && vitrine.Items.Contains(succes.Id)
                    )
                ),
                _ => null,
            };

            if (contenu is not null)
            {
                corps.Children.Add(
                    Ui.Card(Ui.Column(18, vitrine.Title == "" ? null : Ui.Title(vitrine.Title), contenu), 34)
                );
            }
        }

        if (profil.Games.Count > 0)
        {
            corps.Children.Add(
                Shelf(
                    "Jeux les plus joués",
                    profil
                        .Games.Take(12)
                        .Select(jeuJoue =>
                        {
                            if (S.Game(jeuJoue.GameId) is { } jeu)
                            {
                                return GameTile(jeu, Ui.Time(jeuJoue.Seconds));
                            }

                            return new VignetteJeu(S, null, jeuJoue.Title, Ui.Time(jeuJoue.Seconds), Ui.Mut, null);
                        })
                )
            );
        }

        if (profil.History.Count > 0)
        {
            corps.Children.Add(Part("Historique", Journal(profil.History.Take(18))));
        }

        if (profil.Captures.Count > 0)
        {
            corps.Children.Add(Part("Captures", Captures(profil.Captures.Take(24), 320, profil.CanModerate)));
        }

        if (profil.Achievements.Count > 0)
        {
            corps.Children.Add(Part("Succès", Medailles(profil.Achievements)));
        }

        return corps;
    }

    static Control Statistique(string valeur, string libelle)
    {
        var carte = Ui.Card(Ui.Column(3, Ui.Title(valeur, 38), Ui.Text(libelle, 16, Ui.Mut, true)), 26);
        carte.MinWidth = 216;
        return carte;
    }

    /// <summary>Historique en journal : une partie par carte, regroupées par jour.</summary>
    Control Journal(IEnumerable<EntreeHistorique> historique) =>
        Ui.Column(
            40,
            [
                .. historique
                    .GroupBy(entree => entree.Start.LocalDateTime.Date)
                    .Select(jour =>
                    {
                        var libelle = Ui.Column(
                            4,
                            Ui.Title(Ui.Day(jour.First().Start), 22),
                            Ui.Text($"{Ui.Time(jour.Sum(entree => entree.Seconds))} de jeu", 15, Ui.Mut)
                        );

                        libelle.Margin = new(0, 14, 0, 0);
                        var cartes = new GrilleCartes(350, jour.Select(Session));
                        Grid.SetColumn(cartes, 1);

                        return (Control)
                            new Grid
                            {
                                ColumnDefinitions = new("210,*"),
                                ColumnSpacing = 36,
                                Children = { libelle, cartes },
                            };
                    }),
            ]
        );

    Control Session(EntreeHistorique entree)
    {
        var jeu = S.Game(entree.GameId);

        var boite = new Boite3D(S, jeu, .44, entree.Title)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var texte = Ui.Column(
            5,
            new TextBlock
            {
                Text = entree.Title,
                FontSize = 17,
                FontWeight = FontWeight.Bold,
                Foreground = Ui.Ink,
                LineHeight = 22,
                MaxLines = 2,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
            },
            Ui.Text($"Lancé à {entree.Start.LocalDateTime:HH:mm}", 14, Ui.Mut)
        );

        texte.VerticalAlignment = VerticalAlignment.Center;

        var longueur = new Border
        {
            Background = Ui.Shade,
            CornerRadius = Ui.R(16),
            Padding = new(14, 7),
            VerticalAlignment = VerticalAlignment.Center,
            Child = Ui.Text(entree.Seconds < 60 ? "< 1 min" : Ui.Time(entree.Seconds), 15, null, true),
        };

        Grid.SetColumn(texte, 1);
        Grid.SetColumn(longueur, 2);

        var carte = new Border
        {
            Height = 116,
            CornerRadius = Ui.R(26),
            Background = Ui.Panel,
            Padding = new(22, 0),
            Child = new Grid
            {
                ColumnDefinitions = new("66,*,Auto"),
                ColumnSpacing = 20,
                Children = { boite, texte, longueur },
            },
        };

        if (jeu is null)
        {
            return carte;
        }

        var bouton = VisuelsJeu.Bare(carte, () => Shell.Go(new PageJeu(Shell, jeu.Id)), entree.Title);
        boite.Follow(bouton, .6);
        return bouton;
    }

    /// <summary>Menu des actions de modération. Le serveur vérifie les droits de son côté.</summary>
    Button Moderation(Profil profil)
    {
        MenuItem EntreeDeMenu(string texte, Func<Task> action)
        {
            var entree = new MenuItem { Header = texte };
            entree.Click += (_, _) => Moderer(action);
            return entree;
        }

        MenuItem EntreeRetirer(string texte, string partie) =>
            EntreeDeMenu(texte, () => S.Server.ModerateProfileAsync(id, partie));

        MenuItem EntreeSuspendre(string texte, int? heures) =>
            EntreeDeMenu(texte, () => S.Server.SuspendAsync(id, heures));

        var admin = Roles.AtLeast(S.Me?.Role, Roles.Admin);
        var elements = new List<MenuItem> { EntreeRetirer("Remplacer le nom par un nom neutre", PartiesProfil.Name) };

        if (profil.Avatar is not null)
        {
            elements.Add(EntreeRetirer("Retirer la photo", PartiesProfil.Avatar));
        }

        if (profil.Banner is not null)
        {
            elements.Add(EntreeRetirer("Retirer la bannière", PartiesProfil.Banner));
        }

        if (profil.Bio != "")
        {
            elements.Add(EntreeRetirer("Effacer la présentation", PartiesProfil.Bio));
        }

        if (profil.Showcases.Count > 0)
        {
            elements.Add(EntreeRetirer("Retirer les vitrines", PartiesProfil.Showcases));
        }

        if (profil.SuspendedUntil is null)
        {
            elements.Add(EntreeSuspendre("Suspendre 24 heures", 24));

            if (admin)
            {
                elements.AddRange([
                    EntreeSuspendre("Suspendre 7 jours", 168),
                    EntreeSuspendre("Suspendre 30 jours", 720),
                    EntreeSuspendre("Suspendre sans date de fin", null),
                ]);
            }
        }
        else if (admin)
        {
            elements.Add(EntreeDeMenu("Lever la suspension", () => S.Server.UnsuspendAsync(id)));
        }

        return new Button
        {
            Content = "Modérer",
            MinHeight = 48,
            Padding = new(24, 8),
            FontSize = 16,
            CornerRadius = Ui.R(24),
            Classes = { "pilule" },
            VerticalContentAlignment = VerticalAlignment.Center,
            Flyout = new MenuFlyout { ItemsSource = elements },
        };
    }

    void Moderer(Func<Task> action) =>
        Shell.Run(async () =>
        {
            await action();
            S.ProfileChanged();
            S.Notify("Modération enregistrée.");
        });

    Control Captures(IEnumerable<InfosCapture> captures, double largeur, bool moderer = false)
    {
        var liste = captures.ToList();

        var grandes = liste
            .Select(capture => (Func<Task<Avalonia.Media.Imaging.Bitmap?>>)(() => S.Media(capture.Media, 2560)))
            .ToList();

        return Ui.Wrap(
            24,
            liste.Select(
                (capture, i) =>
                {
                    Control? boutonRetirer;

                    if (moderer)
                    {
                        boutonRetirer = Ui.Button("Retirer", () =>
                            Moderer(() => S.Server.ModerateCaptureAsync(id, capture.Media))
                        );
                    }
                    else
                    {
                        boutonRetirer = null;
                    }

                    return (Control)
                        Ui.Column(
                            12,
                            VisuelsJeu.Bare(
                                new Border
                                {
                                    Width = largeur,
                                    Height = largeur * 9 / 16,
                                    CornerRadius = Ui.R(22),
                                    ClipToBounds = true,
                                    Background = Ui.Shade,
                                    Child = Ui.Picture(S.Media(capture.Media, 720), Stretch.Uniform),
                                },
                                () => Shell.ShowImages(grandes, i),
                                capture.GameTitle ?? "Capture"
                            ),
                            new TextBlock
                            {
                                Text = capture.Caption != "" ? capture.Caption : capture.GameTitle,
                                MaxWidth = largeur,
                                FontSize = 15,
                                Foreground = Ui.Mut,
                                TextTrimming = TextTrimming.CharacterEllipsis,
                            },
                            boutonRetirer
                        );
                }
            )
        );
    }

    static readonly IBrush Or = new RadialGradientBrush
    {
        GradientOrigin = new(.34, .26, RelativeUnit.Relative),
        RadiusX = new(.75, RelativeUnit.Relative),
        RadiusY = new(.75, RelativeUnit.Relative),
        GradientStops =
        {
            new(Color.Parse("#fff0c4"), 0),
            new(Color.Parse("#ffc861"), .45),
            new(Color.Parse("#e58a2b"), 1),
        },
    }.ToImmutable();

    static Control Medailles(IEnumerable<InfosSucces> liste) =>
        new GrilleCartes(
            330,
            liste.Select(succes =>
            {
                var termine = succes.Unlocked is not null;

                var etoile = new Avalonia.Controls.Shapes.Path
                {
                    Data = Geometry.Parse(
                        "M12 2.4l2.9 6 6.6.9-4.8 4.6 1.2 6.6L12 17.3l-5.9 3.2 1.2-6.6L2.5 9.3l6.6-.9z"
                    ),
                    Fill = termine ? Ui.Hex("#8f4310") : Ui.Veil(0.35),
                    Width = 32,
                    Height = 32,
                    Stretch = Stretch.Uniform,
                };

                var piece = new Border
                {
                    Width = 68,
                    Height = 68,
                    CornerRadius = new(34),
                    Background = termine ? Or : Ui.Shade,
                    BorderThickness = new(4),
                    BorderBrush = Ui.Hex(termine ? "#59FFFFFF" : "#29FFF6EE"),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = etoile,
                };

                var nom = Ui.Title(succes.Name, 19);

                if (!termine)
                {
                    nom.Foreground = Ui.Mut;
                }

                var texte = Ui.Column(
                    3,
                    nom,
                    Ui.Text(succes.Description, 15, Ui.Mut),
                    Ui.Text(termine ? "Obtenu " + Ui.When(succes.Unlocked!.Value) : "Pas encore obtenu", 14, Ui.Mut)
                );

                texte.VerticalAlignment = VerticalAlignment.Center;

                var carte = Ui.Card(
                    new Grid
                    {
                        ColumnDefinitions = new("Auto,*"),
                        ColumnSpacing = 20,
                        Children = { piece, texte },
                    },
                    24
                );

                Grid.SetColumn(texte, 1);
                return (Control)carte;
            })
        );
}
