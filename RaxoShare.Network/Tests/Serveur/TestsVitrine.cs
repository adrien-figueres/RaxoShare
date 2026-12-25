using System.Net;
using RaxoShare.Commun;
using RaxoShare.Network.Client;
using RaxoShare.Network.Serveur;
using SkiaSharp;

namespace RaxoShare.Network.Tests;

public class TestsVitrine(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    static async Task VerifierRefus(HttpStatusCode code, Func<Task> action) =>
        Assert.Equal(code, (await Assert.ThrowsAsync<ErreurServeurException>(action)).Status);

    static byte[] Photo()
    {
        using var image = new SKBitmap(1200, 800);
        image.Erase(SKColors.Teal);
        using var donnees = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return donnees.ToArray();
    }

    ConnexionServeur Inscrire(string utilisateur, string role)
    {
        essai.Store.AddUser(essai.Founder(), new(utilisateur, utilisateur, MotsDePasseEssai.Pour(utilisateur), role));

        return new(
            essai.Address,
            essai.Fingerprint,
            essai.Store.Login(new(utilisateur, MotsDePasseEssai.Pour(utilisateur), "PC-" + utilisateur))!.Token
        );
    }

    static async Task<AdministrationVitrine> Publier(ConnexionServeur boss, params Bloc[] accueil)
    {
        var administration = await boss.AdminVitrineAsync();
        return await boss.SetVitrineAsync(new(administration.Revision, [.. accueil], administration.Store, true));
    }

    [Fact]
    public async Task Only_administrators_edit_and_nobody_sees_what_is_reserved_hidden_or_scheduled()
    {
        using var boss = essai.Connect("vitrine-droits", out _);
        using var bob = Inscrire("bob-vit", Roles.Member);
        using var chef = Inscrire("chef-vit", Roles.Admin);
        await VerifierRefus(HttpStatusCode.Forbidden, () => bob.AdminVitrineAsync());
        await VerifierRefus(HttpStatusCode.Forbidden, () => bob.PreviewVitrineAsync(new([], Roles.Founder)));
        await VerifierRefus(HttpStatusCode.Forbidden, () => bob.AddVitrineImageAsync(Photo()));

        var secret = Path.Combine(essai.Dir, "prive");
        Directory.CreateDirectory(secret);
        File.WriteAllBytes(Path.Combine(secret, "photo.jpg"), Photo());

        var partage = (
            await boss.CreateShareAsync(
                new(
                    "Privé",
                    "",
                    TypesRepertoire.Images,
                    ApparencesRepertoire.Film,
                    Roles.Founder,
                    Roles.Founder,
                    secret
                )
            )
        ).Path;

        var maintenant = DateTimeOffset.UtcNow;

        Bloc[] accueil =
        [
            new("a", TypesBloc.Text, "Pour tous"),
            new("b", TypesBloc.Text, "Équipe", Audience: Roles.Admin),
            new("c", TypesBloc.Text, "Masqué", Hidden: true),
            new("d", TypesBloc.Text, "Demain", From: maintenant.AddDays(1)),
            new("e", TypesBloc.Text, "Fini", Until: maintenant.AddDays(-1)),
            new("f", TypesBloc.Photos, "Photos", Source: SourcesBloc.Folder, Param: partage),
            new("g", TypesBloc.Banner, "Bannière", Image: $"share:{partage}/photo.jpg", Link: "share:" + partage),
        ];

        await Publier(boss, accueil);
        var vue = (await bob.VitrineAsync(null))!.Home;
        Assert.Equal(["Pour tous", "Photos", "Bannière"], vue.Select(bloc => bloc.Title));
        Assert.Empty(vue[1].Items);
        Assert.Null(vue[2].Image);
        Assert.Equal("", vue[2].Link);
        var propre = (await boss.VitrineAsync(null))!.Home;
        Assert.Equal("photo.jpg", Assert.Single(propre.Single(bloc => bloc.Title == "Photos").Items).Path);
        Assert.NotEmpty(await boss.PictureAsync(propre.Single(bloc => bloc.Title == "Bannière").Image!, 640));

        // Un administrateur ne voit pas à travers les yeux d'un fondateur.
        Assert.Empty(
            (await chef.PreviewVitrineAsync(new([.. accueil], Roles.Founder)))
                .Blocks.Single(bloc => bloc.Title == "Photos")
                .Items
        );

        Assert.Equal(accueil.Length, (await chef.PreviewVitrineAsync(new([.. accueil], Roles.Guest))).Blocks.Count); // l'éditeur montre aussi les blocs masqués
    }

    [Fact]
    public async Task News_events_trends_and_images_feed_the_blocks()
    {
        using var boss = essai.Connect("vitrine-contenu", out _);
        var maintenant = DateTimeOffset.UtcNow;
        var image = (await boss.AddVitrineImageAsync(Photo())).Media;

        await boss.AddArticleAsync(
            new(
                "",
                TypesElementBloc.News,
                "Nouvelle borne",
                "Texte",
                image,
                maintenant.AddHours(-1),
                null,
                "",
                "",
                false
            )
        );

        await boss.AddArticleAsync(
            new("", TypesElementBloc.News, "Pas encore", "", "", maintenant.AddDays(1), null, "", "", false)
        );

        await boss.AddArticleAsync(
            new(
                "",
                TypesElementBloc.Event,
                "Tournoi",
                "",
                "",
                maintenant.AddDays(2),
                maintenant.AddDays(3),
                "game:zip",
                "Voir le jeu",
                false
            )
        );

        await boss.AddArticleAsync(
            new(
                "",
                TypesElementBloc.Event,
                "Terminé",
                "",
                "",
                maintenant.AddDays(-4),
                maintenant.AddDays(-3),
                "",
                "",
                false
            )
        );

        await VerifierRefus(HttpStatusCode.BadRequest, () =>
            boss.AddArticleAsync(
                new("", TypesElementBloc.News, "Lien", "", "", maintenant, null, "https://exemple.com", "", false)
            )
        );

        await boss.SetTrendsAsync(new(7, ["cue"], ["zip"]));

        await Publier(
            boss,
            new("n", TypesBloc.News, "News"),
            new("e", TypesBloc.Events, "Événements"),
            new("t", TypesBloc.Games, "Tendances", Source: SourcesBloc.Trends),
            new(
                "m",
                TypesBloc.Games,
                "Choix",
                Source: SourcesBloc.Manual,
                Items: [new(TypesElementBloc.Game, "zip", Title: "Le meilleur"), new(TypesElementBloc.Game, "disparu")]
            ),
            new("x", TypesBloc.Emulators, "Émulateurs"),
            new(
                "v",
                TypesBloc.Videos,
                "Vidéos",
                Source: SourcesBloc.Manual,
                Items: [new(TypesElementBloc.Game, "zip"), new(TypesElementBloc.Game, "cue")]
            )
        );

        var accueil = (await boss.VitrineAsync(null))!.Home;

        BlocAffiche Of(string id) => accueil.Single(bloc => bloc.Id == id);

        var actualite = Assert.Single(Of("n").Items);
        Assert.Equal("Nouvelle borne", actualite.Title);

        using (var petit = SKBitmap.Decode(await boss.PictureAsync(actualite.Image!, 640)))
        {
            Assert.InRange(petit.Width, 500, 640);
        }

        Assert.Equal("Texte", (await boss.ArticleAsync(actualite.Id)).Text);

        await VerifierRefus(HttpStatusCode.NotFound, () =>
            boss.ArticleAsync(
                (boss.AdminVitrineAsync().Result.Articles).Single(article => article.Title == "Pas encore").Id
            )
        );

        Assert.Equal(("Tournoi", "game:zip"), (Assert.Single(Of("e").Items).Title, Of("e").Items[0].Link));
        Assert.Equal("cue", Assert.Single(Of("t").Items).Id);
        Assert.Equal("Le meilleur", Assert.Single(Of("m").Items).Title);
        Assert.Equal("e1", Assert.Single(Of("x").Items).Id);
        Assert.Equal("zip", Assert.Single(Of("v").Items).Id); // l'autre jeu n'a pas de vidéo
    }

    [Fact]
    public async Task Pages_are_checked_and_follow_backups()
    {
        using var boss = essai.Connect("vitrine-sauvegarde", out _);
        await VerifierRefus(HttpStatusCode.BadRequest, () => Publier(boss, new Bloc("a", "inconnu")));

        await VerifierRefus(HttpStatusCode.BadRequest, () =>
            Publier(boss, new Bloc("a", TypesBloc.Banner, Link: "https://exemple.com"))
        );

        await VerifierRefus(HttpStatusCode.BadRequest, () =>
            Publier(boss, new Bloc("a", TypesBloc.Banner, Image: "up:../raxoshare.json"))
        );

        await VerifierRefus(HttpStatusCode.BadRequest, () => boss.AddVitrineImageAsync([1, 2, 3]));

        await VerifierRefus(HttpStatusCode.NotFound, () =>
            boss.PictureAsync("/api/vitrine/images/..%2Fvitrine.json?v=1", 320)
        );

        var image = (await boss.AddVitrineImageAsync(Photo())).Media;
        await Publier(boss, new Bloc("a", TypesBloc.Banner, "Avant", Image: image));

        var donnees = Path.Combine(essai.Dir, "data");
        essai.Backups.Run(ServiceSauvegardes.Manual, default);
        var zip = essai.Backups.Info().Files.First(sauvegarde => sauvegarde.Kind == ServiceSauvegardes.Manual).Name;
        await Publier(boss, new Bloc("b", TypesBloc.Text, "Après"));
        File.Delete(Path.Combine(donnees, "vitrine", image[3..]));
        essai.Backups.Restore(zip);
        var retour = Assert.Single((await boss.VitrineAsync(null))!.Home);
        Assert.Equal("Avant", retour.Title);
        Assert.NotEmpty(await boss.PictureAsync(retour.Image!, 320));
    }

    [Fact]
    public async Task Une_disposition_inchangee_donne_les_elements_d_origine()
    {
        using var fondateur = essai.Connect("vitrine-origine", out _);
        using var membre = Inscrire("bob-origine", Roles.Member);

        await Publier(
            fondateur,
            new("h", TypesBloc.Hero, Source: SourcesBloc.New),
            new("b", TypesBloc.Banner, "Titre", "Texte", Button: "Aller", Link: "page:store")
        );

        var accueil = (await membre.VitrineAsync(null))!.Home;
        var carrousel = accueil[0].Parts!;
        var banniere = accueil[1].Parts!;

        Assert.False(accueil[0].Arranged);

        Assert.Contains(carrousel, element =>
            element is { Kind: TypesElementLibre.Button, Action: ActionsElementLibre.Smart }
        );

        Assert.Contains(carrousel, element => element.Text == MotsElementLibre.Hello);
        // Une bannière écrite avant les éléments libres garde ses textes et son bouton, de haut en bas.
        Assert.Equal(["Titre", "Texte", "Aller"], banniere.Select(element => element.Text));
        Assert.True(banniere[0].Y < banniere[1].Y);
        Assert.True(banniere[1].Y < banniere[2].Y);
    }

    [Fact]
    public async Task Les_elements_libres_suivent_les_droits_et_sont_bornes()
    {
        using var fondateur = essai.Connect("vitrine-elements", out _);
        using var membre = Inscrire("bob-elements", Roles.Member);

        var repertoire = new ModificationRepertoire(
            "Réservé",
            "",
            TypesRepertoire.Files,
            ApparencesRepertoire.Binder,
            Roles.Founder,
            Roles.Founder
        );

        string idReserve = (await fondateur.CreateShareAsync(repertoire)).Path;

        List<ElementLibre> elements =
        [
            new(
                "a",
                TypesElementLibre.Text,
                "Bonsoir",
                Y: double.MaxValue,
                Color: "#ff0000",
                Texts: new() { ["game:zip"] = "Le zip" }
            ),
            new("b", TypesElementLibre.Button, "Privé", Action: ActionsElementLibre.Link, Link: "share:" + idReserve),
            new("c", TypesElementLibre.Button, "Jouer", Action: ActionsElementLibre.Play),
            new("d", TypesElementLibre.Text, "Caché", Hidden: true),
            new("a", TypesElementLibre.Text, "Même identifiant"),
        ];

        await Publier(fondateur, new Bloc("h", TypesBloc.Hero, Parts: elements, Height: 520, TitleSize: 999));

        var vuParMembre = Assert.Single((await membre.VitrineAsync(null))!.Home);
        var vuParFondateur = Assert.Single((await fondateur.VitrineAsync(null))!.Home);

        // Ni le lien vers un répertoire réservé, ni l'élément masqué.
        Assert.Equal(["Bonsoir", "Jouer", "Même identifiant"], vuParMembre.Parts!.Select(element => element.Text));
        Assert.Contains(vuParFondateur.Parts!, element => element.Text == "Privé");

        Assert.Equal(
            3,
            vuParMembre
                .Parts!
                .Select(element => element.Id)
                .Distinct()
                .Count()
        );

        Assert.Equal(1200, vuParMembre.Parts![0].Y);
        Assert.Equal("Le zip", vuParMembre.Parts[0].Texts!["game:zip"]);
        Assert.Equal(520, vuParMembre.Height);
        Assert.Equal(120, vuParMembre.TitleSize);
        Assert.True(vuParMembre.Arranged);
    }

    [Fact]
    public async Task Un_element_libre_incorrect_est_refuse()
    {
        using var fondateur = essai.Connect("vitrine-refus", out _);

        var tropDElements = Enumerable
            .Range(0, 41)
            .Select(rang => new ElementLibre("p" + rang, TypesElementLibre.Text, "x"));

        List<ElementLibre>[] refuses =
        [
            [new("a", TypesElementLibre.Button, "x", Action: "format")],
            [new("a", TypesElementLibre.Button, "x", Action: ActionsElementLibre.Link, Link: "https://exemple.com")],
            [new("a", TypesElementLibre.Text, "x", Color: "url(x)")],
            [new("a", TypesElementLibre.Image, Image: "up:../raxoshare.json")],
            [.. tropDElements],
        ];

        foreach (var elements in refuses)
        {
            var bloc = new Bloc("h", TypesBloc.Hero, Parts: elements);
            await VerifierRefus(HttpStatusCode.BadRequest, () => Publier(fondateur, bloc));
        }
    }

    [Fact]
    public async Task Un_visuel_de_jeu_peut_etre_demande_en_petit()
    {
        string pochette = Path.Combine(essai.Dir, "lib/Launchbox/Images/Console/Box - Front/Jeu disque-01.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(pochette)!);
        File.WriteAllBytes(pochette, Photo());
        var miniatures = new Miniatures(Path.Combine(essai.Dir, "miniatures-essai"));

        string? jpeg = await miniatures.GetAsync(pochette, 320, default);
        string? png = await miniatures.GetAsync(pochette, 320, default, transparent: true);

        Assert.EndsWith(".jpg", jpeg);
        Assert.EndsWith(".png", png);
        using var image = SKBitmap.Decode(jpeg);
        Assert.InRange(image.Width, 200, 320);
    }
}
