using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Page du bureau RaxoShare. Elle n'est reconstruite que lorsque sa clé change, pour garder défilement et saisie.
/// </summary>
abstract class Page : UserControl
{
    readonly ScrollViewer _defilement = new()
    {
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
    };

    string? _cle;
    protected Bureau Shell { get; }
    protected SessionLauncher S => Shell.Session;

    /// <summary>Rubrique du dock à mettre en évidence.</summary>
    public abstract string Section { get; }

    protected abstract string Key();

    protected abstract Control Build();

    protected virtual void Tick() { }

    /// <summary>
    /// À remplir dans Build : bandeau pleine largeur au-dessus du contenu, et décor placé derrière lui.
    /// </summary>
    protected Control? Banner;
    protected Control? Scenery;

    /// <summary>À remplir dans Build : contenu qui occupe toute la place, sans défilement ni marges.</summary>
    protected Control? Full;

    readonly Border _voile = new()
    {
        Background = Ui.Deep,
        Opacity = ThemeLauncher.Current.Scrim,
        IsHitTestVisible = false,
    };

    readonly Panel _racine = new();

    /// <summary>Marges de toutes les pages : bords, largeur maximale, distance entre deux parties.</summary>
    public const double Side = 60;
    public const double Wide = 1760;
    public const double Between = 54;

    protected Page(Bureau bureau)
    {
        Shell = bureau;
        _racine.Children.AddRange([_voile, _defilement]);
        Content = _racine;
        Mouvements.SmoothWheel(_defilement);
    }

    public void Update()
    {
        var cle = Key();

        if (cle != _cle)
        {
            var premier = _cle is null;
            _cle = cle;
            Banner = Scenery = Full = null;
            var corps = Build();

            if (Full is not null)
            {
                Content = Full;
                Tick();
                return;
            }

            Content = _racine;

            corps.Margin = new(
                Side,
                Banner is null ? ThemeLauncher.Current.Top : 26,
                Side,
                ThemeLauncher.Current.Bottom
            );

            if (double.IsInfinity(corps.MaxWidth))
            {
                corps.MaxWidth = Wide - 2 * Side;
            }

            var tous = new Panel();

            if (Scenery is not null)
            {
                Scenery.Height = 760;
                Scenery.VerticalAlignment = VerticalAlignment.Top;
                tous.Children.Add(Scenery);
            }

            tous.Children.Add(Ui.Column(0, Banner, corps));
            _defilement.Content = tous;

            if (premier && corps is Panel blocs)
            {
                Mouvements.Enter(blocs);
            }
        }

        Tick();
    }

    protected string Installed => string.Join(',', S.Games.State().Installed);

    protected Control GameTile(InfosJeu jeu, string? note = null)
    {
        var actif = S.Games.IsInstalled(jeu.Id);

        return new VignetteJeu(
            S,
            jeu,
            jeu.Title,
            note ?? (actif ? "Installé" : Ui.Size(jeu.Size)),
            note is null && actif ? Ui.Ok : Ui.Mut,
            () => Shell.Go(new PageJeu(Shell, jeu.Id))
        );
    }

    /// <summary>Jeu d'une boutique liée : le lance, ou ouvre la boutique pour l'installer.</summary>
    protected VignetteJeu StoreTile(JeuExterne jeu)
    {
        var note = "Non installé";
        var couleur = Ui.Mut;

        if (SessionLauncher.Libraries.IsInstalled(jeu))
        {
            note = "Installé";
            couleur = Ui.Ok;
        }
        else if (jeu.Seconds > 0)
        {
            note = Ui.Time(jeu.Seconds) + " de jeu";
        }

        var boite = new Boite3D(Boitier.For(null), LauncherClient.VignetteJeu.U, jeu.Title, S.StoreCover(jeu), null, null);

        return new VignetteJeu(boite, jeu.Title, note, couleur, () => OuvrirJeuExterne(jeu));
    }

    void OuvrirJeuExterne(JeuExterne jeu) =>
        Shell.Run(() =>
        {
            var bibliotheques = SessionLauncher.Libraries;

            bibliotheques.Open(jeu);

            if (bibliotheques.IsInstalled(jeu))
            {
                Shell.Notify($"Lancement de {jeu.Title}…");
            }
            else
            {
                Shell.Notify($"{bibliotheques.Store(jeu.Store).ClientName} s'ouvre pour installer {jeu.Title}.");
            }

            return Task.CompletedTask;
        });

    /// <summary>À appeler dans Tick par les pages qui montrent les jeux des boutiques liées.</summary>
    protected static async void ActualiserBoutiques()
    {
        try
        {
            await SessionLauncher.Libraries.ScanAsync();
            await SessionLauncher.Libraries.RefreshAsync(false);
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            // Disque plein ou fichier occupé : nouvel essai au prochain passage.
        }
    }

    protected Control WideTile(InfosJeu jeu, string? note = null) =>
        VisuelsJeu.Wide(S, jeu, note, () => Shell.Go(new PageJeu(Shell, jeu.Id)));

    protected IEnumerable<InfosJeu> ByDate => (S.Catalog?.Games ?? []).OrderByDescending(jeu => jeu.Added);

