using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>Sujets d'un forum.</summary>
sealed class PageForum(Bureau bureau, string id) : PageActualisee<ListeSujets>(bureau, 15)
{
    readonly TextBox _titre = new()
    {
        PlaceholderText = "Titre du sujet",
        MaxLength = 100,
        MinHeight = 52,
        VerticalContentAlignment = VerticalAlignment.Center,
    };

    readonly TextBox _texte = ElementsForum.Editor("Votre message", 5000);

    int _page = 1;
    bool _ecritureEnCours;
    public override string Section => "community";

    protected override string Key() => base.Key() + _ecritureEnCours;

    protected override Task<ListeSujets> Fetch() => S.Server.TopicsAsync(id, _page);

    protected override Control Show(ListeSujets d)
    {
        var entete = new DockPanel { LastChildFill = true };

        if (d.Forum.CanCreate && !_ecritureEnCours)
        {
            var creer = Ui.Button(
                "Nouveau sujet",
                () =>
                {
                    _ecritureEnCours = true;
                    Update();
                    _titre.Focus();
                },
                true
            );

            creer.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(creer, Dock.Right);
            entete.Children.Add(creer);
        }

        entete.Children.Add(Ui.Column(8, Ui.Title(d.Forum.Name, 50), Ui.Text(d.Forum.Description, 17, Ui.Mut)));
        var corps = Ui.Column(30, Back(), entete);

        if (_ecritureEnCours)
        {
            corps.Children.Add(
                Ui.Card(
                    Ui.Column(
                        16,
                        Ui.Title("Nouveau sujet"),
                        Keep(_titre),
                        Keep(_texte),
                        Ui.Row(12, Ui.Button("Publier", Publier, true), Ui.Button("Annuler", () =>
                            {
                                _ecritureEnCours = false;
                                Update();
                            }))
                    )
                )
            );
        }

        if (d.Topics.Count == 0)
        {
            corps.Children.Add(Ui.Text("Aucun sujet pour l'instant.", 17, Ui.Mut));
        }

        corps.Children.Add(Ui.Column(14, [.. d.Topics.Select(Sujet)]));

        corps.Children.Add(ElementsForum.Pager(d.Page, d.Pages, page =>
            {
                _page = page;
                Reload();
            }));

        corps.MaxWidth = 1180;
        return corps;
    }

    Control Sujet(InfosSujet sujet)
    {
        var note = $"{sujet.Author.Name}, dernier message de {sujet.LastAuthor} {Ui.When(sujet.LastDate)}";

        var titre = Ui.Row(
            12,
            sujet.Pinned ? Badge("Épinglé", Ui.Sun) : null,
            sujet.Locked ? Badge("Fermé", Ui.Mut) : null,
            ElementsForum.Line(sujet.Title, 19, Ui.Ink, true)
        );

        var texte = Ui.Column(4, titre, ElementsForum.Line(note, 14, Ui.Mut));
        texte.VerticalAlignment = VerticalAlignment.Center;

        var compte = Ui.Column(
            0,
            Ui.Title((sujet.Posts - 1).ToString(), 25),
            Ui.Text(sujet.Posts < 3 ? "réponse" : "réponses", 13, Ui.Mut)
        );

        foreach (var controle in compte.Children)
        {
            controle.HorizontalAlignment = HorizontalAlignment.Center;
        }

        compte.VerticalAlignment = VerticalAlignment.Center;

        var grille = new Grid
        {
            ColumnDefinitions = new("Auto,*,90"),
            ColumnSpacing = 20,
            Children = { Ui.Avatar(S, sujet.Author.Name, sujet.Author.Color, sujet.Author.Avatar, 54), texte, compte },
        };

        Grid.SetColumn(texte, 1);
        Grid.SetColumn(compte, 2);

        return VisuelsJeu.Bare(
            new Border
            {
                Child = grille,
                Padding = new(24, 18),
                CornerRadius = Ui.R(26),
                Background = Ui.Panel,
            },
            () => Shell.Go(new PageSujet(Shell, sujet.Id)),
            sujet.Title
        );
    }

    static Border Badge(string texte, IBrush couleur) =>
        new()
        {
            Child = Ui.Text(texte, 13, couleur, true),
            Background = Ui.Shade,
            CornerRadius = Ui.R(12),
            Padding = new(11, 3),
            VerticalAlignment = VerticalAlignment.Center,
        };

    void Publier() =>
        Shell.Run(async () =>
        {
            var sujet = await S.Server.CreateTopicAsync(id, new(_titre.Text ?? "", _texte.Text ?? ""));
            _titre.Text = "";
            _texte.Text = "";
            _ecritureEnCours = false;
            Reload();
            Shell.Go(new PageSujet(Shell, sujet.Id));
        });
}
