using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>Passage de chaque bloc reçu du serveur à ce qui s'affiche.</summary>
abstract partial class PageBlocs
{
    // ---------- titres ----------
    /// <summary>Titre à la même hauteur que celui d'une rangée : deux demi-blocs voisins restent alignés.</summary>
    static Control AvecTitre(BlocAffiche bloc, Control contenu)
    {
        if (bloc.Title == "")
        {
            return contenu;
        }

        var titre = Ui.Title(bloc.Title);
        titre.VerticalAlignment = VerticalAlignment.Center;
        HabillerTitre(bloc, titre);

        return Ui.Column(14, new Panel { MinHeight = 48, Children = { titre } }, contenu);
    }

    /// <summary>Applique la taille et la couleur choisies dans l'éditeur.</summary>
    static void HabillerTitre(BlocAffiche bloc, TextBlock titre)
    {
        if (bloc.TitleSize > 0)
        {
            titre.FontSize = bloc.TitleSize;
        }

        if (bloc.TextColor != "")
        {
            titre.Foreground = CouleurDeTexte(bloc.TextColor);
        }
    }

    static IBrush CouleurDeTexte(string couleur)
    {
        return couleur switch
        {
            "" => Ui.Ink,
            "soft" => Ui.Mut,
            "sun" => Ui.Sun,
            "accent" => Ui.Acc,
            _ => Color.TryParse(couleur, out _) ? Ui.Hex(couleur) : Ui.Ink,
        };
    }

    // ---------- un bloc ----------
    /// <summary>Le bloc prêt à afficher, ou null s'il est vide ou plus récent que ce launcher.</summary>
    Control? Fabriquer(BlocAffiche bloc, bool demiLargeur)
    {
        double marge = demiLargeur ? 0 : Side;

        return bloc.Kind switch
        {
            TypesBloc.Hero => CarrouselDansLaPage(bloc),
            TypesBloc.Games => Jeux(bloc, marge),
            TypesBloc.Consoles => Consoles(bloc, marge),
            TypesBloc.Platforms => RayonsParConsole(bloc),
            TypesBloc.Resume => Reprendre(bloc, marge),
            TypesBloc.Installed => JeuxInstalles(bloc, marge),
            TypesBloc.Online => PersonnesEnLigne(bloc),
            TypesBloc.Banner => Banniere(bloc, demiLargeur),
            TypesBloc.Text => Paragraphe(bloc),
            _ when bloc.Items.Count == 0 => null,
            TypesBloc.Emulators => Rangee(bloc, marge, bloc.Items.Select(CarteEmulateur)),
            TypesBloc.News => Actualites(bloc, marge),
            TypesBloc.Events => AvecTitre(bloc, new GrilleCartes(420, bloc.Items.Select(Evenement))),
            TypesBloc.Photos => Photos(bloc, marge, demiLargeur),
            TypesBloc.Videos => Videos(bloc, marge),
            TypesBloc.Files => Fichiers(bloc, marge),
            TypesBloc.Shares => Rangee(bloc, marge, bloc.Items.Select(Partage)),
            _ => null,
        };
    }

    Control Rangee(BlocAffiche bloc, double marge, IEnumerable<Control> cartes, Action? toutVoir = null)
    {
        return Shelf(bloc.Title, cartes, toutVoir, marge, titre => HabillerTitre(bloc, titre));
    }

    static int Nombre(BlocAffiche bloc, int habituel)
    {
        return bloc.Limit > 0 ? bloc.Limit : habituel;
    }

    // ---------- jeux ----------
    List<IGrouping<string, InfosJeu>> ParConsole()
    {
        return S.Catalog?.Games.GroupBy(jeu => jeu.Platform).ToList() ?? [];
    }

    Control? Jeux(BlocAffiche bloc, double marge)
    {
        var jeux = new List<(InfosJeu Jeu, string? Note)>();

        foreach (var element in bloc.Items)
        {
            if (S.Game(element.Id) is { } jeu)
            {
                jeux.Add((jeu with { Title = element.Title }, element.Text == "" ? null : element.Text));
            }
        }

        if (jeux.Count == 0)
        {
            return null;
        }

        var boites = jeux.Select(choix => GameTile(choix.Jeu, choix.Note));

        return bloc.Style switch
        {
            StylesBloc.Deck when jeux.Count > 7 => AvecTitre(
                bloc,
                Presentoir(bloc, [.. jeux.Select(choix => choix.Jeu)])
            ),
            StylesBloc.Wide => Rangee(
                bloc,
                marge,
                jeux.Select(choix => WideTile(choix.Jeu, choix.Note)),
                ToutVoir(bloc)
            ),
            StylesBloc.Grid => AvecTitre(bloc, new Etagere(boites, true)),
            _ => Rangee(bloc, marge, boites, ToutVoir(bloc)),
        };
    }

