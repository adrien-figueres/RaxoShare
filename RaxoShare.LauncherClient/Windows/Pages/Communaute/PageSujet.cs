using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>Messages d'un sujet, avec réponse en bas.</summary>
sealed class PageSujet(Bureau bureau, string id) : PageActualisee<ContenuSujet>(bureau, 8)
{
    readonly TextBox _reponse = ElementsForum.Editor("Votre réponse", 5000);
    readonly TextBox _modification = ElementsForum.Editor("Votre message", 5000);

    int _page = 1;
    string? _modifie;
    public override string Section => "community";

    protected override string Key() => base.Key() + _modifie;

    protected override Task<ContenuSujet> Fetch() => S.Server.TopicAsync(id, _page);

    protected override Control Show(ContenuSujet d)
    {
        var outils = Ui.Row(10, ElementsForum.Small("Retour", Shell.Back));

        if (d.CanModerate)
        {
            void Definir(ModificationSujet modification) =>
                Shell.Run(async () =>
                {
                    await S.Server.EditTopicAsync(id, modification);
                    Reload();
                });

            outils.Children.Add(
                ElementsForum.Small(d.Topic.Pinned ? "Désépingler" : "Épingler", () =>
                    Definir(new(Pinned: !d.Topic.Pinned))
                )
            );

            var verrou = d.Topic.Locked ? "Rouvrir" : "Fermer";
            outils.Children.Add(ElementsForum.Small(verrou, () => Definir(new(Locked: !d.Topic.Locked))));
        }

        var corps = Ui.Column(
            28,
            outils,
            Ui.Column(
                8,
                Ui.Title(d.Topic.Title, 44),
                Ui.Text($"{d.ForumName}, {Ui.Plural(d.Topic.Posts, "message", "messages")}", 16, Ui.Mut)
            ),
            Ui.Column(16, [.. d.Posts.Select((message, i) => AfficherMessage(d, message, d.Page == 1 && i == 0))]),
            ElementsForum.Pager(d.Page, d.Pages, page =>
            {
                _page = page;
                Reload();
            })
        );

        if (d.CanReply)
        {
            corps.Children.Add(
                Ui.Card(
                    Ui.Column(16, Ui.Title("Répondre"), Keep(_reponse), Ui.Row(0, Ui.Button("Publier", Repondre, true)))
                )
            );
        }
        else
        {
            string raison;

            if (d.Topic.Locked)
            {
                raison = "Ce sujet est fermé.";
            }
            else if (S.Me?.Guest == true)
            {
                raison = "Créez un compte pour répondre.";
            }
            else
            {
                raison = "";
            }

            corps.Children.Add(Ui.Text(raison, 16, Ui.Mut));
        }

        corps.MaxWidth = 1060;
        corps.HorizontalAlignment = HorizontalAlignment.Stretch;
        return corps;
    }

    Control AfficherMessage(ContenuSujet contenu, MessageForum message, bool premier)
    {
        var face = Ui.Avatar(S, message.Author.Name, message.Author.Color, message.Author.Avatar, 58);
        face.VerticalAlignment = VerticalAlignment.Top;

        if (message.Author.Id is { } auteur)
        {
            face = VisuelsJeu.Bare(
                face,
                () => Shell.Go(new PageProfil(Shell, auteur)),
                "Profil de " + message.Author.Name
            );
        }

        face.VerticalAlignment = VerticalAlignment.Top;

        var nom = Ui.Row(
            12,
            Ui.Text(message.Author.Name, 18, null, true),
            Ui.Badge(message.Author.Role, message.Author.Badge, 14),
            Ui.Text(Ui.When(message.Date) + (message.Edited ? ", modifié" : ""), 14, Ui.Mut)
        );

        foreach (var controle in nom.Children)
        {
            controle.VerticalAlignment = VerticalAlignment.Center;
        }

        Control texte;

        if (_modifie == message.Id)
        {
            texte = Ui.Column(
                14,
                Keep(_modification),
                Ui.Row(
                    10,
                    Ui.Button(
                        "Enregistrer",
                        () =>
                            Shell.Run(async () =>
                            {
                                await S.Server.EditPostAsync(message.Id, _modification.Text ?? "");
                                _modifie = null;
                                Reload();
                            }),
                        true
                    ),
                    Ui.Button("Annuler", () =>
                    {
                        _modifie = null;
                        Update();
                    })
                )
            );
        }
        else
        {
            texte = new SelectableTextBlock
            {
                Text = message.Text,
                FontSize = 17,
                LineHeight = 28,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Ui.Ink,
            };
        }

        Control? boutonModifier;

        if (message.CanEdit && _modifie != message.Id)
        {
            boutonModifier = ElementsForum.Small("Modifier", () =>
            {
                _modification.Text = message.Text;
                _modifie = message.Id;
                Update();
                _modification.Focus();
            });
        }
        else
        {
            boutonModifier = null;
        }

        Control? boutonSupprimer;

        if (message.CanDelete)
        {
            boutonSupprimer = ElementsForum.Confirm(
                "Supprimer",
                premier ? "Supprimer ce sujet et ses réponses ?" : "Supprimer ce message ?",
                () =>
                    Shell.Run(async () =>
                    {
                        await S.Server.DeletePostAsync(message.Id);

                        if (premier)
                        {
                            Shell.Back();
                        }
                        else
                        {
                            Reload();
                        }
                    })
            );
        }
        else
        {
            boutonSupprimer = null;
        }

        Control? boutonSignaler;

        if (
            !message.Mine
            && message.Author.Id is not null
            && S.Me is { Guest: false }
        )
        {
            boutonSignaler = ElementsForum.Report(Shell, TypesSignalement.Post, message.Id);
        }
        else
        {
            boutonSignaler = null;
        }

        var outils = Ui.Row(8, boutonModifier, boutonSupprimer, boutonSignaler);

        var contenuCourant = Ui.Column(12, nom, texte, outils.Children.Count > 0 ? outils : null);
        Grid.SetColumn(contenuCourant, 1);

        return new Border
        {
            Background = message.Mine ? Ui.Veil(.15) : Ui.Panel,
            CornerRadius = Ui.R(28),
            Padding = new(26, 24),
            Child = new Grid
            {
                ColumnDefinitions = new("Auto,*"),
                ColumnSpacing = 22,
                Children = { face, contenuCourant },
            },
        };
    }

    void Repondre() =>
        Shell.Run(async () =>
        {
            await S.Server.ReplyAsync(id, _reponse.Text ?? "");
            _reponse.Text = "";
            _page = 0; // la réponse est sur la dernière page
            Reload();
        });
}
