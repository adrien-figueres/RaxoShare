using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.Network.Tests;

public sealed class TestsVeilleNouveautes : IDisposable
{
    static readonly DateTimeOffset Debut = DateTimeOffset.Now.AddHours(-1);
    readonly string _dossier = Directory.CreateTempSubdirectory("raxoshare-veille-").FullName;

    VeilleNouveautes Ouvrir(string compte = "moi@serveur") =>
        new(Path.Combine(_dossier, "notifications.json"), compte);

    static Auteur Membre(string nom) => new("id-" + nom, nom, "#c9300f", null, Roles.Member);

    static InfosConversation Conversation(string texte, int minutes, int nonLus, bool demoi = false) =>
        new(Membre("Dan"), texte, demoi, Debut.AddMinutes(minutes), nonLus);

    static InfosJeu Jeu(string id) => new(id, "Titre " + id, "Console", null, null, null, null, 1, null, false);

    static InfosForum Forum(string auteur, int minutes, int messages) =>
        new(
            "f",
            "Général",
            "",
            false,
            1,
            messages,
            new("s", "f", "Sujet", Membre("Dan"), Debut, Debut.AddMinutes(minutes), auteur, messages, false, false),
            true
        );

    static VitrineAffichee Vitrine(params ElementAffiche[] elements) =>
        new("v", [new("b", "news", "", "", "", "", 5, false, [.. elements], null, "", "", "")], []);

    static ElementAffiche Annonce(string id, DateTimeOffset date) =>
        new(TypesElementBloc.News, id, "Annonce " + id, Date: date);

    [Fact]
    public void A_message_is_announced_once_even_after_a_restart()
    {
        var recu = Assert.Single(Ouvrir().Messages([Conversation("Salut", 1, 1)]));
        Assert.Equal((TypesNouveaute.Message, "Dan", "Salut", "id-Dan"), (recu.Kind, recu.Title, recu.Text, recu.Target));

        var veille = Ouvrir();
        Assert.Empty(veille.Messages([Conversation("Salut", 1, 1)]));
        Assert.Empty(veille.Messages([Conversation("Réponse", 2, 0, demoi: true)]));
        Assert.Equal("Tu viens ?", Assert.Single(veille.Messages([Conversation("Tu viens ?", 3, 2)])).Text);
    }

    [Fact]
    public void Long_messages_are_shortened_without_splitting_an_emoji()
    {
        var texte = Assert.Single(Ouvrir().Messages([Conversation(new string('a', 199) + "😀 fin", 1, 1)])).Text;
        Assert.Equal(new string('a', 199) + "…", texte);
    }

    [Fact]
    public void Only_games_added_after_the_first_reading_are_announced()
    {
        var veille = Ouvrir();
        Assert.Empty(veille.Games([]));
        Assert.Empty(veille.Games([Jeu("1"), Jeu("2")]));
        Assert.Equal("3", Assert.Single(veille.Games([Jeu("1"), Jeu("2"), Jeu("3")])).Target);

        // Retiré puis remis : déjà annoncé.
        Assert.Empty(veille.Games([Jeu("1")]));
        veille = Ouvrir();
        Assert.Empty(veille.Games([Jeu("1"), Jeu("3")]));

        var groupe = Assert.Single(veille.Games([Jeu("4"), Jeu("5"), Jeu("6"), Jeu("7"), Jeu("8")]));
        Assert.Equal("5 nouveaux jeux", groupe.Title);
        Assert.Equal("Titre 4, Titre 5, Titre 6 et 2 autres", groupe.Text);
        Assert.Null(groupe.Target);
    }

    [Fact]
    public void Forum_activity_of_others_is_announced()
    {
        var veille = Ouvrir();
        Assert.Empty(veille.Forums([Forum("Dan", 1, 1)], "Moi"));
        Assert.Empty(veille.Forums([Forum("Dan", 1, 1)], "Moi"));
        Assert.Empty(veille.Forums([Forum("Moi", 2, 2)], "Moi"));
        Assert.Equal("s", Assert.Single(veille.Forums([Forum("Dan", 3, 3)], "Moi")).Target);
    }

    [Fact]
    public void News_are_announced_unless_they_are_old()
    {
        var veille = Ouvrir();
        Assert.Empty(veille.News(Vitrine(Annonce("1", Debut))));
        var vitrine = Vitrine(Annonce("1", Debut), Annonce("2", Debut), Annonce("3", Debut.AddDays(-30)));
        Assert.Equal("2", Assert.Single(veille.News(vitrine)).Target);
        Assert.Empty(veille.News(vitrine));
    }

    [Fact]
    public void Another_account_or_a_damaged_file_starts_again()
    {
        Assert.Single(Ouvrir().Update("1.0.0"));
        Assert.Empty(Ouvrir().Update("1.0.0"));
        Assert.Single(Ouvrir("autre@serveur").Update("1.0.0"));
        File.WriteAllText(Path.Combine(_dossier, "notifications.json"), "{abîmé");
        Assert.Single(Ouvrir().Update("1.0.0"));
    }

    public void Dispose() => Directory.Delete(_dossier, true);
}