    Presentoir Presentoir(BlocAffiche bloc, List<InfosJeu> jeux)
    {
        return new Presentoir(
            S,
            jeux,
            Devant.GetValueOrDefault(bloc.Id),
            id => Devant[bloc.Id] = id,
            jeu => Shell.Go(new PageJeu(Shell, jeu.Id))
        );
    }

    Action? ToutVoir(BlocAffiche bloc)
    {
        return bloc.Source switch
        {
            SourcesBloc.Platform => () => Shell.Go(new PageStore(Shell, bloc.Param)),
            SourcesBloc.Emulator => () =>
                Shell.Go(new PageListeJeux(Shell, bloc.Title, jeu => jeu.EmulatorId == bloc.Param)),
            SourcesBloc.New or SourcesBloc.Trends when Section == "home" => () => Shell.Open("store"),
            _ => null,
        };
    }

    Control? Consoles(BlocAffiche bloc, double marge)
    {
        var consoles = ParConsole();

        if (consoles.Count == 0)
        {
            return null;
        }

        var cartes = consoles.Select(console =>
            (Control)VisuelsJeu.Console(S, console.Key, [.. console], () => Shell.Go(new PageStore(Shell, console.Key)))
        );

        Action? toutVoir = Section == "home" ? () => Shell.Open("store") : null;

        return Rangee(bloc, marge, cartes, toutVoir);
    }

    Control? RayonsParConsole(BlocAffiche bloc)
    {
        var consoles = ParConsole();

        if (consoles.Count == 0)
        {
            return null;
        }

        var rayons = consoles.Select(console =>
            Shelf(
                console.Key,
                console.Take(Nombre(bloc, 20)).Select(jeu => GameTile(jeu)),
                () => Shell.Go(new PageStore(Shell, console.Key)),
                apparence: titre => HabillerTitre(bloc, titre)
            )
        );

        return Ui.Column(Between, [.. rayons]);
    }

    Control CarteEmulateur(ElementAffiche emulateur)
    {
        var jeux = S.Catalog?.Games.Where(jeu => jeu.EmulatorId == emulateur.Id).ToList() ?? [];
        var page = () => Shell.Go(new PageListeJeux(Shell, emulateur.Title, jeu => jeu.EmulatorId == emulateur.Id));

        return VisuelsJeu.Console(S, emulateur.Title, jeux, page, jeux.FirstOrDefault()?.Platform);
    }

    // ---------- propre à chaque membre ----------
    Control? Reprendre(BlocAffiche bloc, double marge)
    {
        var parties = Recent;

        if (parties.Count == 0)
        {
            return null;
        }

        return Rangee(bloc, marge, parties.Take(Nombre(bloc, 10)).Select(jeu => WideTile(jeu)));
    }

    Control? JeuxInstalles(BlocAffiche bloc, double marge)
    {
        var installes = S.Games.InstalledGames();

        if (installes.Count > 0)
        {
            var boites = installes.OrderBy(jeu => jeu.Title).Select(jeu => GameTile(S.Game(jeu.Id)!));

            return Rangee(bloc, marge, boites, () => Shell.Open("library"));
        }

        if (S.Catalog is null)
        {
            return null;
        }

        return Ui.Column(
            18,
            Ui.Title("Aucun jeu sur ce PC"),
            Ui.Text("Choisissez un jeu dans le Store : il est copié ici avec son émulateur.", 16, Ui.Mut),
            Ui.Row(0, Ui.Button("Ouvrir le Store", () => Shell.Open("store"), true))
        );
    }

    Control PersonnesEnLigne(BlocAffiche bloc)
    {
        if (!S.Online)
        {
            return AvecTitre(bloc, Ui.Text(S.OfflineText, 16, Ui.Mut));
        }

        var autres = S.Community?.Online.Where(personne => !EstMoi(personne)).ToList() ?? [];

        if (autres.Count == 0)
        {
            return AvecTitre(bloc, Ui.Text("Personne d'autre n'est en ligne.", 16, Ui.Mut));
        }

        var cartes = autres
            .Take(Nombre(bloc, 8))
            .Select(presence =>
                Person(
                    presence.Name,
                    presence.Color,
                    presence.Avatar,
                    presence.UserId,
                    Doing(presence),
                    true,
                    PlayedBy(presence)
                )
            );

        return AvecTitre(bloc, new GrilleCartes(290, cartes));
    }

