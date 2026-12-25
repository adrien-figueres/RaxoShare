using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

// ---------- Aurora : mur de jaquettes ----------
sealed class AccueilDefilant : Grid
{
    readonly ContexteAccueil _contexte;
    readonly DefileJaquettes _flux;
    readonly ContentControl _infos = new() { MinHeight = 178, HorizontalAlignment = HorizontalAlignment.Center };
    readonly StackPanel _vues = Ui.Row(6);
    readonly List<(string Name, List<InfosJeu> Games)> _listes;
    static int _vue;

    public AccueilDefilant(ContexteAccueil contexte)
    {
        _contexte = contexte;
        RowDefinitions = new("Auto,*,Auto");

        var miens = contexte
            .S.Games
            .InstalledGames()
            .Select(jeu => contexte.S.Game(jeu.Id))
            .OfType<InfosJeu>()
            .OrderBy(jeu => jeu.Title)
            .ToList();

        _listes =
        [
            ("À la une", contexte.Games),
            .. miens.Count > 0 ? new[] { ("Sur ce PC", mine: miens) } : [],
            .. (contexte.S.Catalog?.Games ?? [])
                .GroupBy(jeu => jeu.Platform)
                .Select(plateforme => (plateforme.Key, plateforme.OrderBy(jeu => jeu.Title).ToList())),
        ];

        _flux = new DefileJaquettes(contexte.S);
        _flux.Chosen += Afficher;
        _flux.Opened += jeu => contexte.Open(jeu);

        for (var i = 0; i < _listes.Count; i++)
        {
            var rang = i;

            _vues.Children.Add(
                Accueils.Plain(Ui.Text(_listes[i].Name, 15), () => Vue(rang), "Afficher : " + _listes[i].Name)
            );

            ((Button)_vues.Children[^1]).Padding = new(12, 6);
        }

        var rangee = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _vues,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new(30, 14, 30, 0),
        };

        _infos.Margin = new(40, 0, 40, 22);
        Children.AddRange([rangee, _flux.Cell(1), _infos.Cell(2)]);
        Vue(Math.Min(_vue, _listes.Count - 1), _vue == 0 ? contexte.First : 0);

        this.Listen(cle =>
            cle switch
            {
                Key.Left => _flux.Step(-1),
                Key.Right => _flux.Step(1),
                Key.Up => Vue(_vue - 1),
                Key.Down => Vue(_vue + 1),
                Key.Enter => _flux.Open(),
                _ => false,
            }
        );
    }

    bool Vue(int i, int position = 0)
    {
        _vue = (i + _listes.Count) % _listes.Count;

        for (var rang = 0; rang < _vues.Children.Count; rang++)
        {
            _vues.Children[rang].Opacity = rang == _vue ? 1 : .55;
        }

        _flux.Fill(_listes[_vue].Games, position);
        return true;
    }

    void Afficher(InfosJeu jeu, int position, int compte)
    {
        if (_vue == 0)
        {
            _contexte.Seen(jeu.Id);
        }

        var titre = Ui.Title(jeu.Title, 38);
        titre.TextAlignment = TextAlignment.Center;

        var faits = Ui.Text(
            $"{string.Join("   ", new[] { jeu.Platform, jeu.Year, jeu.Genre?.Split(';')[0].Trim(), _contexte.State(jeu) }.Where(valeur => !string.IsNullOrEmpty(valeur)))}      {position + 1} / {compte}",
            16,
            Ui.Mut
        );

        faits.HorizontalAlignment = HorizontalAlignment.Center;
        var actions = _contexte.Actions(jeu);
        actions.HorizontalAlignment = HorizontalAlignment.Center;
        actions.Margin = new(0, 8, 0, 0);
        _infos.Content = Ui.Column(6, titre, faits, actions);
    }
}
