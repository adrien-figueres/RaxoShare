using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>Dessine les éléments libres de « À la une » et « Bannière ».
/// L'éditeur (editeur/elements.js) applique les mêmes règles : modifier les deux ensemble.</summary>
/// <param name="surImage">Les textes sont posés sur une image ou une couleur soutenue : ils restent clairs dans tous les thèmes.</param>
sealed class ConstructeurElements(Bureau bureau, string bonjour, bool surImage, Action<string> suivreLien)
{
    const string TexteOrigineDuBouton = "Voir la fiche";
    const double LargeurDuTitreSansLogo = 580;

    static readonly IBrush Clair = Ui.Hex("#fff8f1");
    static readonly IBrush ClairDoux = Ui.Hex("#D9FFF6EE");
    static readonly IBrush Dore = Ui.Hex("#ffc861");
    static readonly IBrush Fonce = Ui.Hex("#35242f");

    SessionLauncher Session => bureau.Session;

    // ---------- diapositive ----------
    static string CleDe(GrandCarrousel.Slide diapositive)
    {
        string genre = diapositive.Game is not null ? TypesElementBloc.Game : diapositive.Item!.Kind;

        return $"{genre}:{diapositive.Id}";
    }

    public static bool Shows(ElementLibre element, GrandCarrousel.Slide? diapositive)
    {
        if (element.Hidden)
        {
            return false;
        }

        if (diapositive is null || element.Only == "")
        {
            return true;
        }

        return element.Only switch
        {
            "games" => diapositive.Game is not null,
            "others" => diapositive.Game is null,
            _ => element.Only == CleDe(diapositive),
        };
    }

    // ---------- textes ----------
    string TexteDe(ElementLibre element, GrandCarrousel.Slide? diapositive)
    {
        string? texteParticulier = null;

        if (diapositive is not null)
        {
            texteParticulier = element.Texts?.GetValueOrDefault(CleDe(diapositive));
        }

        return RemplacerMots(texteParticulier ?? element.Text, diapositive);
    }

    string RemplacerMots(string texte, GrandCarrousel.Slide? diapositive)
    {
        if (!texte.Contains('{'))
        {
            return texte;
        }

        var jeu = diapositive?.Game;
        string? description = jeu is null ? diapositive?.Item?.Text : jeu.Notes;

        return texte
            .Replace(MotsElementLibre.Hello, bonjour)
            .Replace(MotsElementLibre.Member, Session.Me?.Name ?? "")
            .Replace(MotsElementLibre.Kick, Accroche(diapositive))
            .Replace(MotsElementLibre.Title, diapositive?.Title ?? "")
            .Replace(MotsElementLibre.Facts, Infos(diapositive))
            .Replace(MotsElementLibre.Notes, description?.ReplaceLineEndings(" ") ?? "")
            .Replace(MotsElementLibre.Platform, jeu?.Platform ?? "")
            .Replace(MotsElementLibre.Year, jeu?.Year ?? "")
            .Replace(MotsElementLibre.Genre, jeu?.Genre?.Split(';')[0].Trim() ?? "")
            .Replace(MotsElementLibre.Developer, jeu?.Developer ?? "")
            .Replace(MotsElementLibre.Size, jeu is null ? "" : Ui.Size(jeu.Size))
            .Trim();
    }

    static string Accroche(GrandCarrousel.Slide? diapositive)
    {
        if (diapositive?.Item is { Kind: TypesElementBloc.Event } evenement)
        {
            return PageBlocs.Countdown(evenement);
        }

        return diapositive?.Kick ?? "";
    }

    static string Infos(GrandCarrousel.Slide? diapositive)
    {
        if (diapositive?.Game is { } jeu)
        {
            return VisuelsJeu.Facts(jeu);
        }

        return diapositive?.Item is { Kind: TypesElementBloc.Event, Date: { } date } ? PageBlocs.Moment(date) : "";
    }

    // ---------- couleurs ----------
    IBrush Encre(string couleur)
    {
        return couleur switch
        {
            "" => surImage ? Clair : Ui.Ink,
            "soft" => surImage ? ClairDoux : Ui.Mut,
            "sun" => surImage ? Dore : Ui.Sun,
            "accent" => Ui.Acc,
            _ => Color.TryParse(couleur, out _) ? Ui.Hex(couleur) : Ui.Ink,
        };
    }

    static bool EstClaire(Color couleur)
    {
        return .299 * couleur.R + .587 * couleur.G + .114 * couleur.B > 150;
    }

    // ---------- éléments ----------
    /// <summary>L'élément prêt à poser, ou null s'il n'a rien à montrer pour cette diapositive.</summary>
    public Control? Build(ElementLibre element, GrandCarrousel.Slide? diapositive)
    {
        if (!Shows(element, diapositive))
        {
            return null;
        }

        return element.Kind switch
        {
            TypesElementLibre.Text => Texte(element, diapositive),
            TypesElementLibre.Button => Bouton(element, diapositive),
            TypesElementLibre.Image => Image(element, diapositive),
            TypesElementLibre.Logo when diapositive is not null => Logo(element, diapositive),
            _ => null,
        };
    }

