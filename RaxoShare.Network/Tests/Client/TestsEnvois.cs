using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.Network.Tests;

/// <summary>Envois du backoffice, du dépôt des fichiers sur le serveur jusqu'au PC qui les reçoit.</summary>
public class TestsEnvois(ServeurEssai essai) : IClassFixture<ServeurEssai>
{
    /// <summary>Un PC d'essai : son launcher, ses dossiers et ce qu'il reçoit.</summary>
    sealed class PosteEssai : IDisposable
    {
        public readonly string Racine;
        public readonly string Appareil;
        public readonly GestionnaireEnvoisRecus Envois;
        public readonly List<ReglagesEnvoi> Reglages = [];
        public bool ToutAccepter = true;

        readonly ConnexionServeur _serveur;
        readonly GestionnaireJeux _jeux;

        public PosteEssai(ServeurEssai essai, string nom)
        {
            Racine = Path.Combine(essai.Dir, nom);
            _serveur = essai.Connect(nom, out Appareil);

            _jeux = new(
                _serveur,
                new RepertoiresLocaux(
                    Racine,
                    new Dictionary<string, string>
                    {
                        [RepertoiresLocaux.Documents] = Path.Combine(Racine, "Fichiers"),
                    }
                )
            );

            Envois = new(_serveur, _jeux, Path.Combine(Racine, "envois.json"))
            {
                AcceptAll = () => ToutAccepter,
                ApplySettings = reglages =>
                {
                    Reglages.Add(reglages);
                    return Task.CompletedTask;
                },
            };
        }

        public EnvoiLocal Envoi(string id)
        {
            return Envois.List().Single(envoi => envoi.Id == id);
        }

        public string Fichier(string id, string chemin)
        {
            return Path.Combine(Envoi(id).Folder!, chemin);
        }

        public void Dispose()
        {
            Envois.Dispose();
            _jeux.Dispose();
            _serveur.Dispose();
        }
    }

    HttpClient Backoffice()
    {
        var http = new HttpClient(
            new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true }
        )
        {
            BaseAddress = new(essai.Address, "api/"),
        };

        var jeton = essai.Store.Login(new(ServeurEssai.User, ServeurEssai.Password, "backoffice"))!.Token;
        http.DefaultRequestHeaders.Authorization = new("Bearer", jeton);

