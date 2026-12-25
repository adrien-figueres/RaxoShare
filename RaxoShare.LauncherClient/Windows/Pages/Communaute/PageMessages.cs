using Avalonia.Controls;
using Avalonia.Layout;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>Conversations privées, et membres à qui écrire.</summary>
sealed class PageMessages(Bureau bureau) : PageActualisee<List<InfosConversation>>(bureau, 6)
{
    public override string Section => "messages";

    protected override string Key() =>
        base.Key()
        + string.Join(',', S.Community?.Members.Select(membre => membre.Id + membre.Name + membre.Online) ?? [])
        + S.Me?.Guest;

    protected override Task<List<InfosConversation>> Fetch() =>
        S.Me?.Guest == true ? Task.FromResult(new List<InfosConversation>()) : S.Server.ConversationsAsync();

    protected override Control Show(List<InfosConversation> list)
    {
        var corps = Ui.Column(Between, Ui.Title("Messages", 50));

        if (S.Me?.Guest == true)
        {
            corps.Children.Add(
                Ui.Column(
                    20,
                    Ui.Text("Les messages sont réservés aux comptes.", 17, Ui.Mut),
                    Ui.Row(0, Ui.Button("Créer un compte ou se connecter", Shell.SwitchUser, true))
                )
            );

            return corps;
        }

        var enLigne = S.Community?.Members
            .Where(membre => membre.Online)
            .Select(membre => membre.Id)
            .ToHashSet()
            ?? [];

        if (list.Count > 0)
        {
            corps.Children.Add(
                Ui.Column(
                    14,
                    [
                        .. list.Select(conversation =>
                        {
                            var nonLusCourants = conversation.Unread > 0;

                            var texte = Ui.Column(
                                4,
                                ElementsForum.Line(conversation.With.Name, 19, Ui.Ink, true),
                                ElementsForum.Line(
                                    (conversation.LastMine ? "Vous : " : "") + conversation.LastText,
                                    16,
                                    nonLusCourants ? Ui.Ink : Ui.Mut,
                                    nonLusCourants
                                )
                            );

                            texte.VerticalAlignment = VerticalAlignment.Center;

                            Control? nonLus;

                            if (nonLusCourants)
                            {
                                nonLus = new Border
                                {
                                    Background = Ui.Acc,
                                    CornerRadius = Ui.R(13),
                                    MinWidth = 26,
                                    Padding = new(8, 3),
                                    HorizontalAlignment = HorizontalAlignment.Right,
                                    Child = Ui.Text(conversation.Unread.ToString(), 14, Ui.AccInk, true),
                                };
                            }
                            else
                            {
                                nonLus = null;
                            }

                            var fin = Ui.Column(6, Ui.Text(Ui.When(conversation.Date), 14, Ui.Mut), nonLus);

                            fin.VerticalAlignment = VerticalAlignment.Center;

                            var grille = new Grid
                            {
                                ColumnDefinitions = new("Auto,*,Auto"),
                                ColumnSpacing = 20,
                                Children =
                                {
                                    Ui.Avatar(
                                        S,
                                        conversation.With.Name,
                                        conversation.With.Color,
                                        conversation.With.Avatar,
                                        60
                                    ),
                                    texte,
                                    fin,
                                },
                            };

                            Grid.SetColumn(texte, 1);
                            Grid.SetColumn(fin, 2);

                            return (Control)
                                VisuelsJeu.Bare(
                                    new Border
                                    {
                                        Child = grille,
                                        Padding = new(24, 18),
                                        CornerRadius = Ui.R(28),
                                        Background = nonLusCourants ? Ui.Veil(.15) : Ui.Panel,
                                    },
                                    () => Ouvrir(conversation.With.Id),
                                    "Conversation avec " + conversation.With.Name
                                );
                        }),
                    ]
                )
            );
        }
        else
        {
            corps.Children.Add(Ui.Text("Aucune conversation. Choisissez un membre pour lui écrire.", 17, Ui.Mut));
        }

        var autres = S.Community?.Members.Where(membre =>
                membre.Id != S.Me?.Id && list.All(conversation => conversation.With.Id != membre.Id)
            )
            .ToList()
            ?? [];

        if (autres.Count > 0)
        {
            corps.Children.Add(
                Part(
                    "Écrire à",
                    new GrilleCartes(
                        290,
                        autres.Select(membre =>
                        {
                            var carte = Person(
                                membre.Name,
                                membre.Color,
                                membre.Avatar,
                                null,
                                enLigne.Contains(membre.Id) ? "En ligne" : "Hors ligne",
                                membre.Online
                            );

                            return (Control)VisuelsJeu.Bare(carte, () => Ouvrir(membre.Id), "Écrire à " + membre.Name);
                        })
                    )
                )
            );
        }

        return corps;
    }

    void Ouvrir(string? id)
    {
        if (id is not null)
        {
            Shell.Go(new PageConversation(Shell, id));
        }
    }
}
