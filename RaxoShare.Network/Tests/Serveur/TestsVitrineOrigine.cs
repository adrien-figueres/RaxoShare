using System.Net;
using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.Network.Tests;

/// <summary>Vitrine d'origine : il faut un serveur que les autres tests n'ont pas modifié.</summary>
public class TestsVitrineOrigine(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    static async Task VerifierRefus(HttpStatusCode code, Func<Task> action) =>
        Assert.Equal(code, (await Assert.ThrowsAsync<ErreurServeurException>(action)).Status);

    ConnexionServeur Inscrire(string utilisateur, string role)
    {
        essai.Store.AddUser(essai.Founder(), new(utilisateur, utilisateur, MotsDePasseEssai.Pour(utilisateur), role));

        return new(
            essai.Address,
            essai.Fingerprint,
            essai.Store.Login(new(utilisateur, MotsDePasseEssai.Pour(utilisateur), "PC-" + utilisateur))!.Token
        );
    }

    [Fact]
    public async Task A_draft_stays_private_until_it_is_published_then_reaches_launchers_at_once()
    {
        using var boss = essai.Connect("vitrine", out _);
        using var ana = Inscrire("ana-vit", Roles.Member);
        var vu = (await ana.VitrineAsync(null))!;
        Assert.Contains(vu.Home, bloc => bloc.Kind == TypesBloc.Hero);
        Assert.Contains(vu.Store, bloc => bloc.Kind == TypesBloc.Platforms);

        var administration = await boss.AdminVitrineAsync();

        var brouillon = await boss.SetVitrineAsync(
            new(administration.Revision, [new("t", TypesBloc.Text, "Bonsoir")], administration.Store, false)
        );

        Assert.True(brouillon.Pending);
        Assert.Equal(vu.Version, (await ana.VitrineAsync(null))!.Version);

        var enAttente = ana.VitrineAsync(vu.Version);
        await Task.Delay(300);
        Assert.False(enAttente.IsCompleted);
        var publiee = await boss.SetVitrineAsync(new(brouillon.Revision, brouillon.Home, brouillon.Store, true));
        var maintenant = await enAttente.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal("Bonsoir", Assert.Single(maintenant!.Home).Title);
        Assert.False(publiee.Pending);

        await VerifierRefus(HttpStatusCode.Conflict, () =>
            boss.SetVitrineAsync(new(administration.Revision, [], [], true))
        ); // l'autre éditeur est en retard
    }
}
