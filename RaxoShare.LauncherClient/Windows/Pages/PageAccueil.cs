using Avalonia.Controls;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

sealed class PageAccueil(Bureau bureau) : PageBlocs(bureau)
{
    public override string Section => "home";

    // Un accueil plein écran n'est reconstruit que si ses jeux changent : sinon, il perdrait le fil de la navigation.
    protected override string Key()
    {
        if (ThemeLauncher.Current.Home is not (TypeAccueil.Hero or TypeAccueil.Shelves) && S.Catalog is not null)
        {
            return $"{Installed}|{S.Me?.Name}|{S.Me?.Unread}|{S.Online}|{S.Catalog.GetHashCode()}|{RecentStamp}|{S.Community?.Members.Count}|{string.Join(',', Choisi.Select(jeu => jeu.Id))}";
        }

        return $"{Installed}|{S.Me?.Name}|{S.Online}|{S.OfflineText}|{S.Catalog?.GetHashCode()}|{S.ProfileVersion}|{RecentStamp}|{S.Vitrine?.Version}|"
            + string.Join(',', S.Community?.Online.Select(presence => presence.ToString()) ?? []);
    }

    static string? _diapositive; // gardé d'une visite à l'autre
    protected override List<BlocAffiche>? Blocks => S.Vitrine?.Home;

    protected override void Tick()
    {
        base.Tick();
        LoadRecent();
    }

    /// <summary>
    /// Accueil composé dans le backoffice. Un premier bloc « À la une » occupe tout le haut de la page.
    /// </summary>
    Control Composer(List<BlocAffiche> blocs)
    {
        Reset();
        var page = Ui.Column(Between);

        if (ThemeLauncher.Current.Home != TypeAccueil.Hero)
        {
            // Les thèmes sans carrousel s'en passent, sauf si l'administrateur en a choisi le contenu.
            blocs = [.. blocs.Where(bloc => !EstCarrouselOrdinaire(bloc))];
        }

        if (blocs is [{ Kind: TypesBloc.Hero } premier, ..] && Slides(premier) is { Count: > 0 } diapositives)
        {
            Banner = Carousel(premier, diapositives, _diapositive, id => _diapositive = id);
            blocs = [.. blocs.Skip(1)];
        }

        if (Banner is null)
        {
            page.Children.Add(Ui.Title(Hello, 50));
            Ambiance.Rest();
        }

        page.Children.AddRange(Body(blocs));

        return page;
    }

    static bool EstCarrouselOrdinaire(BlocAffiche bloc)
    {
        return bloc is { Kind: TypesBloc.Hero, Source: SourcesBloc.Auto, Arranged: false };
    }

    /// <summary>Jeux que l'administrateur a choisi de mettre à la une.</summary>
    List<InfosJeu> Choisi =>
        Blocks
            ?.FirstOrDefault(bloc => bloc.Kind == TypesBloc.Hero && bloc.Source != SourcesBloc.Auto)
            ?.Items
            .Select(element => S.Game(element.Id))
            .OfType<InfosJeu>()
            .ToList()
        ?? [];

    /// <summary>
    /// Jeux mis en avant par les accueils plein écran : le choix de l'administrateur, les parties en cours, ce PC, les
    /// plus joués, puis les nouveautés.
    /// </summary>
    List<InfosJeu> EnVedette() =>
        [
            .. Choisi
                .Concat(Recent.Take(6))
                .Concat(
                    S.Games
                        .InstalledGames()
                        .Select(jeu => S.Game(jeu.Id))
                        .OfType<InfosJeu>()
                )
                .Concat(
                    (S.Community?.Games.Take(8) ?? [])
                        .Select(statistiques => S.Game(statistiques.GameId))
                        .OfType<InfosJeu>()
                )
                .Concat(ByDate.Where(jeu => jeu.HasCover))
                .Concat(ByDate)
                .DistinctBy(jeu => jeu.Id)
                .Take(24),
        ];

