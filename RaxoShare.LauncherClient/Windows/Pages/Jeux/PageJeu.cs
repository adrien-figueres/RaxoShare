using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

sealed class PageJeu(Bureau bureau, string id) : Page(bureau)
{
    readonly TextBlock _progression = Ui.Text("", 14, Ui.Mut);

    readonly ProgressBar _barre = new()
    {
        Maximum = 1,
        MaxWidth = 460,
        HorizontalAlignment = HorizontalAlignment.Left,
        Width = 460,
    };

    Boite3D? _boite;
    public override string Section => "";

    protected override string Key() =>
        $"{S.Games.IsInstalled(id)}|{S.Games.ActiveJob(id) is not null}|{S.Games.Tracker.PlayingId}|{S.CanInstall}|{S.Online}|{S.Game(id)?.GetHashCode()}|{StatistiquesDuJeu()}";

    StatistiquesJeu? StatistiquesDuJeu() =>
        S.Community?.Games.FirstOrDefault(statistiques => statistiques.GameId == id);

    protected override Control Build()
    {
        if (S.Game(id) is not { } jeu)
        {
            return Ui.Text("Ce jeu n'est plus disponible.", 16, Ui.Mut);
        }

        Ambiance.Follow(S, jeu);

        foreach (Control controle in new Control[] { _progression, _barre })
        {
            (controle.Parent as Panel)?.Children.Remove(controle);
        }

        var actif = S.Games.IsInstalled(id);
        var occupe = S.Games.ActiveJob(id) is not null;
        var partieEnCours = S.Games.Tracker.PlayingId == id;
        var emulateur = S.Catalog?.Emulators.FirstOrDefault(emulateurCourant => emulateurCourant.Id == jeu.EmulatorId);
        var actions = Ui.Row(14);

        if (occupe)
        {
            actions.Children.Add(Glass("Annuler", () => S.Games.Cancel(id)));
        }
        else if (partieEnCours)
        {
            actions.Children.Add(Ui.Text("Partie en cours. Ctrl+F12 prend une capture du jeu.", 15, Ui.Ok, true));
        }
        else if (actif)
        {
            actions.Children.Add(Ui.Button("Jouer", () => Shell.Play(jeu), true));

            // Un jeu sur place est l'original : le désinstaller effacerait la seule copie.
            if (!S.Games.IsInPlace(id))
            {
                actions.Children.Add(Glass("Désinstaller", () => S.Games.Uninstall(id)));
            }
        }
        else if (S.CanInstall)
        {
            var installer = Ui.Button("Installer", () => S.Games.Install(id, jeu.Title), true);
            installer.IsEnabled = S.Online;
            actions.Children.Add(installer);
        }
        else if (S.Me?.Guest == true)
        {
            actions.Children.Add(Ui.Button("Créer un compte pour l'installer", Shell.SwitchUser, true));
        }

        if (jeu.HasVideo)
        {
            actions.Children.Add(Glass("Vidéo", () => Shell.OpenExtra(jeu, ImagesJeu.Video)));
        }

        if (jeu.HasManual)
        {
            actions.Children.Add(Glass("Notice", () => Shell.OpenExtra(jeu, ImagesJeu.Manual)));
        }

        var statistiques = StatistiquesDuJeu();

        var faits = Ui.Column(
            22,
            VisuelsJeu.Heading(S, jeu, 180, 58),
            Ui.Text(VisuelsJeu.Facts(jeu), 17, null, true),
            actions,
            occupe ? _progression : null,
            occupe ? _barre : null
        );

        faits.VerticalAlignment = VerticalAlignment.Center;
        // La boîte arrive en tournant, une seule fois : pas à chaque étape d'une installation.
        var recent = _boite is null;

        var boite = _boite ??= new Boite3D(
            S,
            jeu,
            Boitier.For(jeu.Platform).H < 140 ? 2.6 : 2.05,
            entier: true
        ).Turntable();

        (boite.Parent as Panel)?.Children.Remove(boite);
        var retourner = Glass("Voir le dos", () => { });

        void ActualiserLibelle() => retourner.Content = boite.ShowsBack ? "Voir l'avant" : "Voir le dos";

        boite.Turned += ActualiserLibelle;

        retourner.Click += (_, _) =>
        {
            var tours = Math.Round(boite.Angle / 360) * 360;
            boite.Turn(boite.ShowsBack ? Math.Round((boite.Angle - 180) / 360) * 360 + 388 : tours + 208);
            ActualiserLibelle();
        };

        retourner.HorizontalAlignment = HorizontalAlignment.Center;
        retourner.MinHeight = 44;
        retourner.IsVisible = !boite.Flat;

        if (recent)
        {
            boite.Turn(28, true);
            boite.AttachedToVisualTree += Arrive;
        }

        void Arrive(object? emetteur, VisualTreeAttachmentEventArgs evenement)
        {
            boite.AttachedToVisualTree -= Arrive;
            boite.Spin(-150);
        }

        ActualiserLibelle();

        var entete = new Grid
        {
            ColumnDefinitions = new("Auto,*"),
            ColumnSpacing = 84,
            Margin = new(24, 40, 0, 0),
            MinHeight = 450,
            Children = { Ui.Column(44, boite, retourner), faits },
        };

        Grid.SetColumn(faits, 1);
        Scenery = VisuelsJeu.Scenery(S, jeu);

        static Control? Fait(string libelle, string? valeur)
        {
            if (string.IsNullOrEmpty(valeur))
            {
                return null;
            }

            var nom = Ui.Text(libelle, 16, Ui.Mut);
            nom.Margin = new(0, 0, 24, 0);
            var texte = Ui.Text(valeur, 16, null, true);
            texte.TextAlignment = TextAlignment.Right;
            DockPanel.SetDock(nom, Dock.Left);
            return new DockPanel { Children = { nom, texte } };
        }

        string? dejaJoue;

        if (statistiques is null)
        {
            dejaJoue = null;
        }
        else
        {
            dejaJoue = $"{Ui.Plural(statistiques.Players, "membre", "membres")}, {Ui.Time(statistiques.Seconds)}";
        }

        var carte = Ui.Card(
            Ui.Column(
                18,
                Fait("Développeur", jeu.Developer),
                Fait("Genre", jeu.Genre?.Replace(";", ",")),
                Fait("Année", jeu.Year),
                Fait("Taille", Ui.Size(jeu.Size)),
                Fait("Émulateur", emulateur?.Title),
                Fait("Joué ici", dejaJoue)
            )
        );

        carte.VerticalAlignment = VerticalAlignment.Top;
        Control notes;

        if (string.IsNullOrEmpty(jeu.Notes))
        {
            notes = new Panel();
        }
        else
        {
            notes = Part(
                "Présentation",
                new TextBlock
                {
                    Text = System.Text.RegularExpressions.Regex.Replace(jeu.Notes, @"\s*\n\s*\n\s*", "\n\n"),
                    FontSize = 17,
                    LineHeight = 29,
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 760,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Foreground = Ui.Ink,
                }
            );
        }

        var description = new Grid
        {
            ColumnDefinitions = new("*,400"),
            ColumnSpacing = 70,
            Children = { notes, carte },
        };

        Grid.SetColumn(carte, 1);

        var captures = Enumerable
            .Range(0, jeu.Shots)
            .Select(i => (Func<Task<Avalonia.Media.Imaging.Bitmap?>>)(() => S.Art(jeu, ImagesJeu.Shot(i), 1600)))
            .ToList();

        var imagesFixes = Enumerable
            .Range(0, jeu.Shots)
            .Select(i =>
                (Control)
                    VisuelsJeu.Bare(
                        new Border
                        {
                            Width = 480,
                            Height = 270,
                            CornerRadius = Ui.R(26),
                            ClipToBounds = true,
                            Background = Ui.Shade,
                            Child = Ui.Picture(S.Art(jeu, ImagesJeu.Shot(i), 640), Stretch.Uniform),
                        },
                        () => Shell.ShowImages(captures, i),
                        $"Agrandir l'image {i + 1}"
                    )
            );

        var proche = S.Catalog?.Games
            .Where(jeuCourant => jeuCourant.Id != id && jeuCourant.Platform == jeu.Platform)
            .OrderByDescending(jeuCourant => jeuCourant.Genre is not null && jeuCourant.Genre == jeu.Genre)
            .Take(14)
            .ToList()
            ?? [];

        Control? jeuxProches;

        if (proche.Count > 0)
        {
            jeuxProches = Shelf($"Aussi sur {jeu.Platform}", proche.Select(jeuCourant => GameTile(jeuCourant)));
        }
        else
        {
            jeuxProches = null;
        }

        return Ui.Column(
            Between,
            Ui.Column(0, Ui.Row(0, Glass("Retour", Shell.Back)), entete),
            jeu.Shots > 0 ? Shelf("Images", imagesFixes) : null,
            description,
            new SectionSucces(Shell, jeu),
            jeuxProches
        );
    }

    protected override void Tick()
    {
        if (S.Games.ActiveJob(id) is not { } tache)
        {
            return;
        }

        _progression.Text = tache.Step + (tache.Total > 0 ? $", {Ui.Size(tache.Done)} sur {Ui.Size(tache.Total)}" : "");
        _barre.Value = tache.Total > 0 ? (double)tache.Done / tache.Total : 0;
    }
}