    static Control RendreCliquable(Control controle, Action? auClic, string nom)
    {
        return auClic is null ? controle : VisuelsJeu.Bare(controle, auClic, nom);
    }

    Control? Texte(ElementLibre element, GrandCarrousel.Slide? diapositive)
    {
        string contenu = TexteDe(element, diapositive);

        if (contenu == "")
        {
            return null;
        }

        bool policeDeTitre = element.Font == "title";
        double taille = element.Size > 0 ? element.Size : 18;
        double interligne = policeDeTitre ? 1.16 : 1.5;
        var graisseNormale = policeDeTitre ? FontWeight.SemiBold : FontWeight.Medium;

        var texte = new TextBlock
        {
            Text = contenu,
            FontSize = taille,
            LineHeight = Math.Round(taille * interligne),
            FontFamily = policeDeTitre ? Ui.Display : Ui.Body,
            FontWeight = element.Bold ? FontWeight.Bold : graisseNormale,
            FontStyle = element.Italic ? FontStyle.Italic : FontStyle.Normal,
            Foreground = Encre(element.Color),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = element.Align switch
            {
                "center" => TextAlignment.Center,
                "right" => TextAlignment.Right,
                _ => TextAlignment.Left,
            },
        };

        if (element.Lines > 0)
        {
            texte.MaxLines = element.Lines;
            texte.TextTrimming = TextTrimming.WordEllipsis;
        }

        return RendreCliquable(texte, ActionDe(element, diapositive), contenu);
    }

    Control? Image(ElementLibre element, GrandCarrousel.Slide? diapositive)
    {
        if (element.Image == "")
        {
            return null;
        }

        double largeur = element.Size > 0 ? element.Size : 240;
        var image = Ui.Picture(Session.Picture(element.Image, largeur > 640 ? 1600 : 640), Stretch.Uniform);
        image.Width = largeur;

        var cadre = new Border
        {
            CornerRadius = Ui.R(18),
            ClipToBounds = true,
            Child = image,
        };

        return RendreCliquable(cadre, ActionDe(element, diapositive), "Image");
    }

    /// <summary>Logo du jeu, ou son titre en toutes lettres s'il n'en a pas.</summary>
    Control Logo(ElementLibre element, GrandCarrousel.Slide diapositive)
    {
        double hauteur = element.Size > 0 ? element.Size : 160;
        double largeur = element.W > 0 ? element.W : 432;
        Control logo;

        if (diapositive.Game is { HasLogo: true } jeu)
        {
            logo = Ui.Picture(Session.Art(jeu, ImagesJeu.Logo, 520), Stretch.Uniform);
        }
        else
        {
            largeur = Math.Max(largeur, LargeurDuTitreSansLogo);

            logo = new TextBlock
            {
                Text = diapositive.Title,
                FontFamily = Ui.Display,
                FontWeight = FontWeight.SemiBold,
                FontSize = hauteur * .35,
                LineHeight = hauteur * .4,
                MaxLines = 2,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.WordEllipsis,
                Foreground = Encre(element.Color),
            };
        }

        logo.MaxHeight = hauteur;
        logo.MaxWidth = largeur;
        logo.VerticalAlignment = VerticalAlignment.Center;

        logo.HorizontalAlignment = element.Anchor switch
        {
            "center" => HorizontalAlignment.Center,
            "right" => HorizontalAlignment.Right,
            _ => HorizontalAlignment.Left,
        };

        AutomationProperties.SetName(logo, diapositive.Title);

        return new Panel
        {
            Height = hauteur,
            Width = largeur,
            Children = { logo },
        };
    }

    // ---------- boutons ----------
    Control? Bouton(ElementLibre element, GrandCarrousel.Slide? diapositive)
    {
        string texte = TexteDuBouton(element, diapositive);
        var auClic = ActionDe(element, diapositive);
        bool actionSansObjet = element.Action != "" && auClic is null;

        if (texte == "" || actionSansObjet)
        {
            return null;
        }

        auClic ??= () => { };
        bool styleDuTheme = element.Color == "" && element.Style is ("main" or "glass");

        return styleDuTheme ? BoutonDuTheme(element, texte, auClic) : BoutonColore(element, texte, auClic);
    }

    /// <summary>Le texte d'origine suit la situation : on joue à un jeu installé, on lit une annonce.</summary>
    string TexteDuBouton(ElementLibre element, GrandCarrousel.Slide? diapositive)
    {
        string texte = TexteDe(element, diapositive);
        bool ouvreLaDiapositive = element.Action is ActionsElementLibre.Smart or ActionsElementLibre.Open;

        if (texte != TexteOrigineDuBouton || !ouvreLaDiapositive)
        {
            return texte;
        }

        var jeu = JeuVise(element, diapositive);

        if (jeu is null)
        {
            return "Lire la suite";
        }

        return element.Action == ActionsElementLibre.Smart && Session.Games.IsInstalled(jeu.Id) ? "Jouer" : texte;
    }