    /// <summary>Un invité n'a pas d'identifiant : il se reconnaît à son nom.</summary>
    bool EstMoi(Presence personne)
    {
        if (S.Me?.Guest == true)
        {
            return personne.Name == S.Me.Name;
        }

        return personne.UserId is not null && personne.UserId == S.Me?.Id;
    }

    // ---------- annonces, photos, vidéos et fichiers ----------
    Control Actualites(BlocAffiche bloc, double marge)
    {
        if (bloc.Style != StylesBloc.List)
        {
            return Rangee(bloc, marge, bloc.Items.Select(Actualite));
        }

        var lignes = bloc.Items.Select(annonce =>
            Flat(annonce, IconeActualite, Date(annonce), () => Shell.Go(new PageArticle(Shell, annonce.Id, annonce)))
        );

        return AvecTitre(bloc, Ui.Column(10, [.. lignes]));
    }

    Control Photos(BlocAffiche bloc, double marge, bool demiLargeur)
    {
        if (bloc.Style == StylesBloc.Mosaic)
        {
            return AvecTitre(bloc, Mosaique(bloc, demiLargeur ? 2 : 4));
        }

        return Rangee(bloc, marge, bloc.Items.Select((_, rang) => Photo(bloc, rang, 480, 270)));
    }

    Control Videos(BlocAffiche bloc, double marge)
    {
        if (bloc.Style != StylesBloc.Big)
        {
            return Rangee(bloc, marge, bloc.Items.Select(video => Video(video, false)));
        }

        var premiere = AvecTitre(bloc, Video(bloc.Items[0], true));

        if (bloc.Items.Count == 1)
        {
            return premiere;
        }

        var suivantes = bloc.Items.Skip(1).Select(video => Video(video, false));

        return Ui.Column(26, premiere, Shelf("", suivantes, null, marge));
    }

    Control Fichiers(BlocAffiche bloc, double marge)
    {
        if (bloc.Style != StylesBloc.List)
        {
            return Rangee(bloc, marge, bloc.Items.Select(fichier => ObjetFichier(bloc, fichier)));
        }

        var lignes = bloc.Items.Select(fichier =>
        {
            string icone = fichier.Type == TypesElement.Folder ? IconeDossier : IconeFichier;

            return Flat(fichier, icone, NoteDuFichier(fichier), () => Ouvrir(fichier, bloc));
        });

        return AvecTitre(bloc, Ui.Column(10, [.. lignes]));
    }

    VignetteJeu ObjetFichier(BlocAffiche bloc, ElementAffiche fichier)
    {
        var image = fichier.Image is null ? null : S.Picture(fichier.Image, 320);
        string extension = Path.GetExtension(fichier.Path ?? "").TrimStart('.').ToLowerInvariant();
        var objet = ObjetsRepertoires.Make(fichier.Look, fichier.Title, LauncherClient.VignetteJeu.U, image, extension);

        return new VignetteJeu(objet, fichier.Title, NoteDuFichier(fichier), Ui.Mut, () => Ouvrir(fichier, bloc));
    }

    static string NoteDuFichier(ElementAffiche fichier)
    {
        return fichier.Type == TypesElement.Folder ? "Dossier" : Ui.Size(fichier.Size);
    }

    // ---------- à la une ----------
    protected List<GrandCarrousel.Slide> Slides(BlocAffiche bloc)
    {
        var diapositives = new List<GrandCarrousel.Slide>();
        int maximum = Nombre(bloc, 6);

        void AjouterJeu(InfosJeu? jeu, string accroche)
        {
            bool dejaPresent = diapositives.Any(diapositive => diapositive.Id == jeu?.Id);

            if (
                jeu is null
                || dejaPresent
                || diapositives.Count >= maximum
            )
            {
                return;
            }

            diapositives.Add(new(jeu, accroche));
        }

        if (bloc.Source == SourcesBloc.Auto)
        {
            AjouterJeu(Recent.FirstOrDefault(jeu => S.Games.IsInstalled(jeu.Id)), "Reprendre votre partie");

            var installes = S
                .Games
                .InstalledGames()
                .Select(jeu => S.Game(jeu.Id)!)
                .Where(VisuelsJeu.IsWide)
                .Take(2);

            foreach (var jeu in installes)
            {
                AjouterJeu(jeu, "Prêt à jouer sur ce PC");
            }
        }
        else
        {
            maximum = Math.Max(maximum, bloc.Items.Count);
        }

        foreach (var element in bloc.Items)
        {
            if (element.Kind != TypesElementBloc.Game)
            {
                diapositives.Add(new(null, element.Kind == TypesElementBloc.News ? "Actualité" : "", element));
                continue;
            }

            if (S.Game(element.Id) is { } jeu)
            {
                AjouterJeu(jeu with { Title = element.Title }, element.Text != "" ? element.Text : "À la une");
            }
        }

        return diapositives;
    }

