using System.Text.Json;
using RaxoShare.Commun;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

public class TestsRolesPersonnalises(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    static readonly ModificationRole Vip = new("VIP", "#6b3fa0", "diamant", Roles.Moderator);

    DepotMembres Depot => essai.Store;

    SessionCompte Inscrire(string nom, string role)
    {
        Depot.AddUser(essai.Founder(), new(nom, nom, MotsDePasseEssai.Pour(nom), role));
        return Depot.Authenticate(Depot.Login(new(nom, MotsDePasseEssai.Pour(nom), null))!.Token)!;
    }

    static void Refuse(int code, Action action) => Assert.Equal(code, Assert.Throws<RefusException>(action).Status);

    [Fact]
    public void Custom_role_carries_rights_and_badge()
    {
        var fondateur = essai.Founder();
        var id = Depot.SaveRole(fondateur, null, Vip).Id;
        var session = Inscrire("vip", id);
        var moi = Depot.Me(session);
        Assert.Equal(Roles.Moderator, moi.Role);
        Assert.Equal(new InsigneRole(id, "VIP", "#6b3fa0", IconesRole.Path("diamant")), moi.Badge);
        Assert.Empty(Depot.Reports(session)); // droits de modérateur
        Refuse(403, () => Depot.Admin(session));
        Assert.Equal(1, Depot.RolesAdmin(fondateur).Roles.Single(role => role.Id == id).Members);

        // Changer les droits du rôle s'applique tout de suite à ses membres.
        Depot.SaveRole(fondateur, id, Vip with { Level = Roles.Member });
        Refuse(403, () => Depot.Reports(session));

        var relu = JsonSerializer.Deserialize<BaseComptes>(
            File.ReadAllText(Path.Combine(essai.Dir, "data", "raxoshare.json"))
        )!;

        Assert.Contains(relu.CustomRoles, role => role.Id == id);

        Depot.DeleteRole(fondateur, id);
        Assert.Equal(Roles.Member, Depot.Me(session).Role);
        Assert.Null(Depot.Me(session).Badge);
    }

    [Fact]
    public void Roles_cannot_raise_anyone_above_the_actor()
    {
        var fondateur = essai.Founder();
        var admin = Inscrire("chefrole", Roles.Admin);
        var cible = Inscrire("ciblerole", Roles.Member);
        var haut = Depot.SaveRole(fondateur, null, new("Bras droit", "#c9300f", "cle", Roles.Admin)).Id;
        Refuse(403, () => Depot.SaveRole(admin, null, Vip with { Name = "Pirate" }));
        Refuse(403, () => Depot.DeleteRole(admin, haut));
        Refuse(403, () => Depot.SetRole(admin, cible.UserId!, haut));
        Refuse(403, () => Depot.AddUser(admin, new("intrusrole", "", MotsDePasseEssai.Pour("intrus"), haut)));
        Refuse(400, () => Depot.SaveRole(fondateur, null, Vip with { Name = "Chef", Level = Roles.Founder }));
        Refuse(400, () => Depot.SaveRole(fondateur, null, Vip with { Name = "bras DROIT" }));
        Refuse(400, () => Depot.SaveRole(fondateur, null, Vip with { Name = "Rouge", Color = "red" }));
        Refuse(400, () => Depot.SaveRole(fondateur, null, Vip with { Name = "Image", Icon = "M0 0" }));
    }

    [Fact]
    public void Original_roles_only_change_their_look()
    {
        var fondateur = essai.Founder();
        Depot.SaveRole(fondateur, Roles.Founder, new("Patron", "#1d6b45", "trophee", Roles.Member));
        Assert.Equal((Roles.Founder, "Patron"), (Depot.Me(fondateur).Role, Depot.Me(fondateur).Badge!.Name));
        Depot.DeleteRole(fondateur, Roles.Founder);
        Assert.Equal((Roles.Founder, "Fondateur"), (Depot.Me(fondateur).Role, Depot.Me(fondateur).Badge!.Name));
    }

    [Fact]
    public async Task Database_edits_respect_ranks()
    {
        var fondateur = essai.Founder();
        var admin = Inscrire("gestion", Roles.Admin);
        var membre = Inscrire("gere", Roles.Member);
        var id = membre.UserId!;
        using var serveur = essai.Connect("PC-catalogue", out _);
        var jeu = (await serveur.CatalogAsync()).Games[0];
        Depot.Record(membre, [new("p1", jeu.Id, DateTimeOffset.UtcNow.AddHours(-1), 600)], _ => jeu);
        Depot.SetPlayTime(admin, id, jeu.Id, 1200);
        Assert.Equal(1200, Depot.Account(admin, id).Games.Single().Seconds);

        ModificationCompte fiche = new("gere2", "Géré", "Bonjour", Palette.Colors[2], true, false);
        Depot.EditAccount(admin, id, fiche);
        Assert.NotNull(Depot.Login(new("gere2", MotsDePasseEssai.Pour("gere"), null)));

        // Activité cachée : un administrateur ne la voit plus, un fondateur si.
        Assert.True(Depot.Account(admin, id) is { GamesHidden: true, Games.Count: 0 });
        Refuse(403, () => Depot.SetPlayTime(admin, id, jeu.Id, 0));
        Depot.SetPlayTime(fondateur, id, jeu.Id, 0);
        Assert.Empty(Depot.Account(fondateur, id).Games);

        Refuse(400, () => Depot.EditAccount(admin, id, fiche with { Login = "GESTION" }));
        Refuse(403, () => Depot.EditAccount(admin, fondateur.UserId!, fiche));
        Refuse(403, () => Depot.EditAccount(admin, admin.UserId!, fiche with { Login = "autre" }));
        Refuse(403, () => Depot.Database(membre));
        Refuse(403, () => Depot.ClearDatabase(admin, "log"));
        Refuse(404, () => Depot.ClearDatabase(fondateur, "users"));

        var machine = Depot.Login(new(ServeurEssai.User, ServeurEssai.Password, "PC-fondateur"))!.DeviceId!;
        Refuse(403, () => Depot.DisconnectDevice(admin, machine));
        Depot.DisconnectDevice(fondateur, machine);
        Assert.DoesNotContain(Depot.Database(fondateur).Devices, appareil => appareil.Id == machine);
    }

    [Fact]
    public void Topics_can_be_renamed_and_moved()
    {
        var fondateur = essai.Founder();
        var forums = Depot.Forums(fondateur);
        var id = Depot.CreateTopic(fondateur, forums[0].Id, new("Avant", "Texte")).Id;
        Depot.EditTopic(fondateur, id, new(Title: "Après", ForumId: forums[1].Id));
        var sujet = Depot.ReadTopic(fondateur, id, 1).Topic;
        Assert.Equal(("Après", forums[1].Id), (sujet.Title, sujet.ForumId));
        Refuse(404, () => Depot.EditTopic(fondateur, id, new(ForumId: "inconnu")));
    }
}