    static double TailleDuBouton(ElementLibre element)
    {
        return element.Size > 0 ? element.Size : 16;
    }

    static Control BoutonDuTheme(ElementLibre element, string texte, Action auClic)
    {
        double taille = TailleDuBouton(element);
        double hauteur = Math.Round(taille * 3);
        var bouton = Ui.Button(texte, auClic, element.Style == "main");

        if (element.Style == "glass")
        {
            bouton.Classes.Add("sombre");
        }

        bouton.FontSize = taille;
        bouton.MinHeight = 0;
        bouton.Height = hauteur;
        bouton.Padding = new Thickness(Math.Round(taille * 1.5), 0);
        bouton.CornerRadius = Ui.R(hauteur / 2);

        return bouton;
    }

    Control BoutonColore(ElementLibre element, string texte, Action auClic)
    {
        double taille = TailleDuBouton(element);
        double hauteur = Math.Round(taille * 3);
        bool contourSeul = element.Style == "outline";
        var (fond, encre) = CouleursDuBouton(element, contourSeul);

        var habillage = new Border
        {
            Height = hauteur,
            Padding = new Thickness(Math.Round(taille * 1.5), 0),
            CornerRadius = Ui.R(hauteur / 2),
            Background = fond,
            BorderBrush = contourSeul ? encre : null,
            BorderThickness = new Thickness(contourSeul ? 2 : 0),
            Child = new TextBlock
            {
                Text = texte,
                FontSize = taille,
                FontWeight = FontWeight.Bold,
                Foreground = encre,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };

        return VisuelsJeu.Bare(habillage, auClic, texte);
    }

    (IBrush Fond, IBrush Encre) CouleursDuBouton(ElementLibre element, bool contourSeul)
    {
        if (contourSeul)
        {
            return (Brushes.Transparent, Encre(element.Color));
        }

        if (element.Color == "")
        {
            return (Clair, Fonce);
        }

        var couleur = element.Color switch
        {
            "sun" => Color.Parse("#ffc861"),
            "accent" => Ui.Acc.Color,
            _ => Color.TryParse(element.Color, out var choisie) ? choisie : Ui.Acc.Color,
        };

        double opacite = element.Style == "glass" ? .55 : 1;

        return (new SolidColorBrush(couleur, opacite), EstClaire(couleur) ? Fonce : Clair);
    }

    // ---------- actions ----------
    InfosJeu? JeuVise(ElementLibre element, GrandCarrousel.Slide? diapositive)
    {
        if (diapositive?.Game is { } jeu)
        {
            return jeu;
        }

        return element.Link.StartsWith("game:") ? Session.Game(element.Link["game:".Length..]) : null;
    }

    /// <summary>
    /// Ce que fait un clic, ou null si l'action n'a pas d'objet ici : « Vidéo » pour un jeu qui n'en a pas.
    /// </summary>
    Action? ActionDe(ElementLibre element, GrandCarrousel.Slide? diapositive)
    {
        if (element.Action == ActionsElementLibre.Link)
        {
            return element.Link == "" ? null : () => suivreLien(element.Link);
        }

        if (JeuVise(element, diapositive) is { } jeu)
        {
            return ActionSurJeu(element.Action, jeu);
        }

        bool ouvreLaDiapositive = element.Action is ActionsElementLibre.Smart or ActionsElementLibre.Open;

        if (
            ouvreLaDiapositive && diapositive?.Item is { Kind: TypesElementBloc.News or TypesElementBloc.Event } annonce
        )
        {
            return () => bureau.Go(new PageArticle(bureau, annonce.Id, annonce));
        }

        return null;
    }

    Action? ActionSurJeu(string action, InfosJeu jeu)
    {
        bool estInstalle = Session.Games.IsInstalled(jeu.Id);

        // Un jeu verrouillé est seulement montré : il ne se copie pas sur les PC.
        bool peutInstaller =
            !estInstalle
            && Session.CanInstall
            && Session.Online;

        return action switch
        {
            ActionsElementLibre.Smart when estInstalle => () => bureau.Play(jeu),
            ActionsElementLibre.Smart or ActionsElementLibre.Open => () => bureau.Go(new PageJeu(bureau, jeu.Id)),
            ActionsElementLibre.Play when estInstalle => () => bureau.Play(jeu),
            ActionsElementLibre.Install when peutInstaller => () => Installer(jeu),
            ActionsElementLibre.Video when jeu.HasVideo => () => bureau.OpenExtra(jeu, ImagesJeu.Video),
            ActionsElementLibre.Manual when jeu.HasManual => () => bureau.OpenExtra(jeu, ImagesJeu.Manual),
            _ => null,
        };
    }

    void Installer(InfosJeu jeu)
    {
        Session.Games.Install(jeu.Id, jeu.Title);
        Session.Notify($"Installation de {jeu.Title}…");
    }
}