    /// <summary>
    /// Carrousel, avec ses éléments à la place choisie dans l'éditeur. Sans bloc : la disposition d'origine.
    /// </summary>
    protected GrandCarrousel Carousel(
        BlocAffiche? bloc,
        List<GrandCarrousel.Slide> diapositives,
        string? depart,
        Action<string> signalerAffichee
    )
    {
        return new GrandCarrousel(
            S,
            diapositives,
            bloc?.Parts ?? DispositionsOrigine.Hero(true),
            new ConstructeurElements(Shell, Hello, surImage: false, Follow),
            DispositionsOrigine.HeightOf(TypesBloc.Hero, bloc?.Height ?? 0),
            depart,
            signalerAffichee,
            jeu => Shell.Go(new PageJeu(Shell, jeu.Id))
        );
    }

    /// <summary>Carrousel placé plus bas dans la page : il s'étend jusqu'aux bords.</summary>
    Control? CarrouselDansLaPage(BlocAffiche bloc)
    {
        var diapositives = Slides(bloc);

        if (diapositives.Count == 0)
        {
            return null;
        }

        var carrousel = Carousel(bloc, diapositives, Devant.GetValueOrDefault(bloc.Id), id => Devant[bloc.Id] = id);
        carrousel.Margin = new Thickness(-Side, 0);

        return carrousel;
    }

    // ---------- bannière et texte ----------
    Control Banniere(BlocAffiche bloc, bool demiLargeur)
    {
        // Sans fond, elle est posée directement sur la page, dans les couleurs du thème.
        bool sansFond = bloc.Color == "none" && bloc.Image is null;
        var calques = new Panel();

        if (bloc.Image is not null)
        {
            calques.Children.Add(Cover(bloc.Image, demiLargeur ? 640 : 1600));
            calques.Children.Add(new Border { Background = bloc.Style == StylesBloc.Center ? Egales : Ombre });
        }

        calques.Children.Add(ElementsLibres(bloc, surImage: !sansFond));

        return new Border
        {
            Height = DispositionsOrigine.HeightOf(TypesBloc.Banner, bloc.Height),
            CornerRadius = Ui.R(sansFond ? 0 : 34),
            ClipToBounds = !sansFond,
            Background = sansFond ? null : FondDeBanniere(bloc.Color),
            Child = calques,
        };
    }

    PanneauLibre ElementsLibres(BlocAffiche bloc, bool surImage)
    {
        var dessinateur = new ConstructeurElements(Shell, Hello, surImage, Follow);
        var calque = new PanneauLibre(0);

        foreach (var element in bloc.Parts ?? [])
        {
            if (dessinateur.Build(element, null) is { } controle)
            {
                calque.Add(controle, element);
            }
        }

        return calque;
    }

    static IBrush FondDeBanniere(string couleur)
    {
        if (couleur == "" || !Color.TryParse(couleur, out var debut))
        {
            return Pente(Ambiance.Oklch(.5, .15, 25), Ambiance.Oklch(.4, .13, 340));
        }

        var fin = Color.FromRgb((byte)(debut.R * .6), (byte)(debut.G * .6), (byte)(debut.B * .6));

        return Pente(debut, fin);
    }

    static Control Paragraphe(BlocAffiche bloc)
    {
        bool estCentre = bloc.Style == StylesBloc.Center;
        var textes = new List<TextBlock>();

        if (bloc.Title != "")
        {
            var titre = Ui.Title(bloc.Title, 34);
            HabillerTitre(bloc, titre);
            textes.Add(titre);
        }

        if (bloc.Text != "")
        {
            double taille = bloc.TextSize > 0 ? bloc.TextSize : 18;

            textes.Add(
                new TextBlock
                {
                    Text = bloc.Text,
                    FontSize = taille,
                    LineHeight = Math.Round(taille * 1.65),
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = CouleurDeTexte(bloc.TextColor),
                }
            );
        }

        foreach (var texte in textes)
        {
            texte.TextAlignment = estCentre ? TextAlignment.Center : TextAlignment.Left;
        }

        var paragraphe = Ui.Column(14, [.. textes]);
        paragraphe.MaxWidth = 900;
        paragraphe.HorizontalAlignment = estCentre ? HorizontalAlignment.Center : HorizontalAlignment.Left;

        return paragraphe;
    }
}
