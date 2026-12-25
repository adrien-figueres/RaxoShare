using System.Net;
using System.Net.Http.Json;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using RaxoShare.Commun;
using RaxoShare.Network.Client;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

/// <summary>Droits par rôle et par compte, sous-dossiers réservés et limites d'envoi des dossiers partagés.</summary>
public class TestsDroitsDossiers(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    static readonly IdentiteDossiers Membre = new("ana", Roles.Member, Roles.Member);
    static readonly IdentiteDossiers Administrateur = new("chef", Roles.Admin, Roles.Admin);
    static readonly IdentiteDossiers Fondateur = IdentiteDossiers.DuRole(Roles.Founder);
    static readonly IdentiteDossiers Invite = IdentiteDossiers.DuRole(Roles.Guest);

    static RegleDroits PourRole(string role, DroitsDossier droits)
    {
        return new RegleDroits(TypesBeneficiaire.Role, role, droits);
    }

    static RegleDroits PourCompte(string compte, DroitsDossier droits)
    {
        return new RegleDroits(TypesBeneficiaire.Account, compte, droits);
    }

    static RepertoirePartage Partager(BibliothequeFictive fictive, string type = TypesRepertoire.Files)
    {
        var apparence = ApparencesRepertoire.For(type)[0];
        var chemin = fictive.Chemin("Nas");

        fictive.Ecrire("Nas/public.txt");
        fictive.Ecrire("Nas/Prive/secret.txt");
        fictive.Ecrire("Nas/Prive/photo.jpg");

        return fictive.Repertoires.Save(
            null,
            new ModificationRepertoire("Nas", "", type, apparence, Roles.Guest, Roles.Member, chemin)
        );
    }

    static void VerifierRefus(int statut, Action action)
    {
        Assert.Equal(statut, Assert.Throws<RefusException>(action).Status);
    }

    static Task<string> Envoyer(
        BibliothequeFictive fictive,
        string id,
        IdentiteDossiers identite,
        string nom,
        int taille,
        bool remplacer = false,
        bool annoncer = true
    )
    {
        long? longueur = null;

        if (annoncer)
        {
            longueur = taille;
        }

        return fictive.Repertoires.UploadAsync(
            id,
            identite,
            "",
            nom,
            new MemoryStream(new byte[taille]),
            longueur,
            remplacer,
            default
        );
    }

    static List<string> Noms(BibliothequeFictive fictive, string id, IdentiteDossiers identite, string chemin = "")
    {
        return fictive
            .Repertoires
            .Open(id, identite, chemin)
            .Items
            .Select(element => element.Name)
            .ToList();
    }

    [Fact]
    public async Task Each_level_allows_only_its_own_actions()
    {
        using var fictive = new BibliothequeFictive();
        var id = Partager(fictive).Id;
        var repertoires = fictive.Repertoires;

        repertoires.EnregistrerDroits(id, "", [PourRole(Roles.Member, DroitsDossier.Lecture)]);
        Assert.True(repertoires.File_(id, Membre, "public.txt").Exists);
        Assert.False(repertoires.Open(id, Membre, "").Share.CanWrite);
        Assert.Equal(403, (await Assert.ThrowsAsync<RefusException>(() => Envoyer(fictive, id, Membre, "a.txt", 1))).Status);
        VerifierRefus(403, () => repertoires.NewFolder(id, Membre, "", "Neuf"));

        repertoires.EnregistrerDroits(id, "", [PourRole(Roles.Member, DroitsDossier.Ecriture)]);
        await Envoyer(fictive, id, Membre, "a.txt", 1);
        repertoires.NewFolder(id, Membre, "", "Neuf");
        VerifierRefus(403, () => repertoires.Rename(id, Membre, "a.txt", "b.txt"));
        Assert.Equal("a (2).txt", await Envoyer(fictive, id, Membre, "a.txt", 5));

        Assert.Equal(
            403,
            (await Assert.ThrowsAsync<RefusException>(() => Envoyer(fictive, id, Membre, "a.txt", 5, true))).Status
        );

        repertoires.EnregistrerDroits(id, "", [PourRole(Roles.Member, DroitsDossier.Modification)]);
        Assert.Equal("a.txt", await Envoyer(fictive, id, Membre, "a.txt", 5, true));
        Assert.Equal(5, new FileInfo(fictive.Chemin("Nas/a.txt")).Length);
        repertoires.Rename(id, Membre, "a.txt", "b.txt");
        repertoires.Rename(id, Membre, "Neuf", "Ancien");
        VerifierRefus(403, () => repertoires.Delete(id, Membre, "b.txt"));

        repertoires.EnregistrerDroits(id, "", [PourRole(Roles.Member, DroitsDossier.Complets)]);
        repertoires.Delete(id, Membre, "b.txt");
        repertoires.Delete(id, Membre, "Ancien");
        VerifierRefus(409, () => repertoires.Delete(id, Membre, "Prive"));
        Assert.False(fictive.Existe("Nas/b.txt"));
    }

    [Fact]
    public void Files_and_folders_have_separate_rights()
    {
        using var fictive = new BibliothequeFictive();
        var id = Partager(fictive).Id;
        var depotSeul = new DroitsDossier(false, true, false, false, true, false, false, false);

        fictive.Repertoires.EnregistrerDroits(id, "", [PourRole(Roles.Member, depotSeul)]);

        // Boîte de dépôt : on y envoie des fichiers sans voir ceux des autres.
        Assert.Equal(["Prive"], Noms(fictive, id, Membre));
        Assert.True(fictive.Repertoires.Open(id, Membre, "").Share.CanWrite);
        VerifierRefus(404, () => fictive.Repertoires.File_(id, Membre, "public.txt"));
        VerifierRefus(403, () => fictive.Repertoires.NewFolder(id, Membre, "", "Neuf"));
        Assert.Empty(fictive.Repertoires.Folder(id, Membre, "Prive").Files);
        Assert.Null(fictive.Repertoires.PictureOf(id, Membre, "Prive"));
    }

    [Fact]
    public void An_account_rule_wins_over_its_role_and_no_rule_means_no_access()
    {
        using var fictive = new BibliothequeFictive();
        var id = Partager(fictive).Id;
        var paul = new IdentiteDossiers("paul", Roles.Member, "photographes");
        var lea = new IdentiteDossiers("lea", Roles.Member, "photographes");

        fictive.Repertoires.EnregistrerDroits(
            id,
            "",
            [
                PourRole(Roles.Member, DroitsDossier.Lecture),
                PourRole("photographes", DroitsDossier.Ecriture),
                PourCompte("paul", DroitsDossier.Aucun),
            ]
        );

        Assert.False(fictive.Repertoires.Open(id, Membre, "").Share.CanWrite);
        Assert.True(fictive.Repertoires.Open(id, lea, "").Share.CanWrite);
        VerifierRefus(404, () => fictive.Repertoires.Open(id, paul, ""));
        VerifierRefus(404, () => fictive.Repertoires.Open(id, Administrateur, ""));
        VerifierRefus(404, () => fictive.Repertoires.Open(id, Invite, ""));
        Assert.DoesNotContain(fictive.Repertoires.List(paul), partage => partage.Id == id);
        Assert.True(fictive.Repertoires.Open(id, Fondateur, "").Share.CanWrite);

        // Un administrateur écarté ne passe pas non plus par le backoffice.
        VerifierRefus(404, () => fictive.Contenu.Open("share:" + id, "", Administrateur));
        VerifierRefus(404, () => fictive.Contenu.VerifierAcces($"share:{id}:public.txt", Administrateur));

        Assert.NotEqual(fictive.Repertoires.CleDeVue(paul), fictive.Repertoires.CleDeVue(lea));
        Assert.NotEqual(fictive.Repertoires.CleDeVue(Membre), fictive.Repertoires.CleDeVue(lea));
    }

    [Fact]
    public void A_subfolder_has_its_own_rights_whatever_the_way_in()
    {
        using var fictive = new BibliothequeFictive();
        var id = Partager(fictive).Id;
        fictive.Ecrire("Nas/Prive/Profond/a.txt");
        fictive.Repertoires.EnregistrerDroits(id, "Prive", [PourCompte("ana", DroitsDossier.Lecture)]);

        Assert.Equal(["Profond", "photo.jpg", "secret.txt"], Noms(fictive, id, Membre, "Prive"));
        Assert.Equal(["public.txt"], Noms(fictive, id, Invite));
        Assert.DoesNotContain("Prive/photo.jpg", fictive.Repertoires.Open(id, Invite, "").Share.Preview);

        foreach (var chemin in new[] { "Prive/secret.txt", "prive/secret.txt", "PRIVE/Profond/a.txt" })
        {
            VerifierRefus(404, () => fictive.Repertoires.File_(id, Invite, chemin));
        }

        // Le même dossier, ouvert depuis un partage plus large, reste fermé.
        var large = fictive.Repertoires.Save(
            null,
            new ModificationRepertoire(
                "Large",
                "",
                TypesRepertoire.Files,
                ApparencesRepertoire.Binder,
                Roles.Guest,
                "",
                fictive.Chemin("Nas")
            )
        );

        VerifierRefus(404, () => fictive.Repertoires.File_(large.Id, Invite, "Prive/secret.txt"));

        // Renommer le dossier emporte ses droits.
        fictive.Repertoires.Rename(id, Fondateur, "Prive", "Coffre");
        VerifierRefus(404, () => fictive.Repertoires.Open(id, Invite, "Coffre"));
        Assert.Equal(["Coffre"], fictive.Repertoires.LireDroits(id, "").Folders);

        fictive.Repertoires.EnregistrerDroits(id, "Coffre", null);
        Assert.True(fictive.Repertoires.File_(id, Invite, "Coffre/secret.txt").Exists);
    }

    [Fact]
    public void Windows_short_names_do_not_bypass_rights()
    {
        using var fictive = new BibliothequeFictive();
        var id = Partager(fictive).Id;
        fictive.Ecrire("Nas/Dossier tres prive/secret.txt");
        fictive.Ecrire("Nas/vrai~1/a.txt");
        fictive.Repertoires.EnregistrerDroits(id, "Dossier tres prive", []);

        VerifierRefus(404, () => fictive.Repertoires.File_(id, Invite, "DOSSIE~1/secret.txt"));
        Assert.True(fictive.Repertoires.File_(id, Invite, "vrai~1/a.txt").Exists);
    }

    [Fact]
    public void Nobody_renames_a_subfolder_where_he_has_fewer_rights()
    {
        using var fictive = new BibliothequeFictive();
        var id = Partager(fictive).Id;
        fictive.Repertoires.EnregistrerDroits(id, "", [PourRole(Roles.Member, DroitsDossier.Complets)]);
        fictive.Repertoires.EnregistrerDroits(id, "Prive", [PourRole(Roles.Member, DroitsDossier.Lecture)]);

        VerifierRefus(403, () => fictive.Repertoires.Rename(id, Membre, "Prive", "Autre"));
        VerifierRefus(403, () => fictive.Repertoires.Delete(id, Membre, "Prive"));
    }

    [Fact]
    public void Incoherent_rules_are_refused()
    {
        using var fictive = new BibliothequeFictive();
        var id = Partager(fictive).Id;
        var sansOuvrir = new DroitsDossier(true, false, false, false, false, false, false, false);

        List<List<RegleDroits>> refusees =
        [
            [PourRole(Roles.Guest, DroitsDossier.Ecriture)],
            [PourRole(Roles.Founder, DroitsDossier.Aucun)],
            [PourRole(Roles.Member, sansOuvrir)],
            [PourRole(Roles.Member, DroitsDossier.Lecture), PourRole(Roles.Member, DroitsDossier.Aucun)],
        ];

        foreach (var regles in refusees)
        {
            VerifierRefus(400, () => fictive.Repertoires.EnregistrerDroits(id, "", regles));
        }

        VerifierRefus(400, () => fictive.Repertoires.EnregistrerDroits(Emplacements.Emulators, "", []));
        VerifierRefus(404, () => fictive.Repertoires.EnregistrerDroits(id, "../data", []));
    }

    [Fact]
    public void Editing_a_folder_keeps_its_detailed_rights()
    {
        using var fictive = new BibliothequeFictive();
        var id = Partager(fictive).Id;
        fictive.Repertoires.EnregistrerDroits(id, "", [PourRole(Roles.Admin, DroitsDossier.Lecture)]);

        fictive.Repertoires.Save(
            id,
            new ModificationRepertoire(
                "Autre nom",
                "",
                TypesRepertoire.Files,
                ApparencesRepertoire.Binder,
                Roles.Guest,
                Roles.Member
            )
        );

        var partage = fictive.Config.Shares.Single(existant => existant.Id == id);

        VerifierRefus(404, () => fictive.Repertoires.Open(id, Membre, ""));
        Assert.Equal(("Autre nom", Roles.Admin, Roles.Founder), (partage.Name, partage.Read, partage.Write));
    }

    [Fact]
    public async Task Games_of_a_restricted_subfolder_stay_out_of_the_library()
    {
        using var fictive = new BibliothequeFictive();
        var id = Partager(fictive, TypesRepertoire.Games).Id;
        fictive.EcrireProgramme("Nas/Fusee/fusee.exe");
        fictive.EcrireProgramme("Nas/Cachette/cachette.exe");
        fictive.Repertoires.EnregistrerDroits(id, "Cachette", [PourRole(Roles.Admin, DroitsDossier.Lecture)]);
        await fictive.DossierJeux.Rescan();

        Assert.Contains("Fusee", fictive.Titres());
        Assert.DoesNotContain("Cachette", fictive.Titres());

        fictive.Repertoires.EnregistrerDroits(id, "", [PourRole(Roles.Member, DroitsDossier.Lecture)]);
        await fictive.DossierJeux.Rescan();
        Assert.DoesNotContain("Fusee", fictive.Titres());
    }

    [Fact]
    public async Task Upload_limits_are_enforced()
    {
        using var fictive = new BibliothequeFictive();
        var id = Partager(fictive).Id;

        async Task Refuser(int statut, string nom, int taille, bool annoncer = true)
        {
            var refus = await Assert.ThrowsAsync<RefusException>(() =>
                Envoyer(fictive, id, Membre, nom, taille, false, annoncer)
            );

            Assert.Equal(statut, refus.Status);
        }

        fictive.Repertoires.EnregistrerLimites(id, new LimitesDossier(1000, 0, 0, 0, ["*.EXE", "bat"]));
        await Refuser(413, "gros.bin", 1001);
        await Refuser(413, "gros.bin", 1001, false);
        await Refuser(400, "jeu.exe", 10);
        await Envoyer(fictive, id, Membre, "ok.bin", 1000);
        VerifierRefus(400, () => fictive.Repertoires.Rename(id, Membre, "ok.bin", "ok.BAT"));

        // 1 000 octets déjà là, et trois petits fichiers d'un octet.
        fictive.Repertoires.EnregistrerLimites(id, new LimitesDossier(0, 1500, 0, 0, []));
        await Refuser(507, "trop.bin", 600);
        await Refuser(507, "trop.bin", 600, false);
        await Envoyer(fictive, id, Membre, "juste.bin", 400);
        await Refuser(507, "encore.bin", 100);
        fictive.Repertoires.Delete(id, Administrateur, "ok.bin");
        await Envoyer(fictive, id, Membre, "encore.bin", 100);

        fictive.Repertoires.EnregistrerLimites(id, new LimitesDossier(0, 0, 100, 0, []));
        var bob = new IdentiteDossiers("bob", Roles.Member, Roles.Member);
        await Envoyer(fictive, id, bob, "b1.bin", 60);
        await Assert.ThrowsAsync<RefusException>(() => Envoyer(fictive, id, bob, "b2.bin", 60));
        await Envoyer(fictive, id, bob, "b2.bin", 40);

        Assert.DoesNotContain(Directory.EnumerateFiles(fictive.Chemin("Nas")), fichier => fichier.EndsWith(".part"));
        VerifierRefus(400, () => fictive.Repertoires.EnregistrerLimites(id, new LimitesDossier(-1, 0, 0, 0, [])));
        VerifierRefus(400, () => fictive.Repertoires.EnregistrerLimites(id, new LimitesDossier(0, 0, 0, 0, ["a/b"])));
    }

    [Fact]
    public async Task An_interrupted_upload_does_not_count()
    {
        using var fictive = new BibliothequeFictive();
        var id = Partager(fictive).Id;
        fictive.Repertoires.EnregistrerLimites(id, new LimitesDossier(0, 0, 100, 0, []));

        await Assert.ThrowsAsync<RefusException>(() =>
            fictive.Repertoires.UploadAsync(
                id,
                Membre,
                "",
                "coupe.bin",
                new MemoryStream(new byte[10]),
                90,
                false,
                default
            )
        );

        await Envoyer(fictive, id, Membre, "entier.bin", 100);
    }

    /// <summary>
    /// Le système a le dernier mot : une règle RaxoShare ne donne pas un droit que le compte du serveur n'a pas, et ne
    /// change jamais les droits Windows du dossier.
    /// </summary>
    [Fact]
    public async Task System_rights_are_respected_and_never_changed()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var fictive = new BibliothequeFictive();
        var id = Partager(fictive).Id;
        var dossier = new DirectoryInfo(fictive.Chemin("Nas"));

        var interdiction = new FileSystemAccessRule(
            WindowsIdentity.GetCurrent().User!,
            FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories,
            AccessControlType.Deny
        );

        var securite = dossier.GetAccessControl();
        securite.AddAccessRule(interdiction);
        dossier.SetAccessControl(securite);

        try
        {
            var avant = dossier.GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);
            fictive.Repertoires.EnregistrerDroits(id, "", [PourRole(Roles.Member, DroitsDossier.Complets)]);
            var apres = dossier.GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);

            Assert.Equal(avant, apres);
            Assert.True(fictive.Repertoires.File_(id, Membre, "public.txt").Exists);
            Assert.False(fictive.Repertoires.Open(id, Membre, "").Share.CanWrite);
            Assert.NotNull(fictive.Repertoires.LireDroits(id, "").Problem);

            var refus = await Assert.ThrowsAsync<RefusException>(() => Envoyer(fictive, id, Membre, "a.txt", 1));
            Assert.Contains("système", refus.Message);
        }
        finally
        {
            securite = dossier.GetAccessControl();
            securite.RemoveAccessRule(interdiction);
            dossier.SetAccessControl(securite);
        }
    }

    [Fact]
    public async Task Rights_travel_through_the_api()
    {
        using var chef = essai.Connect("droits-api", out _);

        essai.Store.AddUser(
            essai.Founder(),
            new("lea-droits", "Léa", MotsDePasseEssai.Pour("lea"), Roles.Member)
        );

        using var lea = new ConnexionServeur(
            essai.Address,
            essai.Fingerprint,
            essai.Store.Login(new("lea-droits", MotsDePasseEssai.Pour("lea"), "PC-lea"))!.Token!
        );

        var id = (
            await chef.CreateShareAsync(
                new("Famille", "", TypesRepertoire.Files, ApparencesRepertoire.Binder, Roles.Admin, Roles.Admin)
            )
        ).Path;

        var idLea = essai.Store.Admin(essai.Founder()).Users.Single(membre => membre.Login == "lea-droits").Id;

        using var http = new HttpClient(
            new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true }
        )
        {
            BaseAddress = essai.Address,
        };

        async Task<HttpStatusCode> Regler(string jeton, List<RegleDroits> regles)
        {
            using var requete = new HttpRequestMessage(HttpMethod.Put, $"api/admin/shares/{id}/rights")
            {
                Content = JsonContent.Create(new ModificationDroits(regles)),
            };

            requete.Headers.Authorization = new("Bearer", jeton);
            using var reponse = await http.SendAsync(requete);

            return reponse.StatusCode;
        }

        var fondateur = essai.Store.Login(new(ServeurEssai.User, ServeurEssai.Password, "droits-http"))!.Token!;
        var jetonLea = essai.Store.Login(new("lea-droits", MotsDePasseEssai.Pour("lea"), "droits-lea"))!.Token!;

        Assert.Equal(HttpStatusCode.Forbidden, await Regler(jetonLea, []));
        Assert.Equal(HttpStatusCode.BadRequest, await Regler(fondateur, [PourCompte("inconnu", DroitsDossier.Lecture)]));

        Assert.Equal(
            HttpStatusCode.NoContent,
            await Regler(fondateur, [PourCompte(idLea, DroitsDossier.Complets)])
        );

        var fichier = Path.Combine(essai.Dir, "note.txt");
        File.WriteAllText(fichier, "bonjour", Encoding.UTF8);
        await lea.UploadShareAsync(id, "", fichier);

        var contenu = await lea.ShareItemsAsync(id, "");
        Assert.Equal(DroitsDossier.Complets, contenu.Share.Rights);
        Assert.False(contenu.Share.Library);

        // Un membre qui a le contrôle total supprime sans être administrateur, et le journal en garde la trace.
        await lea.DeleteShareItemAsync(id, "note.txt");
        Assert.Empty((await lea.ShareItemsAsync(id, "")).Items);

        Assert.Contains(essai.Store.AdminLog(essai.Founder()), entree =>
            entree.Actor == "Léa" && entree.Text.Contains("note.txt")
        );
    }
}
