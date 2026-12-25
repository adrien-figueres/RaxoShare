using System.Net;
using RaxoShare.Commun;
using RaxoShare.Network.Client;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

public class TestsRoles(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    static async Task VerifierInterdit(Func<Task> action) =>
        Assert.Equal(HttpStatusCode.Forbidden, (await Assert.ThrowsAsync<ErreurServeurException>(action)).Status);

    async Task<(ConnexionServeur Server, string Id)> Inscrire(string utilisateur, string role)
    {
        var fondateur = essai.Founder();

        var serveur = new ConnexionServeur(
            essai.Address,
            essai.Fingerprint,
            essai
                .Store.Register(
                    new(
                        essai.Store.Admin(fondateur).Invite,
                        utilisateur,
                        utilisateur,
                        MotsDePasseEssai.Pour(utilisateur),
                        "PC-" + utilisateur
                    )
                )
                .Token
        );

        var id = (await serveur.MeAsync()).Id!;
        essai.Store.SetRole(fondateur, id, role);
        Assert.Equal(role, (await serveur.MeAsync()).Role);
        return (serveur, id);
    }

    [Fact]
    public async Task Members_have_no_power_over_others()
    {
        var (membre, _) = await Inscrire("m1", Roles.Member);
        var (_, autre) = await Inscrire("m2", Roles.Member);
        Assert.False((await membre.ProfileAsync(autre)).CanModerate);
        await VerifierInterdit(() => membre.AdminAsync());
        await VerifierInterdit(() => membre.AdminLogAsync());
        await VerifierInterdit(() => membre.SuspendAsync(autre, 1));
        await VerifierInterdit(() => membre.UnsuspendAsync(autre));
        await VerifierInterdit(() => membre.ModerateProfileAsync(autre, PartiesProfil.Bio));
        await VerifierInterdit(() => membre.ModerateCaptureAsync(autre, "x"));
        await VerifierInterdit(() => membre.SetRoleAsync(autre, Roles.Moderator));
        await VerifierInterdit(() => membre.RemoveUserAsync(autre));
    }

    [Fact]
    public async Task Moderators_only_remove_content_and_suspend_one_day()
    {
        var (moderateur, moi) = await Inscrire("mod1", Roles.Moderator);
        var (_, collegue) = await Inscrire("mod2", Roles.Moderator);
        var (cible, id) = await Inscrire("cible", Roles.Member);
        var capture = (await cible.PublishCaptureAsync(Png, null, "")).Media;
        await cible.SetImageAsync(false, Png);

        await cible.EditProfileAsync(
            new("Insulte", "Texte", Palette.Colors[0], true, true, [new("captures", "v", [capture])])
        );

        Assert.True((await moderateur.ProfileAsync(id)).CanModerate);
        await moderateur.ModerateCaptureAsync(id, capture);

        foreach (
            var partie in new[] { PartiesProfil.Name, PartiesProfil.Avatar, PartiesProfil.Bio, PartiesProfil.Showcases }
        )
        {
            await moderateur.ModerateProfileAsync(id, partie);
        }

        var profil = await moderateur.ProfileAsync(id);
        Assert.True(profil is { Bio: "", Avatar: null, Captures.Count: 0, Showcases.Count: 0 });
        Assert.StartsWith("Membre ", profil.Name);

        await VerifierInterdit(() => moderateur.AdminAsync());
        await VerifierInterdit(() => moderateur.AdminLogAsync());
        await VerifierInterdit(() => moderateur.RenewInviteAsync());
        await VerifierInterdit(() => moderateur.SetAdminAsync(new(true, true)));
        await VerifierInterdit(() => moderateur.RemoveUserAsync(id));
        await VerifierInterdit(() => moderateur.SetRoleAsync(id, Roles.Moderator));
        await VerifierInterdit(() => moderateur.SetRoleAsync(moi, Roles.Founder));
        await VerifierInterdit(() => moderateur.SuspendAsync(id, 25));
        await VerifierInterdit(() => moderateur.SuspendAsync(id, null));
        await VerifierInterdit(() => moderateur.SuspendAsync(collegue, 1));
        await moderateur.SuspendAsync(id, 24);
        await VerifierInterdit(() => moderateur.UnsuspendAsync(id));
        // Un modérateur ne peut pas raccourcir une suspension décidée plus haut.
        essai.Store.Suspend(essai.Founder(), id, null);

        Assert.Equal(
            HttpStatusCode.Conflict,
            (await Assert.ThrowsAsync<ErreurServeurException>(() => moderateur.SuspendAsync(id, 1))).Status
        );

        Assert.Equal(DateTimeOffset.MaxValue, (await moderateur.ProfileAsync(id)).SuspendedUntil);
    }

    [Fact]
    public async Task Admins_manage_lower_ranks_only()
    {
        var (admin, moi) = await Inscrire("adm1", Roles.Admin);
        var (_, pair) = await Inscrire("adm2", Roles.Admin);
        var (_, membre) = await Inscrire("recrue", Roles.Member);
        var fondateur = essai.Store.Me(essai.Founder()).Id!;
        var infos = await admin.AdminAsync();
        Assert.False(infos.CanEditSettings);
        Assert.Equal([Roles.Moderator, Roles.Member], infos.Assignable);

        Assert.DoesNotContain(infos.Users, membreCourant =>
            membreCourant.CanManage && Roles.AtLeast(membreCourant.Role, Roles.Admin)
        );

        await VerifierInterdit(() => admin.SetAdminAsync(new(true, true)));
        await VerifierInterdit(() => admin.SetRoleAsync(membre, Roles.Admin));
        await VerifierInterdit(() => admin.SetRoleAsync(membre, Roles.Founder));
        await VerifierInterdit(() => admin.SetRoleAsync(moi, Roles.Founder));

        foreach (var haut in new[] { pair, fondateur })
        {
            await VerifierInterdit(() => admin.SetRoleAsync(haut, Roles.Member));
            await VerifierInterdit(() => admin.SuspendAsync(haut, 1));
            await VerifierInterdit(() => admin.RemoveUserAsync(haut));
            await VerifierInterdit(() => admin.ModerateProfileAsync(haut, PartiesProfil.Name));
        }

        Assert.NotEqual(infos.Invite, (await admin.RenewInviteAsync()).Invite);
        await admin.SetRoleAsync(membre, Roles.Moderator);
        await admin.SuspendAsync(membre, 168);
        await admin.UnsuspendAsync(membre);
        await admin.RemoveUserAsync(membre);
        var journal = await admin.AdminLogAsync();
        Assert.Contains(journal, entree => entree.Actor == "adm1" && entree.Text.Contains("Membre → Modérateur"));

        Assert.Contains(journal, entree =>
            entree.Actor == "adm1" && entree.Text.Contains("supprimé le compte de recrue")
        );
    }

    [Fact]
    public async Task Founders_can_do_everything_except_remove_themselves()
    {
        var (second, id) = await Inscrire("fond2", Roles.Founder);
        var premier = essai.Store.Me(essai.Founder()).Id!;
        await second.SetAdminAsync(new(true, false));
        await VerifierInterdit(() => second.SetRoleAsync(id, Roles.Member));
        await VerifierInterdit(() => second.RemoveUserAsync(id));
        await VerifierInterdit(() => second.SuspendAsync(id, 1));

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await Assert.ThrowsAsync<ErreurServeurException>(() => second.SetRoleAsync(premier, "dieu"))).Status
        );

        essai.Store.SetRole(essai.Founder(), id, Roles.Member);
        await VerifierInterdit(() => second.AdminAsync()); // effet immédiat
    }

    [Fact]
    public async Task Suspension_blocks_the_account_and_keeps_its_devices()
    {
        var (serveur, id) = await Inscrire("puni", Roles.Member);
        var web = essai.Store.Login(new("puni", MotsDePasseEssai.Pour("puni"), null))!.Token;
        var fondateur = essai.Founder();
        essai.Store.Suspend(fondateur, id, 24);
        var refus = await Assert.ThrowsAsync<ErreurServeurException>(() => serveur.CatalogAsync());
        Assert.Equal(HttpStatusCode.Forbidden, refus.Status);
        Assert.Contains("suspendu, encore 24 h", refus.Message);
        Assert.Null(essai.Store.Authenticate(web));

        Assert.Equal(
            403,
            Assert.Throws<RefusException>(() => essai.Store.Login(new("puni", MotsDePasseEssai.Pour("puni"), null))).Status
        );

        // Un mauvais mot de passe ne révèle pas la suspension.
        Assert.Null(essai.Store.Login(new("puni", "mauvais", null)));
        essai.Store.Unsuspend(fondateur, id);
        Assert.NotEmpty((await serveur.CatalogAsync()).Games);
        Assert.Single(essai.Store.Admin(fondateur).Users, membre => membre.Id == id && membre.Devices == 1);
    }

    [Fact]
    public void Version_0_2_owner_becomes_founder()
    {
        var dossier = Directory.CreateDirectory(Path.Combine(essai.Dir, "v02")).FullName;
        var fichier = Path.Combine(dossier, "raxoshare.json");

        File.WriteAllText(
            fichier,
            """{"Users":[{"Id":"a","Login":"a","Name":"A","Owner":true},{"Id":"b","Login":"b","Name":"B","Owner":false}],"Invite":"X"}"""
        );

        for (var i = 0; i < 2; i++) // relu une seconde fois après conversion
        {
            Assert.Equal(
                [Roles.Founder, Roles.Member],
                new DepotMembres(dossier).Admin(new SessionCompte { UserId = "a" }).Users.Select(membre => membre.Role)
            );
        }

        Assert.Contains("\"Owner\":true", File.ReadAllText(fichier + ".v0.2.bak"));
        Assert.DoesNotContain("Owner", File.ReadAllText(fichier));
    }
}