    /// <summary>
    /// Rangée qui défile horizontalement, d'un bord à l'autre de la page. Les jeux sont posés sur une étagère.
    /// </summary>
    /// <param name="apparence">Retouche du titre : taille ou couleur choisies dans l'éditeur.</param>
    protected Control Shelf(
        string titreCourant,
        IEnumerable<Control> vignettes,
        Action? tous = null,
        double cote = Side,
        Action<TextBlock>? apparence = null
    )
    {
        var contenu = ContenuDeRangee(vignettes.ToList(), cote);

        var defilement = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = contenu,
            Margin = new(-cote, 0),
        };

        // Défilement glissé, sauf si Windows réduit les animations.
        if (FonctionsWindows.Animations)
        {
            defilement.Transitions =
            [
                new Avalonia.Animation.VectorTransition
                {
                    Property = ScrollViewer.OffsetProperty,
                    Duration = TimeSpan.FromMilliseconds(620),
                    Easing = new Avalonia.Animation.Easings.CubicEaseOut(),
                },
            ];
        }

        var precedent = VisuelsJeu.Round(VisuelsJeu.Left, "Éléments précédents", () => Defiler(defilement, -1));
        var suivant = VisuelsJeu.Round(VisuelsJeu.Right, "Éléments suivants", () => Defiler(defilement, 1));

        defilement.ScrollChanged += (_, _) =>
        {
            double depassement = defilement.Extent.Width - defilement.Viewport.Width;
            // L'étagère va jusqu'au bord, même avec peu d'éléments.
            contenu.MinWidth = Math.Max(0, defilement.Viewport.Width - contenu.Margin.Left - contenu.Margin.Right);
            precedent.IsVisible = suivant.IsVisible = depassement > 1;
            precedent.IsEnabled = defilement.Offset.X > 1;
            suivant.IsEnabled = defilement.Offset.X < depassement - 1;
        };

        var titre = Ui.Title(titreCourant);
        titre.VerticalAlignment = VerticalAlignment.Center;
        apparence?.Invoke(titre);
        var outils = Ui.Row(10, tous is null ? null : Ui.Button("Tout voir", tous), precedent, suivant);
        DockPanel.SetDock(outils, Dock.Right);

        return Ui.Column(14, new DockPanel { MinHeight = 48, Children = { outils, titre } }, defilement);
    }

    static Control ContenuDeRangee(List<Control> elements, double marge)
    {
        if (elements.Count > 0 && elements.All(element => element is VignetteJeu))
        {
            return new Etagere(elements, false, Math.Max(0, marge - 14));
        }

        var rangee = Ui.Row(26, [.. elements]);
        rangee.Margin = new(marge, 0);

        return rangee;
    }

    static void Defiler(ScrollViewer defilement, int sens)
    {
        double depassement = Math.Max(0, defilement.Extent.Width - defilement.Viewport.Width);
        double cible = defilement.Offset.X + sens * defilement.Viewport.Width * .8;
        defilement.Offset = defilement.Offset.WithX(Math.Clamp(cible, 0, depassement));
    }

    /// <summary>Titre et contenu d'une partie de page, toujours à la même distance.</summary>
    protected static Control Part(string titre, Control contenu) => Ui.Column(24, Ui.Title(titre), contenu);

    protected Control Person(
        string nom,
        string couleur,
        string? avatar,
        string? id,
        string note,
        bool actif,
        InfosJeu? partieEnCours = null
    )
    {
        var face = Ui.Avatar(S, nom, couleur, avatar, 52);

        var texte = Ui.Column(
            3,
            new TextBlock
            {
                Text = nom,
                FontSize = 18,
                FontWeight = FontWeight.Bold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = Ui.Ink,
            },
            new TextBlock
            {
                Text = note,
                FontSize = 14,
                Foreground = actif ? Ui.Ok : Ui.Mut,
                TextTrimming = TextTrimming.CharacterEllipsis,
            }
        );

        texte.VerticalAlignment = VerticalAlignment.Center;

        var grille = new Grid
        {
            ColumnDefinitions = new("Auto,*,Auto"),
            ColumnSpacing = 18,
            Margin = new(22, 0),
            Children = { face, texte },
        };

        Grid.SetColumn(texte, 1);
        var calques = new Panel();

        if (partieEnCours is not null) // le jeu en cours sert de fond, sa boîte est à droite
        {
            var boite = new Boite3D(S, partieEnCours, .4) { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(boite, 2);
            grille.Children.Add(boite);
            calques.Children.Add(VisuelsJeu.Backdrop(S, partieEnCours, 480));
            calques.Children.Add(new Border { Background = Ui.Deep, Opacity = .76 });
        }

        calques.Children.Add(grille);

        var carte = new Border
        {
            Height = 96,
            CornerRadius = Ui.R(26),
            ClipToBounds = true,
            Background = Ui.Panel,
            Child = calques,
        };

        return id is null ? carte : VisuelsJeu.Bare(carte, () => Shell.Go(new PageProfil(Shell, id)), nom);
    }

    /// <summary>Bouton posé sur une image.</summary>
    protected static Button Glass(string texte, Action auClic, bool principal = false)
    {
        var bouton = Ui.Button(texte, auClic, principal);

        if (!principal)
        {
            bouton.Classes.Add("sombre");
        }

        return bouton;
    }

    protected InfosJeu? PlayedBy(Presence presence) =>
        presence.Playing is null ? null : S.Catalog?.Games.FirstOrDefault(jeu => jeu.Title == presence.Playing);

    protected static string Doing(Presence presence)
    {
        if (presence.Playing is { } titreJeu)
        {
            return $"Joue à {titreJeu}";
        }

        if (presence.Launcher)
        {
            return "Dans le launcher";
        }

        return "Sur le site";
    }
}
