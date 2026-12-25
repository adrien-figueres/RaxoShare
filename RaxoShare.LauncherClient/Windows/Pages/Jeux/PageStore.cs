using Avalonia.Controls;
using Avalonia.Layout;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

sealed class PageStore(Bureau bureau, string? plateforme = null) : PageBlocs(bureau)
{
    readonly TextBox _recherche = new()
    {
        PlaceholderText = "Rechercher un jeu",
        Width = 380,
        MinHeight = 50,
        CornerRadius = Ui.R(25),
        Padding = new(24, 0),
        VerticalContentAlignment = VerticalAlignment.Center,
    };

    readonly Decorator _resultats = new(); // un Decorator ne rogne pas : les étagères vont jusqu'aux bords
    static string? _devant;
    string? _plateforme = plateforme;
    bool _relie;
    public override string Section => "store";
    protected override List<BlocAffiche>? Blocks => S.Vitrine?.Store;
    bool Personnel => Blocks?.Any(bloc => bloc.Kind is TypesBloc.Resume or TypesBloc.Hero) == true;

    protected override void Tick()
    {
        base.Tick();

        if (Personnel)
        {
            LoadRecent();
        }
    }

    protected override string Key() =>
        $"{S.Vitrine?.Version}|{RecentStamp}|{(Blocks?.Any(bloc => bloc.Kind == TypesBloc.Online) == true ? string.Join(',', S.Community?.Online ?? []) : "")}|{S.Catalog?.GetHashCode()}|{S.OfflineText}|{Installed}|{string.Join(',', S.Community?.Games.Take(12).Select(statistiques => statistiques.GameId) ?? [])}";

    protected override Control Build()
    {
        if (!_relie)
        {
            _recherche.TextChanged += (_, _) => Afficher();
            _relie = true;
        }

        (_recherche.Parent as Panel)?.Children.Remove(_recherche);

        if (_resultats.Parent is Panel ancien)
        {
            ancien.Children.Remove(_resultats);
        }

        var entete = new DockPanel { Children = { _recherche, Ui.Title("Store", 50) } };
        DockPanel.SetDock(_recherche, Dock.Right);
        Afficher();
        return Ui.Column(26, entete, _resultats);
    }

    void Afficher()
    {
        if (S.Catalog is not { } catalogue)
        {
            string message;

            if (S.Online || S.Agent.Connecting)
            {
                message = "Chargement du catalogue…";
            }
            else
            {
                message = "Le Store a besoin du serveur, qui est injoignable pour le moment.";
            }

            _resultats.Child = Ui.Text(message, 16, Ui.Mut);

            return;
        }

        var recherche = _recherche.Text?.Trim() ?? "";
        var plateformes = catalogue.Games.GroupBy(jeu => jeu.Platform).ToList();

        var pastilles = Ui.Wrap(
            10,
            [
                Pastille("Tout", null),
                .. plateformes.Select(plateformeCourante => Pastille(plateformeCourante.Key, plateformeCourante.Key)),
            ]
        );

        var corps = Ui.Column(recherche == "" && _plateforme is null ? Between : 34, pastilles);

        if (recherche != "" || _plateforme is not null)
        {
            Ambiance.Rest();

            var liste = catalogue
                .Games.Where(jeu =>
                    (_plateforme is null || jeu.Platform == _plateforme)
                    && jeu.Title.Contains(recherche, StringComparison.CurrentCultureIgnoreCase)
                )
                .ToList();

            Control resultats;

            if (liste.Count == 0)
            {
                resultats = Ui.Text("Aucun jeu ne correspond.", 16, Ui.Mut);
            }
            else
            {
                resultats = new Etagere(liste.Select(jeu => GameTile(jeu)), true);
            }

            corps.Children.Add(resultats);
        }
        else if (Blocks is { } blocs)
        {
            Reset();

            // Sans présentoir ni carrousel, la couleur est celle du profil.
            if (!blocs.Any(bloc => bloc.Kind == TypesBloc.Hero || bloc.Style == StylesBloc.Deck))
            {
                Ambiance.Rest();
            }

            corps.Children.AddRange(Body(blocs));

            // Le halo du présentoir remonte sous les consoles.
            if (corps.Children.Count > 1 && corps.Children[1] is Presentoir presentoir)
            {
                presentoir.Margin = new(0, -Between + 8, 0, 0);
            }
        }
        else
        {
            var devant = ByDate
                .Where(jeu => jeu.HasCover)
                .Take(15)
                .ToList();

            if (devant.Count > 7)
            {
                corps.Children.Add(
                    new Presentoir(S, devant, _devant, id => _devant = id, jeu => Shell.Go(new PageJeu(Shell, jeu.Id)))
                    {
                        Margin = new(0, -Between + 8, 0, 0),
                    }
                );
            }

            corps.Children.Add(
                Shelf(
                    "Par console",
                    plateformes.Select(plateformeCourante =>
                        (Control)VisuelsJeu.Console(S, plateformeCourante.Key, [.. plateformeCourante], () =>
                            {
                                _plateforme = plateformeCourante.Key;
                                Afficher();
                            })
                    )
                )
            );

            var populaires = S.Community?.Games
                .Select(statistiques =>
                    (Stat: statistiques, Game: catalogue.Games.FirstOrDefault(jeu => jeu.Id == statistiques.GameId))
                )
                .Where(populaire => populaire.Game is not null)
                .Take(12)
                .ToList()
                ?? [];

            if (populaires.Count > 0)
            {
                corps.Children.Add(
                    Shelf(
                        "Les plus joués ici",
                        populaires.Select(populaire =>
                            GameTile(populaire.Game!, $"{Ui.Time(populaire.Stat.Seconds)} de jeu")
                        )
                    )
                );
            }

            var scenes = ByDate
                .Where(jeu => jeu.HasBackdrop)
                .Take(14)
                .ToList();

            if (scenes.Count > 2)
            {
                corps.Children.Add(Shelf("En images", scenes.Select(jeu => WideTile(jeu))));
            }

            foreach (var plateformeVoulue in plateformes)
            {
                corps.Children.Add(
                    Shelf(plateformeVoulue.Key, plateformeVoulue.Take(20).Select(jeu => GameTile(jeu)), () =>
                    {
                        _plateforme = plateformeVoulue.Key;
                        Afficher();
                    })
                );
            }
        }

        _resultats.Child = corps;
    }

    Control Pastille(string texte, string? valeur)
    {
        var bouton = Ui.Button(texte, () =>
        {
            _plateforme = valeur;
            Afficher();
        });

        bouton.Classes.Set("choisi", _plateforme == valeur);
        bouton.MinHeight = 44;
        bouton.Padding = new(20, 4);
        bouton.CornerRadius = Ui.R(22);
        return bouton;
    }
}
