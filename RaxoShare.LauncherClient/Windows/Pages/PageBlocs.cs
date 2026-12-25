using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Page composée dans le backoffice, bloc par bloc. L'éditeur (editeur/blocs.js) montre le même rendu : modifier l'un
/// oblige à modifier l'autre.
/// </summary>
abstract partial class PageBlocs(Bureau bureau) : Page(bureau)
{
    static readonly System.Globalization.CultureInfo Francais = System.Globalization.CultureInfo.GetCultureInfo(
        "fr-FR"
    );

    static readonly Dictionary<string, string> Devant = []; // jeu au centre de chaque présentoir, gardé d'une visite à l'autre
    readonly List<Action> _horloges = [];

    /// <summary>
    /// Blocs de cette page, ou null tant que le serveur ne les a pas envoyés (hors ligne, serveur ancien).
    /// </summary>
    protected abstract List<BlocAffiche>? Blocks { get; }

    /// <summary>Les comptes à rebours avancent sans reconstruire la page.</summary>
    protected override void Tick()
    {
        foreach (var action in _horloges)
        {
            action();
        }
    }

    protected void Reset() => _horloges.Clear();

    // ---------- jeux personnels ----------
    List<EntreeHistorique>? _recents;
    int _version = -1;
    protected int RecentStamp => _recents?.GetHashCode() ?? 0;

    protected List<InfosJeu> Recent =>
        _recents
            ?.Select(entree => S.Game(entree.GameId))
            .OfType<InfosJeu>()
            .DistinctBy(jeu => jeu.Id)
            .ToList()
        ?? [];

    protected async void LoadRecent()
    {
        if (_version == S.ProfileVersion || S.Me?.Id is not { } id)
        {
            return;
        }

        _version = S.ProfileVersion;

        try
        {
            _recents = (await S.Server.ProfileAsync(id)).History;
            Update();
        }
        catch (Exception)
        {
            _version = -1;
        }
    }

    protected string Hello =>
        (DateTime.Now.Hour is >= 5 and < 18 ? "Bonjour" : "Bonsoir")
        + (S.Me is { Guest: false } moi ? " " + moi.Name : "");

    // ---------- assemblage ----------
    protected IEnumerable<Control> Body(IEnumerable<BlocAffiche> blocs)
    {
        // Les blocs vides sont retirés avant de former les paires de demi-blocs.
        var liste = blocs.Select(bloc => (Block: bloc, Half: CanHalve(bloc))).ToList();

        for (var i = 0; i < liste.Count; i++)
        {
            var (bloc, moitie) = liste[i];

            // Même règle que l'éditeur : seuls deux demi-blocs qui se suivent partagent une ligne.
            if (
                moitie
                && i + 1 < liste.Count
                && liste[i + 1].Half
            )
            {
                Control? gauche = Fabriquer(bloc, true);
                Control? droite = Fabriquer(liste[++i].Block, true);

                if (gauche is not null && droite is not null)
                {
                    Grid.SetColumn(droite, 1);

                    yield return new Grid
                    {
                        ColumnDefinitions = new("*,*"),
                        ColumnSpacing = 40,
                        Children = { gauche, droite },
                    };
                }
                else if ((gauche ?? droite) is { } un)
                {
                    yield return un;
                }
            }
            else if (Fabriquer(bloc, false) is { } controle)
            {
                yield return controle;
            }
        }
    }

    static bool CanHalve(BlocAffiche bloc) =>
        bloc.Half
        && bloc.Kind is not (TypesBloc.Hero or TypesBloc.Platforms)
        && bloc.Style != StylesBloc.Deck;

