using Avalonia.Controls;
using Avalonia.Layout;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Succès RetroAchievements d'un jeu, sur sa fiche. Reste invisible si le site ne connaît pas le jeu.
/// </summary>
sealed class SectionSucces : Decorator
{
    const int Premier = 12;
    readonly Bureau _bureau;
    JeuRetro? _jeu;
    bool _tous;

    public SectionSucces(Bureau bureau, InfosJeu jeu)
    {
        _bureau = bureau;
        IsVisible = false;
        Charger(jeu);
    }

    async void Charger(InfosJeu jeu)
    {
        _jeu = await _bureau.Session.Retro(jeu);

        if (_jeu is { Achievements.Count: > 0 })
        {
            IsVisible = true;
            Afficher();
        }
    }

    void Afficher()
    {
        var jeu = _jeu!;
        var gagnes = jeu.Achievements.Where(succes => succes.Earned is not null).ToList();

        var barre = new ProgressBar
        {
            Maximum = jeu.Achievements.Count,
            Value = gagnes.Count,
            Width = 320,
            Height = 10,
            HorizontalAlignment = HorizontalAlignment.Left,
        };

        Control entete;

        if (jeu.User is null)
        {
            entete = Ui.Row(
                18,
                Ui.Button("Lier mon compte", () => _bureau.Go(new PageServices(_bureau))),
                CentrerVerticalement(
                    Ui.Text(
                        $"{Ui.Plural(jeu.Achievements.Count, "succès", "succès")} à débloquer. Liez votre compte RetroAchievements pour voir les vôtres.",
                        16,
                        Ui.Mut
                    )
                )
            );
        }
        else
        {
            entete = (Control)
                Ui.Column(
                    10,
                    Ui.Text(
                        $"{gagnes.Count} sur {jeu.Achievements.Count} débloqués, {gagnes.Sum(succes => succes.Points)} points sur {jeu.Achievements.Sum(succes => succes.Points)}",
                        16,
                        Ui.Mut,
                        true
                    ),
                    barre
                );
        }

        var liste = _tous ? jeu.Achievements : [.. jeu.Achievements.Take(Premier)];

        Control? boutonTout;

        if (jeu.Achievements.Count > Premier)
        {
            boutonTout = Ui.Row(0, Ui.Button(_tous ? "Réduire" : $"Voir les {jeu.Achievements.Count} succès", () =>
                {
                    _tous = !_tous;
                    Afficher();
                }));
        }
        else
        {
            boutonTout = null;
        }

        Child = Ui.Column(
            24,
            Ui.Title("Succès RetroAchievements"),
            entete,
            new GrilleCartes(380, liste.Select(Carte), 16),
            boutonTout
        );
    }

    static T CentrerVerticalement<T>(T controle)
        where T : Control
    {
        controle.VerticalAlignment = VerticalAlignment.Center;
        return controle;
    }

    Control Carte(SuccesRetro succes)
    {
        string nom;

        if (succes.Badge == "")
        {
            nom = "";
        }
        else if (succes.Earned is null)
        {
            nom = succes.Badge + "_lock";
        }
        else
        {
            nom = succes.Badge;
        }

        var badge = new Border
        {
            Width = 64,
            Height = 64,
            CornerRadius = Ui.R(16),
            ClipToBounds = true,
            Background = Ui.Shade,
            VerticalAlignment = VerticalAlignment.Top,
            Child = nom == "" ? null : Ui.Picture(_bureau.Session.RetroBadge(nom)),
        };

        string points;

        if (succes.Earned is { } date)
        {
            points = $"{succes.Points} points, obtenu {Ui.When(date)}{(succes.Hardcore ? " (hardcore)" : "")}";
        }
        else
        {
            points = $"{succes.Points} points";
        }

        var texte = Ui.Column(
            3,
            Ui.Text(succes.Title, 16, null, true),
            Ui.Text(succes.Description, 14, Ui.Mut),
            Ui.Text(points, 14, succes.Earned is null ? Ui.Mut : Ui.Ok, true)
        );

        Grid.SetColumn(texte, 1);

        return new Border
        {
            CornerRadius = Ui.R(22),
            Background = Ui.Panel,
            Padding = new(18),
            Child = new Grid
            {
                ColumnDefinitions = new("Auto,*"),
                ColumnSpacing = 16,
                Children = { badge, texte },
            },
        };
    }
}