        return http;
    }

    static ModificationEnvoi Demande(string genre, string titre = "Envoi", List<string>? membres = null)
    {
        return new(titre, "Bonjour", genre, null, null, false, null, membres);
    }

    static async Task<string> CreerAsync(HttpClient http, ModificationEnvoi demande)
    {
        var reponse = await http.PostAsJsonAsync("admin/deployments", demande);
        reponse.EnsureSuccessStatusCode();

        return (await reponse.Content.ReadFromJsonAsync<ReponseCreation>())!.Id;
    }

    static Task<HttpResponseMessage> DeposerAsync(
        HttpClient http,
        string id,
        string chemin,
        byte[] contenu,
        bool ouvrir = false
    )
    {
        var adresse = $"admin/deployments/{id}/file?path={Uri.EscapeDataString(chemin)}&extract={ouvrir}";

        return http.PutAsync(adresse, new ByteArrayContent(contenu));
    }

    static async Task DeposerTexteAsync(HttpClient http, string id, string chemin, string texte)
    {
        var reponse = await DeposerAsync(http, id, chemin, Encoding.UTF8.GetBytes(texte));
        reponse.EnsureSuccessStatusCode();
    }

    static async Task EnvoyerAsync(HttpClient http, string id)
    {
        var reponse = await http.PostAsync($"admin/deployments/{id}/send", null);
        reponse.EnsureSuccessStatusCode();
    }

    static async Task<string> EtatAsync(HttpClient http, string id, string appareil)
    {
        var envoi = await http.GetFromJsonAsync<EnvoiAdministre>("admin/deployments/" + id);

        return envoi!.Devices.Single(suivi => suivi.DeviceId == appareil).State;
    }

    [Fact]
    public async Task An_offline_pc_receives_the_software_when_it_comes_back()
    {
        using var http = Backoffice();
        using var poste = new PosteEssai(essai, "hors-ligne");
        var id = await CreerAsync(http, Demande(TypesEnvoi.Software, "Mon: logiciel"));

        await DeposerTexteAsync(http, id, "outil/outil.exe", "MZ");
        await DeposerTexteAsync(http, id, "outil/reglages.ini", "langue=fr");
        await DeposerTexteAsync(http, id, "outil/vide.txt", "");

        // Brouillon : aucun PC ne le voit.
        await poste.Envois.SynchronizeAsync();
        Assert.DoesNotContain(poste.Envois.List(), envoi => envoi.Id == id);

        await http.PutAsJsonAsync(
            "admin/deployments/" + id,
            Demande(TypesEnvoi.Software, "Mon: logiciel") with { Program = "outil/outil.exe" }
        );

        await EnvoyerAsync(http, id);
        Assert.Equal(EtatsEnvoi.Pending, await EtatAsync(http, id, poste.Appareil));

        // La commande attend le PC jusqu'à son retour.
        Assert.Contains(
            await essai.Store.WaitCommands(poste.Appareil, TimeSpan.Zero, default),
            commande => commande.Kind == TypesCommande.Deploy
        );

        await poste.Envois.SynchronizeAsync();
        Assert.Equal(EtatsEnvoi.Done, await EtatAsync(http, id, poste.Appareil));
        Assert.Equal("langue=fr", File.ReadAllText(poste.Fichier(id, "outil/reglages.ini")));
        Assert.True(File.Exists(poste.Fichier(id, "outil/vide.txt")));
        Assert.StartsWith(Path.Combine(poste.Racine, "Logiciels"), poste.Envoi(id).Folder);
        Assert.Equal("outil/outil.exe", poste.Envoi(id).Program);
    }

    [Fact]
    public async Task A_new_version_keeps_what_the_user_changed()
    {
        using var http = Backoffice();
        using var poste = new PosteEssai(essai, "version");
        var id = await CreerAsync(http, Demande(TypesEnvoi.Files));

        await DeposerTexteAsync(http, id, "a.txt", "a1");
        await DeposerTexteAsync(http, id, "b.txt", "b1");
        await DeposerTexteAsync(http, id, "ancien/c.txt", "c1");
        await EnvoyerAsync(http, id);
        await poste.Envois.SynchronizeAsync();
        File.WriteAllText(poste.Fichier(id, "b.txt"), "à moi");
        File.WriteAllText(poste.Fichier(id, "perso.txt"), "à moi aussi");

        await http.DeleteAsync($"admin/deployments/{id}/file?path=ancien");
        await DeposerTexteAsync(http, id, "a.txt", "a2");
        await DeposerTexteAsync(http, id, "b.txt", "b2");
        await EnvoyerAsync(http, id);
        await poste.Envois.SynchronizeAsync();
        Assert.Equal("a2", File.ReadAllText(poste.Fichier(id, "a.txt")));
        Assert.Equal("à moi", File.ReadAllText(poste.Fichier(id, "b.txt")));
        Assert.False(Directory.Exists(poste.Fichier(id, "ancien")));

        // Remplacement demandé : une copie est gardée.
        await http.PutAsJsonAsync("admin/deployments/" + id, Demande(TypesEnvoi.Files) with { Replace = true });
        await EnvoyerAsync(http, id);
        await poste.Envois.SynchronizeAsync();
        Assert.Equal("b2", File.ReadAllText(poste.Fichier(id, "b.txt")));
        Assert.Equal("à moi", File.ReadAllText(poste.Fichier(id, "b.txt.raxo-avant")));

        // Le retrait n'efface que ce que l'envoi a posé.
        var dossier = poste.Envoi(id).Folder!;
        Assert.Equal(2, await poste.Envois.RemoveAsync(id));
        Assert.False(File.Exists(Path.Combine(dossier, "a.txt")));
        Assert.Equal("à moi aussi", File.ReadAllText(Path.Combine(dossier, "perso.txt")));
        Assert.Equal(EtatsEnvoi.Removed, await EtatAsync(http, id, poste.Appareil));

        // Retiré par l'utilisateur : il ne revient pas tout seul.
        await poste.Envois.SynchronizeAsync();
        Assert.False(File.Exists(Path.Combine(dossier, "a.txt")));
    }

    [Fact]
    public async Task An_existing_folder_with_the_same_name_is_never_touched()
    {
        using var http = Backoffice();
        using var poste = new PosteEssai(essai, "homonyme");
        var existant = Path.Combine(poste.Racine, "Fichiers", "Vacances");
        var id = await CreerAsync(http, Demande(TypesEnvoi.Files, "Vacances"));

        Directory.CreateDirectory(existant);
        File.WriteAllText(Path.Combine(existant, "a.txt"), "d'origine");
        await DeposerTexteAsync(http, id, "a.txt", "du serveur");
        await EnvoyerAsync(http, id);
        await poste.Envois.SynchronizeAsync();

        Assert.Equal("d'origine", File.ReadAllText(Path.Combine(existant, "a.txt")));
        Assert.Equal(existant + " (2)", poste.Envoi(id).Folder);
    }

    [Fact]
    public async Task The_user_can_ask_to_accept_each_delivery()
    {
        using var http = Backoffice();
        using var poste = new PosteEssai(essai, "accord") { ToutAccepter = false };
        var accepte = await CreerAsync(http, Demande(TypesEnvoi.Files, "Accepté"));
        var refuse = await CreerAsync(http, Demande(TypesEnvoi.Files, "Refusé"));

        foreach (var id in new[] { accepte, refuse })
        {
            await DeposerTexteAsync(http, id, "a.txt", "a");
            await EnvoyerAsync(http, id);
        }

        await poste.Envois.SynchronizeAsync();
        Assert.Equal(EtatsEnvoi.Waiting, await EtatAsync(http, accepte, poste.Appareil));
        Assert.Null(poste.Envoi(accepte).Folder);

        await poste.Envois.RefuseAsync(refuse);
        await poste.Envois.AcceptAsync(accepte);
        Assert.Equal(EtatsEnvoi.Done, await EtatAsync(http, accepte, poste.Appareil));
        Assert.Equal(EtatsEnvoi.Refused, await EtatAsync(http, refuse, poste.Appareil));
        Assert.Null(poste.Envoi(refuse).Folder);
    }

    [Fact]
    public async Task Settings_are_applied_once()
    {
        using var http = Backoffice();
        using var poste = new PosteEssai(essai, "reglages");
        var demande = Demande(TypesEnvoi.Settings) with { Settings = new(Theme: "nuit", Sound: false) };
        var vide = Demande(TypesEnvoi.Settings) with { Settings = new() };
        var inconnu = Demande(TypesEnvoi.Settings) with { Settings = new(Theme: "inconnu") };

        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("admin/deployments", vide)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("admin/deployments", inconnu)).StatusCode);

        await EnvoyerAsync(http, await CreerAsync(http, demande));
        await poste.Envois.SynchronizeAsync();
        await poste.Envois.SynchronizeAsync();

        var recus = Assert.Single(poste.Reglages);
        Assert.Equal(("nuit", false, null), (recus.Theme, recus.Sound, recus.Fullscreen));
    }

    [Fact]
    public async Task Only_targeted_members_see_a_delivery_and_only_founders_send()
    {
        using var http = Backoffice();
        var fondateur = essai.Founder();
        essai.Store.AddUser(fondateur, new("lea", "Léa", MotsDePasseEssai.Pour("lea"), Roles.Admin));
        var lea = essai.Store.Recipients().Single(membre => membre.Name == "Léa").Id;
        var connexion = essai.Store.Login(new("lea", MotsDePasseEssai.Pour("lea"), "PC de Léa"))!;

        using var chezLea = new ConnexionServeur(essai.Address, essai.Fingerprint, connexion.Token);
        using var ailleurs = essai.Connect("ailleurs", out _);
        var id = await CreerAsync(http, Demande(TypesEnvoi.Files, "Pour Léa", [lea]));
        await DeposerTexteAsync(http, id, "secret.txt", "pour Léa");
        await EnvoyerAsync(http, id);

        var recu = (await chezLea.DeploymentsAsync()).Single(envoi => envoi.Id == id);
        var empreinte = recu.Files.Single().Sha256;
        Assert.DoesNotContain(await ailleurs.DeploymentsAsync(), envoi => envoi.Id == id);

        await Assert.ThrowsAsync<ErreurServeurException>(() =>
            ailleurs.OpenDeploymentFileAsync(id, empreinte, 0, default)
        );

        await Assert.ThrowsAsync<ErreurServeurException>(() =>
            chezLea.OpenDeploymentFileAsync(id, "envoi.json", 0, default)
        );

        // Une administratrice consulte, mais n'envoie pas.
        http.DefaultRequestHeaders.Authorization = new("Bearer", connexion.Token);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("admin/deployments")).StatusCode);

        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await http.PostAsync($"admin/deployments/{id}/send", null)).StatusCode
        );

        Assert.Equal(HttpStatusCode.Forbidden, (await DeposerAsync(http, id, "x.txt", [1])).StatusCode);
    }

    static byte[] Archive(params string[] noms)
    {
        using var memoire = new MemoryStream();

        using (var zip = new ZipArchive(memoire, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var nom in noms)
            {
                using var sortie = new StreamWriter(zip.CreateEntry(nom).Open());
                sortie.Write("contenu de " + nom);
            }
        }

        return memoire.ToArray();
    }

    [Fact]
    public async Task A_zip_is_opened_and_cannot_write_outside_its_folder()
    {
        using var http = Backoffice();
        var id = await CreerAsync(http, Demande(TypesEnvoi.Software));

        (await DeposerAsync(http, id, "l.zip", Archive("app/app.exe", "app/data/x.dat"), true)).EnsureSuccessStatusCode();

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await DeposerAsync(http, id, "l.zip", Archive("bon.txt", "../../mauvais.exe"), true)).StatusCode
        );

        Assert.Equal(HttpStatusCode.BadRequest, (await DeposerAsync(http, id, "l.zip", [1, 2, 3], true)).StatusCode);
        var envoi = await http.GetFromJsonAsync<EnvoiAdministre>("admin/deployments/" + id);
        Assert.Equal(["app/app.exe", "app/data/x.dat"], envoi!.Files.Select(fichier => fichier.Path));
        Assert.Equal(["app/app.exe"], envoi.Programs);
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("a/../../x")]
    [InlineData("C:/x")]
    [InlineData("/x")]
    [InlineData("a\\x")]
    [InlineData("a//x")]
    [InlineData("NUL.txt")]
    [InlineData("dossier./x")]
    public async Task Hostile_paths_are_refused(string chemin)
    {
        using var http = Backoffice();
        var id = await CreerAsync(http, Demande(TypesEnvoi.Files));

        Assert.False(CheminsEnvoi.IsValid(chemin));
        Assert.Equal(HttpStatusCode.BadRequest, (await DeposerAsync(http, id, chemin, [1])).StatusCode);
    }

    [Fact]
    public async Task A_damaged_or_interrupted_transfer_is_never_installed()
    {
        using var http = Backoffice();
        using var poste = new PosteEssai(essai, "coupure");
        var id = await CreerAsync(http, Demande(TypesEnvoi.Files));
        var texte = new string('x', 500_000);

        await DeposerTexteAsync(http, id, "gros.txt", texte);
        await EnvoyerAsync(http, id);

        // Le contenu est abîmé sur le disque du serveur.
        var empreinte = (await http.GetFromJsonAsync<EnvoiAdministre>("admin/deployments/" + id))!.Files[0].Sha256;
        var contenu = Path.Combine(essai.Dir, "data", "envois", id, empreinte);
        File.WriteAllText(contenu, new string('y', 500_000));
        await poste.Envois.SynchronizeAsync();
        Assert.Equal(EtatsEnvoi.Failed, await EtatAsync(http, id, poste.Appareil));
        Assert.False(File.Exists(poste.Fichier(id, "gros.txt")));

        // Reprise d'un transfert coupé au milieu.
        File.WriteAllText(contenu, texte);
        File.WriteAllText(poste.Fichier(id, $"gros.txt.{empreinte[..8]}.raxopart"), texte[..200_000]);
        await poste.Envois.AcceptAsync(id);
        Assert.Equal(texte, File.ReadAllText(poste.Fichier(id, "gros.txt")));
        Assert.Equal(EtatsEnvoi.Done, await EtatAsync(http, id, poste.Appareil));
        Assert.Single(Directory.GetFiles(poste.Envoi(id).Folder!));
    }

    [Fact]
    public async Task A_stopped_delivery_is_no_longer_offered()
    {
        using var http = Backoffice();
        using var poste = new PosteEssai(essai, "arret") { ToutAccepter = false };
        var id = await CreerAsync(http, Demande(TypesEnvoi.Files));

        await DeposerTexteAsync(http, id, "a.txt", "a");
        await EnvoyerAsync(http, id);
        await poste.Envois.SynchronizeAsync();
        Assert.Contains(poste.Envois.List(), envoi => envoi.Id == id);

        await http.PostAsync($"admin/deployments/{id}/pause", null);
        await poste.Envois.SynchronizeAsync();
        Assert.DoesNotContain(poste.Envois.List(), envoi => envoi.Id == id);
    }
}