    // ---------- fonds ----------
    static IBrush Pente(Color depart, Color arrivee) =>
        new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative),
            EndPoint = new(1, 1, RelativeUnit.Relative),
            GradientStops = { new(depart, 0), new(arrivee, 1) },
        }.ToImmutable();

    static readonly IBrush Ombre = new LinearGradientBrush
    {
        StartPoint = new(0, 0, RelativeUnit.Relative),
        EndPoint = new(1, 0, RelativeUnit.Relative),
        GradientStops =
        {
            new(Color.Parse("#B8000000"), 0),
            new(Color.Parse("#40000000"), .62),
            new(Colors.Transparent, 1),
        },
    }.ToImmutable();

    static readonly IBrush Egales = Ui.Hex("#80000000");

    static readonly IBrush Pied = new LinearGradientBrush
    {
        StartPoint = new(0, .4, RelativeUnit.Relative),
        EndPoint = new(0, 1, RelativeUnit.Relative),
        GradientStops = { new(Colors.Transparent, 0), new(Color.Parse("#CC000000"), 1) },
    }.ToImmutable();

    /// <summary>Texte posé sur une image ou une couleur soutenue : clair dans tous les thèmes.</summary>
    static readonly IBrush SurImage = Ui.Hex("#fff8f1");
    static readonly IBrush Doux = Ui.Hex("#D9FFF6EE");

    static TextBlock Lit(TextBlock texte)
    {
        texte.Foreground = SurImage;
        return texte;
    }

    // ---------- cartes ----------
    const string IconeActualite =
        "M4 5.4h12.6v13.2H5.6A1.6 1.6 0 0 1 4 17zM16.6 9H20v7.8a1.8 1.8 0 0 1-3.4 0M7 9h6.4M7 12.2h6.4M7 15.4h4";

    const string IconeFichier = "M6 3.6h8l4 4v12.8H6zM14 3.6v4h4";

    const string IconeDossier =
        "M3.4 7.4A1.8 1.8 0 0 1 5.2 5.6h4.2l2 2.4h7.4a1.8 1.8 0 0 1 1.8 1.8v7.4a1.8 1.8 0 0 1-1.8 1.8H5.2a1.8 1.8 0 0 1-1.8-1.8z";

    /// <summary>L'image remplit sa place ; elle n'impose pas sa hauteur à la page.</summary>
    Control Cover(string adresse, int largeur) =>
        new Panel { ClipToBounds = true, Children = { new Canvas(), Loose(Ui.Picture(S.Picture(adresse, largeur))) } };

    static Control Loose(Image image)
    {
        image.HorizontalAlignment = HorizontalAlignment.Stretch;
        image.VerticalAlignment = VerticalAlignment.Stretch;
        return new Filled(image);
    }

    /// <summary>Ne demande aucune place, puis occupe toute celle qu'on lui donne.</summary>
    sealed class Filled : Decorator
    {
        public Filled(Control enfant) => Child = enfant;

        protected override Size MeasureOverride(Size available)
        {
            Child!.Measure(available);
            return default;
        }

        protected override Size ArrangeOverride(Size final)
        {
            Child!.Measure(final);
            Child.Arrange(new(final));
            return final;
        }
    }

    static string Date(ElementAffiche element) =>
        (element.Pinned ? "Épinglé, " : "") + element.Date?.LocalDateTime.ToString("d MMMM", Francais);

    Control Actualite(ElementAffiche element)
    {
        var image = new Border
        {
            Height = 214,
            CornerRadius = Ui.R(26),
            ClipToBounds = true,
            Background = Pente(Ambiance.Oklch(.52, .13, 25), Ambiance.Oklch(.4, .12, 320)),
            Child = element.Image is null ? null : Cover(element.Image, 640),
        };

        Control? extrait;

        if (element.Text == "")
        {
            extrait = null;
        }
        else
        {
            extrait = new TextBlock
            {
                Text = element.Text.ReplaceLineEndings(" "),
                FontSize = 16,
                MaxLines = 2,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.WordEllipsis,
                Foreground = Ui.Mut,
            };
        }

        var texte = Ui.Column(4, Ui.Text(Date(element), 14, Ui.Sun, true), Ui.Title(element.Title, 23), extrait);

        var bouton = VisuelsJeu.Bare(
            Ui.Column(16, image, texte),
            () => Shell.Go(new PageArticle(Shell, element.Id, element)),
            element.Title
        );

        bouton.Width = 380;
        bouton.VerticalAlignment = VerticalAlignment.Top;
        bouton.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        return bouton;
    }

    /// <summary>« En cours », « Dans 3 jours »… Même calcul que countdown() dans l'éditeur.</summary>
    public static string Countdown(ElementAffiche element)
    {
        var maintenant = DateTimeOffset.Now;
        var debut = element.Date ?? DateTimeOffset.Now;

        if ((element.End ?? debut.AddDays(1)) <= maintenant)
        {
            return "Terminé";
        }

        if (debut <= maintenant)
        {
            return "En cours";
        }

        var gauche = debut - maintenant;

        if (gauche.TotalMinutes < 1)
        {
            return "Dans un instant";
        }

        if (gauche.TotalMinutes < 60)
        {
            return $"Dans {(int)gauche.TotalMinutes} min";
        }

        if (gauche.TotalHours < 24)
        {
            return $"Dans {(int)gauche.TotalHours} h";
        }

        return "Dans " + Ui.Plural((long)gauche.TotalDays, "jour", "jours");
    }

    public static string Moment(DateTimeOffset date) => date.LocalDateTime.ToString("d MMMM 'à' HH:mm", Francais);

    Control Evenement(ElementAffiche element)
    {
        var date = (element.Date ?? DateTimeOffset.Now).LocalDateTime;

        var numero = new TextBlock
        {
            Text = date.Day.ToString(),
            FontFamily = Ui.Display,
            FontSize = 40,
            LineHeight = 42,
            FontWeight = FontWeight.SemiBold,
            TextAlignment = TextAlignment.Center,
            Foreground = Ui.Hex("#35242f"),
        };

        var mois = new TextBlock
        {
            Text = date.ToString("MMM", Francais).TrimEnd('.'),
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            TextAlignment = TextAlignment.Center,
            Foreground = Ui.Hex("#35242f"),
        };

        var page = new Border
        {
            Width = 88,
            Padding = new(0, 10, 0, 12),
            CornerRadius = Ui.R(20),
            Background = SurImage,
            VerticalAlignment = VerticalAlignment.Center,
            Child = Ui.Column(0, numero, mois),
        };

        var gauche = Ui.Text(Countdown(element), 16, Ui.Hex("#ffc861"), true);
        _horloges.Add(() => gauche.Text = Countdown(element));
        var titre = Lit(Ui.Title(element.Title, 25));
        titre.MaxLines = 2;
        titre.TextTrimming = TextTrimming.CharacterEllipsis;
        var texte = Ui.Column(3, gauche, titre, Ui.Text(Moment(element.Date ?? DateTimeOffset.Now), 16, Doux));
        texte.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(texte, 1);
        var calques = new Panel();

        if (element.Image is not null)
        {
            calques.Children.Add(Cover(element.Image, 640));
            calques.Children.Add(new Border { Background = Egales });
        }

        calques.Children.Add(
            new Grid
            {
                ColumnDefinitions = new("Auto,*"),
                ColumnSpacing = 22,
                Margin = new(26, 0),
                Children = { page, texte },
            }
        );

        var bouton = VisuelsJeu.Bare(
            new Border
            {
                Height = 170,
                CornerRadius = Ui.R(26),
                ClipToBounds = true,
                Background = Pente(Ambiance.Oklch(.5, .14, 275), Ambiance.Oklch(.38, .12, 320)),
                Child = calques,
            },
            () => Shell.Go(new PageArticle(Shell, element.Id, element)),
            element.Title
        );

        bouton.HorizontalAlignment = HorizontalAlignment.Stretch;
        bouton.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        return bouton;
    }

    /// <summary>Ligne d'une liste de fichiers ou d'actualités.</summary>
    Control Flat(ElementAffiche element, string icone, string note, Action auClic)
    {
        Control repere;

        if (element.Image is null)
        {
            repere = new Border { Width = 78, Child = ElementsForum.Icon(icone, 30, Ui.Sun) };
        }
        else
        {
            repere = new Border
            {
                Width = 78,
                Height = 52,
                CornerRadius = Ui.R(12),
                ClipToBounds = true,
                Child = Cover(element.Image, 320),
            };
        }

        var titre = ElementsForum.Line(element.Title, 17, Ui.Ink, true);
        var petit = Ui.Text(note, 15, Ui.Mut);

        foreach (var controle in new[] { repere, titre, petit })
        {
            controle.VerticalAlignment = VerticalAlignment.Center;
        }

        Grid.SetColumn(titre, 1);
        Grid.SetColumn(petit, 2);

        var bouton = VisuelsJeu.Bare(
            new Border
            {
                Height = 74,
                CornerRadius = Ui.R(20),
                Background = Ui.Panel,
                Padding = new(12, 0, 22, 0),
                Child = new Grid
                {
                    ColumnDefinitions = new("Auto,*,Auto"),
                    ColumnSpacing = 18,
                    Children = { repere, titre, petit },
                },
            },
            auClic,
            element.Title
        );

        bouton.HorizontalAlignment = HorizontalAlignment.Stretch;
        bouton.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        return bouton;
    }

    Control Photo(BlocAffiche bloc, int position, double largeur, double hauteur)
    {
        var images = bloc.Items.Where(element => element.Image is not null).ToList();
        var elementCourant = bloc.Items[position];

        Control? image;

        if (elementCourant.Image is null)
        {
            image = null;
        }
        else
        {
            image = Cover(elementCourant.Image, largeur > 500 || double.IsNaN(largeur) ? 1600 : 640);
        }

        var bouton = VisuelsJeu.Bare(
            new Border
            {
                Width = largeur,
                Height = hauteur,
                CornerRadius = Ui.R(26),
                ClipToBounds = true,
                Background = Ui.Shade,
                Child = image,
            },
            () =>
                Shell.ShowImages(
                    [.. images.Select(element => (Func<Task<Bitmap?>>)(() => S.Picture(element.Image!, 1600)))],
                    Math.Max(0, images.IndexOf(elementCourant))
                ),
            elementCourant.Title != "" ? elementCourant.Title : $"Agrandir l'image {position + 1}"
        );

        if (double.IsNaN(largeur))
        {
            bouton.HorizontalAlignment = HorizontalAlignment.Stretch;
            bouton.VerticalAlignment = VerticalAlignment.Stretch;
            bouton.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            bouton.VerticalContentAlignment = VerticalAlignment.Stretch;
        }

        return bouton;
    }

    /// <summary>La première image occupe quatre cases, les autres une seule.</summary>
    Control Mosaique(BlocAffiche bloc, int colonnes)
    {
        var grille = new Grid
        {
            ColumnSpacing = 16,
            RowSpacing = 16,
            ColumnDefinitions =
            [
                .. Enumerable.Range(0, colonnes).Select(_ => new ColumnDefinition(1, GridUnitType.Star)),
            ],
        };

        var placesPrises = new HashSet<(int, int)>();

        for (var rang = 0; rang < bloc.Items.Count; rang++)
        {
            var grand = rang == 0 && colonnes > 1 ? 2 : 1;
            var rangee = 0;
            var colonne = 0;

            while (placesPrises.Contains((rangee, colonne)))
            {
                if (++colonne == colonnes)
                {
                    rangee++;
                    colonne = 0;
                }
            }

            for (var ligne = 0; ligne < grand; ligne++)
            {
                for (var colonneCourante = 0; colonneCourante < grand; colonneCourante++)
                {
                    placesPrises.Add((rangee + ligne, colonne + colonneCourante));
                }
            }

            var photo = Photo(bloc, rang, double.NaN, double.NaN);
            photo.Margin = default;
            Grid.SetRow(photo, rangee);
            Grid.SetColumn(photo, colonne);
            Grid.SetRowSpan(photo, grand);
            Grid.SetColumnSpan(photo, grand);
            grille.Children.Add(photo);
        }

        for (var ligne = 0; ligne <= placesPrises.Max(place => place.Item1); ligne++)
        {
            grille.RowDefinitions.Add(new(210, GridUnitType.Pixel));
        }

        return grille;
    }

    Control Video(ElementAffiche element, bool grand)
    {
        var lecture = new Border
        {
            Width = 76,
            Height = 76,
            CornerRadius = new(38),
            Background = SurImage,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse("M0 0v13.2L11 6.6z"),
                Fill = Ui.Hex("#35242f"),
                Width = 24,
                Height = 28,
                Stretch = Stretch.Uniform,
                Margin = new(6, 0, 0, 0),
            },
        };

        var titre = Lit(Ui.Title(element.Title, 22));
        titre.VerticalAlignment = VerticalAlignment.Bottom;
        titre.Margin = new(26, 0, 26, 20);
        titre.MaxLines = 1;
        titre.TextTrimming = TextTrimming.CharacterEllipsis;
        var calques = new Panel();

        if (element.Image is not null)
        {
            calques.Children.Add(Cover(element.Image, grand ? 1600 : 640));
        }

        calques.Children.Add(new Border { Background = Pied });
        calques.Children.Add(lecture);
        calques.Children.Add(titre);

        var carte = new Border
        {
            Height = grand ? 520 : 270,
            CornerRadius = Ui.R(26),
            ClipToBounds = true,
            Background = Pente(Ambiance.Oklch(.42, .1, 262), Ambiance.Oklch(.28, .07, 300)),
            Child = calques,
        };

        var bouton = VisuelsJeu.Bare(
            carte,
            () =>
            {
                if (element.Kind == TypesElementBloc.Game && S.Game(element.Id) is { } jeu)
                {
                    Shell.OpenExtra(jeu, ImagesJeu.Video);
                }
                else
                {
                    Ouvrir(element, null);
                }
            },
            "Lire " + element.Title
        );

        if (grand)
        {
            bouton.HorizontalAlignment = HorizontalAlignment.Stretch;
            bouton.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        }
        else
        {
            carte.Width = 480;
        }

        return bouton;
    }

    Control Partage(ElementAffiche element)
    {
        const double hauteur = 206;
        var teinte = ObjetsRepertoires.Hue(element.Type ?? "");

        var eventail = new Canvas
        {
            Width = 230,
            Height = hauteur,
            HorizontalAlignment = HorizontalAlignment.Right,
        };

        for (var rang = 0; rang < 3; rang++)
        {
            double echelle;

            if (element.Look is ApparencesRepertoire.Dvd or ApparencesRepertoire.Vhs or ApparencesRepertoire.Box)
            {
                echelle = .74;
            }
            else
            {
                echelle = .64;
            }

            var boite = ObjetsRepertoires.Make(
                element.Look == ApparencesRepertoire.Film ? "photo" : element.Look,
                element.Title,
                echelle,
                rang == 2 && element.Image is not null ? S.Picture(element.Image, 320) : null
            );

            boite.Turn(
                rang switch
                {
                    0 => 34,
                    1 => 24,
                    _ => 14,
                },
                true
            );

            boite.RenderTransform = new RotateTransform(
                rang switch
                {
                    0 => -9,
                    1 => 0,
                    _ => 8,
                }
            );

            Canvas.SetRight(boite, 26 + (2 - rang) * 46);
            Canvas.SetBottom(boite, rang == 1 ? 38 : 28);
            eventail.Children.Add(boite);
        }

        var texte = Ui.Column(
            5,
            Lit(Ui.Title(element.Title, 26)),
            Ui.Text(Ui.Plural(element.Size, "fichier", "fichiers"), 15, Doux, true)
        );

        texte.VerticalAlignment = VerticalAlignment.Bottom;
        texte.HorizontalAlignment = HorizontalAlignment.Left;
        texte.Margin = new(26, 0, 0, 24);
        texte.MaxWidth = 180;

        return VisuelsJeu.Bare(
            new Border
            {
                Width = 400,
                Height = hauteur,
                CornerRadius = Ui.R(26),
                Background = Pente(Ambiance.Oklch(.52, .15, teinte), Ambiance.Oklch(.38, .13, teinte + 34)),
                Child = new Panel { Children = { eventail, texte } },
            },
            () => Shell.Go(new PageRepertoire(Shell, element.Id)),
            element.Title
        );
    }

    // ---------- ouvrir ----------
    protected void Follow(string lien)
    {
        var coupe = lien.IndexOf(':');
        var id = lien[(coupe + 1)..];

        switch (coupe < 0 ? "" : lien[..coupe])
        {
            case "game":
                Shell.Go(new PageJeu(Shell, id));
                break;
            case "platform":
                Shell.Go(new PageStore(Shell, id));
                break;
            case "article":
                Shell.Go(new PageArticle(Shell, id));
                break;
            case "page":
                Shell.Open(id);
                break;
            case "share":
                var position = id.IndexOf('/');

                Page page;

                if (position < 0)
                {
                    page = new PageRepertoire(Shell, id);
                }
                else
                {
                    page = new PageRepertoire(Shell, id[..position], id[(position + 1)..]);
                }

                Shell.Go(page);

                break;
        }
    }

    bool _copieEnCours;

    void Ouvrir(ElementAffiche element, BlocAffiche? depart)
    {
        if (element.Type == TypesElement.Folder)
        {
            Shell.Go(new PageRepertoire(Shell, element.Id, element.Path ?? ""));
            return;
        }

        if (element is { Type: TypesElement.Image, Image: not null })
        {
            var images = depart
                ?.Items.Where(elementCourant => elementCourant is { Type: TypesElement.Image, Image: not null })
                .ToList()
                ?? [element];

            Shell.ShowImages(
                [
                    .. images.Select(elementCourant =>
                        (Func<Task<Bitmap?>>)(() => S.Picture(elementCourant.Image!, 1600))
                    ),
                ],
                Math.Max(0, images.IndexOf(element))
            );

            return;
        }

        if (_copieEnCours)
        {
            Shell.Notify("Une copie est déjà en cours.");
            return;
        }

        Shell.Run(async () =>
        {
            _copieEnCours = true;

            try
            {
                Shell.Notify($"Copie de {element.Title} ({Ui.Size(element.Size)})…");
                var nom = Path.GetFileName(element.Path ?? "");
                var dossier = S.Settings.Paths.ForItem(element.Type);

                var fichier = await S.Server.DownloadShareAsync(
                    element.Id,
                    new(nom, element.Path ?? "", element.Type ?? "", element.Size, element.Date ?? default, false, ""),
                    dossier
                );

                // Un programme ou un script venu d'un répertoire n'est jamais lancé : il est seulement montré.
                if (PageRepertoire.Opens.Contains(Path.GetExtension(nom).ToLowerInvariant()))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(fichier) { UseShellExecute = true })?.Dispose();
                        return;
                    }
                    catch (System.ComponentModel.Win32Exception)
                    {
                        // aucun programme pour ce type : on montre le fichier
                    }
                }

                Process.Start("explorer.exe", $"/select,\"{fichier}\"").Dispose();
                Shell.Notify($"Fichier copié dans {dossier}.");
            }
            finally
            {
                _copieEnCours = false;
            }
        });
    }
}
