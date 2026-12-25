using Avalonia.Controls;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

sealed class PageCommunaute(Bureau bureau) : Page(bureau)
{
    public override string Section => "community";

    protected override string Key()
    {
        var membres = "";

        if (S.Community is { } communaute)
        {
            membres = string.Join(',', communaute.Online) + string.Join(',', communaute.Members);
        }

        return membres + string.Join(',', _forums ?? []) + S.Me?.Forums + S.Me?.Id;
    }

    List<InfosForum>? _forums;
    DateTime _suivant;

    protected override void Tick()
    {
        if (DateTime.UtcNow < _suivant || S.Me?.Forums != true)
        {
            return;
        }

        _suivant = DateTime.UtcNow.AddSeconds(15);
        Charger();
    }

    async void Charger()
    {
        try
        {
            _forums = await S.Server.ForumsAsync();
            Update();
        }
        catch (Exception)
        {
            // nouvel essai au prochain passage
        }
    }

    protected override Control Build()
    {
        Ambiance.Rest();
        var corps = Ui.Column(Between, Ui.Title("Communauté", 50));

        if (S.Community is not { } communaute)
        {
            corps.Children.Add(Ui.Text(S.Online ? "Chargement…" : "Serveur injoignable.", 16, Ui.Mut));
            return corps;
        }

        if (_forums is { Count: > 0 } forums && S.Me?.Forums == true)
        {
            corps.Children.Add(
                Part("Forums", new GrilleCartes(380, forums.Select((forum, i) => ElementsForum.Forum(Shell, forum, i))))
            );
        }

        Control presents;

        if (communaute.Online.Count == 0)
        {
            presents = Ui.Text("Personne n'est visible en ligne.", 16, Ui.Mut);
        }
        else
        {
            presents = new GrilleCartes(
                290,
                communaute.Online.Select(presence =>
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

        corps.Children.Add(Part("En ligne", presents));

        var autres = communaute.Members.Where(membre => membre.Id != S.Me?.Id).ToList();

        if (autres.Count == 0)
        {
            corps.Children.Add(Part("Membres", Ui.Text("Aucun autre membre pour l'instant.", 16, Ui.Mut)));
            return corps;
        }

        corps.Children.Add(
            Part(
                "Membres",
                new GrilleCartes(
                    290,
                    autres.Select(membre =>
                    {
                        string activite;

                        if (membre.Seconds > 0)
                        {
                            activite = $"{Ui.Time(membre.Seconds)} de jeu";
                        }
                        else if (membre.Online)
                        {
                            activite = "En ligne";
                        }
                        else
                        {
                            activite = "Hors ligne";
                        }

                        return Person(
                            membre.Name,
                            membre.Color,
                            membre.Avatar,
                            membre.Id,
                            (Ui.Staff(membre.Role, membre.Badge) is { } roleAffiche ? roleAffiche + ", " : "") + activite,
                            false
                        );
                    })
                )
            )
        );

        return corps;
    }
}