    protected override Control Build()
    {
        if (
            ThemeLauncher.Current.Home is not (TypeAccueil.Hero or TypeAccueil.Shelves)
            && EnVedette() is { Count: > 0 } enVedette
        )
        {
            Full = Accueils.Build(new(Shell, S, enVedette, Hello, _diapositive, id => _diapositive = id));
            return Full;
        }

        // Sans catalogue, les blocs de jeux seraient vides : la page d'origine sait quoi dire.
        if (Blocks is { } blocs && S.Catalog is not null)
        {
            return Composer(blocs);
        }

        var installes = S.Games.InstalledGames();
        var recents = Recent;
        var diapositives = new List<(InfosJeu Game, string Kick)>();

        void Ajouter(InfosJeu? jeu, string accroche)
        {
            if (
                jeu is not null
                && diapositives.Count < 6
                && diapositives.All(vedette => vedette.Game.Id != jeu.Id)
            )
            {
                diapositives.Add((jeu, accroche));
            }
        }

        Ajouter(recents.FirstOrDefault(jeu => S.Games.IsInstalled(jeu.Id)), "Reprendre votre partie");

        foreach (
            var jeuCourant in installes
                .Select(jeu => S.Game(jeu.Id)!)
                .Where(VisuelsJeu.IsWide)
                .Take(2)
        )
        {
            Ajouter(jeuCourant, "Prêt à jouer sur ce PC");
        }

        foreach (var statistiques in S.Community?.Games.Take(6) ?? [])
        {
            if (
                S.Game(statistiques.GameId) is { } jeu
                && VisuelsJeu.IsWide(jeu)
                && diapositives.Count < 4
            )
            {
                Ajouter(jeu, "Populaire sur ce serveur");
            }
        }

        foreach (var jeuVoulu in ByDate.Where(VisuelsJeu.IsWide))
        {
            Ajouter(jeuVoulu, "Nouveau dans le Store");
        }

        var texte = Hello;
        var corps = Ui.Column(Between);

        if (diapositives.Count == 0 || ThemeLauncher.Current.Home != TypeAccueil.Hero)
        {
            corps.Children.Add(Ui.Title(texte, 50));
            Ambiance.Rest();
        }
        else
        {
            Banner = Carousel(
                null,
                [.. diapositives.Select(vedette => new GrandCarrousel.Slide(vedette.Game, vedette.Kick))],
                _diapositive,
                id => _diapositive = id
            );
        }

        if (recents.Count > 1)
        {
            corps.Children.Add(Shelf("Reprendre", recents.Take(10).Select(jeu => WideTile(jeu))));
        }

        if (installes.Count > 0)
        {
            corps.Children.Add(
                Shelf("Sur ce PC", installes.OrderBy(jeu => jeu.Title).Select(jeu => GameTile(S.Game(jeu.Id)!)), () =>
                    Shell.Open("library")
                )
            );
        }
        else if (S.Catalog is not null)
        {
            corps.Children.Add(
                Ui.Column(
                    18,
                    Ui.Title("Aucun jeu sur ce PC"),
                    Ui.Text("Choisissez un jeu dans le Store : il est copié ici avec son émulateur.", 16, Ui.Mut),
                    Ui.Row(0, Ui.Button("Ouvrir le Store", () => Shell.Open("store"), true))
                )
            );
        }

        if (S.Catalog is not null)
        {
            corps.Children.Add(
                Shelf("Derniers ajouts", ByDate.Take(14).Select(jeu => GameTile(jeu)), () => Shell.Open("store"))
            );
        }

        var autres = S.Community?.Online.Where(presence => presence.UserId is null || presence.UserId != S.Me?.Id)
            .ToList()
            ?? [];

        if (S.Me?.Guest == true)
        {
            autres.RemoveAll(presence => presence.Name == S.Me.Name);
        }

        Control presents;

        if (!S.Online)
        {
            presents = Ui.Text(S.OfflineText, 16, Ui.Mut);
        }
        else if (autres.Count == 0)
        {
            presents = Ui.Text("Personne d'autre n'est en ligne.", 16, Ui.Mut);
        }
        else
        {
            presents = new GrilleCartes(
                290,
                autres
                    .Take(8)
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
                    )
            );
        }

        corps.Children.Add(Part("En ligne maintenant", presents));

        return corps;
    }
}
