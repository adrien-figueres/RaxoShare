using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using RaxoShare.Commun;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

/// <summary>Mises à jour lues sur un GitHub fictif, avec un service d'installation fictif.</summary>
public sealed class TestsMisesAJour(ServeurEssai essai) : IClassFixture<ServeurEssai>, IDisposable
{
    sealed class ReseauFictif(Func<HttpRequestMessage, HttpResponseMessage> repondre) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage requete,
            CancellationToken annulation
        ) => Task.FromResult(repondre(requete));
    }

    sealed class LanceurFictif : ILanceurInstallation
    {
        public bool Available { get; set; } = true;
        public int Demarrages { get; private set; }
        public CompteRenduInstallation CompteRendu { get; set; } = new("", "", null);

        public void Start()
        {
            Demarrages++;
        }

        public CompteRenduInstallation Read()
        {
            return CompteRendu;
        }
    }

    static readonly byte[] Paquet = "paquet du serveur"u8.ToArray();

    readonly string _donnees = Directory.CreateTempSubdirectory("raxo-maj-").FullName;
    readonly LanceurFictif _lanceur = new();
    string _etiquette = "v1.000.02";
    string? _empreinte = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Paquet));
    string _nomFichier = ReleasesGitHub.NomPaquet;
    byte[] _envoi = Paquet;
    bool _publiee = true;

    HttpResponseMessage Repondre(HttpRequestMessage requete)
    {
        var fichier = new Dictionary<string, object?>
        {
            ["name"] = _nomFichier,
            ["size"] = Paquet.Length,
            ["digest"] = _empreinte,
        };

        var release = new Dictionary<string, object?> { ["tag_name"] = _etiquette, ["assets"] = new[] { fichier } };

        if (!_publiee)
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        if (requete.RequestUri!.Host == "api.github.com")
        {
            Assert.Equal($"/repos/{ReleasesGitHub.Depot}/releases/latest", requete.RequestUri.AbsolutePath);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(release)),
            };
        }

        Assert.EndsWith($"/releases/download/{_etiquette}/{ReleasesGitHub.NomPaquet}", requete.RequestUri.AbsolutePath);

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(_envoi) };
    }

    ReleasesGitHub Releases()
    {
        return new ReleasesGitHub(new ReseauFictif(Repondre));
    }

    ServiceMisesAJour Service(string version, ConfigurationServeur? config = null)
    {
        return new ServiceMisesAJour(
            config ?? new ConfigurationServeur(_donnees),
            _donnees,
            Version.Parse(version),
            Releases(),
            _lanceur,
            essai.Backups,
            false,
            NullLogger<ServiceMisesAJour>.Instance
        );
    }

    [Fact]
    public async Task Une_version_plus_recente_est_proposee_puis_installee_une_seule_fois()
    {
        var service = Service("1.0.1");

        await service.CheckAsync(default);
        Assert.Equal("1.000.02", service.Status.Available);
        Assert.True(service.Status.Next > DateTimeOffset.Now);

        service.Install();
        Assert.Equal(1, _lanceur.Demarrages);
        Assert.True(service.Status.Running);
        Assert.Throws<RefusException>(service.Install);

        // Le serveur redémarre dans la nouvelle version : le service est rappelé, pour le ménage seulement.
        service = Service("1.0.2");
        service.Follow();
        Assert.False(service.Status.Running);
        Assert.Null(service.Status.Available);
        Assert.Null(service.Status.Error);
        Assert.Equal(2, _lanceur.Demarrages);
        Assert.Null(SuiviMiseAJour.Load(_donnees).Requested);
    }

    [Fact]
    public async Task L_etiquette_a_l_ancien_format_reste_lisible()
    {
        var service = Service("1.0.1");

        _etiquette = "v01.000.02";
        await service.CheckAsync(default);
        Assert.Equal("1.000.02", service.Status.Available);
    }

    [Theory]
    [InlineData("1.0.2")]
    [InlineData("1.1.1")]
    public async Task Une_version_egale_ou_plus_ancienne_est_ignoree(string installee)
    {
        var service = Service(installee);

        await service.CheckAsync(default);
        Assert.Null(service.Status.Available);
        Assert.Throws<RefusException>(service.Install);
        Assert.Equal(0, _lanceur.Demarrages);
    }

    [Fact]
    public async Task Un_echec_est_affiche_et_abandonne_apres_trois_essais()
    {
        var service = Service("1.0.1");
        await service.CheckAsync(default);

        for (var essaiCourant = 1; essaiCourant <= ServiceMisesAJour.EssaisMaximum; essaiCourant++)
        {
            Assert.NotNull(service.Status.Next);
            service.Install();
            _lanceur.CompteRendu = new("", "Disque plein.", DateTimeOffset.Now.AddSeconds(1));
            service.Follow();
            Assert.Equal("Disque plein.", service.Status.Error);
            Assert.False(service.Status.Running);
        }

        Assert.Null(service.Status.Next);

        // Une autre version repart de zéro.
        _etiquette = "v1.000.03";
        await service.CheckAsync(default);
        Assert.NotNull(service.Status.Next);
        Assert.Null(service.Status.Error);
    }

    [Fact]
    public async Task L_avancement_et_l_echec_sont_visibles_aussitot()
    {
        var service = Service("1.0.1");
        await service.CheckAsync(default);

        // Reste d'une installation précédente : il ne doit pas passer pour l'avancement de celle-ci.
        _lanceur.CompteRendu = new("Installation", "", DateTimeOffset.Now.AddMinutes(-5));
        service.Install();
        Assert.Equal("", service.Status.Step);

        _lanceur.CompteRendu = new("Téléchargement", "", DateTimeOffset.Now.AddSeconds(1), 42);
        service.DetectFailure();
        Assert.True(service.Status.Running);
        Assert.Equal("Téléchargement", service.Status.Step);
        Assert.Equal(42, service.Status.Progress);

        // Redémarré dans la nouvelle version, avant le ménage : plus rien n'est en cours.
        Assert.False(Service("1.0.2").Status.Running);

        _lanceur.CompteRendu = new("", "Disque plein.", DateTimeOffset.Now.AddSeconds(1));
        service.DetectFailure();
        Assert.False(service.Status.Running);
        Assert.Equal("Disque plein.", service.Status.Error);

        service.Install();
        Assert.True(service.Status.Running);
    }

    [Fact]
    public async Task Sans_accord_ou_sans_service_rien_n_est_prevu()
    {
        var config = new ConfigurationServeur(_donnees);
        var service = Service("1.0.1", config);

        await service.CheckAsync(default);
        service.SetPlan(new PlanMiseAJour(false, 5));
        Assert.Null(service.Status.Next);

        service.SetPlan(new PlanMiseAJour(true, 5));
        _lanceur.Available = false;
        Assert.Null(service.Status.Next);
        Assert.Throws<RefusException>(service.Install);
        Assert.Throws<RefusException>(() => service.SetPlan(new PlanMiseAJour(true, 24)));
    }

    [Fact]
    public void L_heure_choisie_est_toujours_apres_la_decouverte()
    {
        var matin = new DateTimeOffset(new DateTime(2026, 6, 10, 3, 30, 0, DateTimeKind.Local));

        Assert.Equal(new DateTime(2026, 6, 10, 5, 0, 0), ServiceMisesAJour.NextHour(matin, 5).DateTime);
        Assert.Equal(new DateTime(2026, 6, 11, 3, 0, 0), ServiceMisesAJour.NextHour(matin, 3).DateTime);
    }

    [Fact]
    public async Task Une_release_absente_ou_incomplete_est_refusee()
    {
        using var releases = Releases();

        _empreinte = null;
        await Assert.ThrowsAsync<RefusException>(() => releases.LatestAsync(default));

        _empreinte = "sha256:abc";
        await Assert.ThrowsAsync<RefusException>(() => releases.LatestAsync(default));

        _empreinte = "sha256:" + new string('0', 64);
        _nomFichier = "autre.msi";
        await Assert.ThrowsAsync<RefusException>(() => releases.LatestAsync(default));

        _nomFichier = ReleasesGitHub.NomPaquet;
        _etiquette = "v1/../../autre";
        await Assert.ThrowsAsync<RefusException>(() => releases.LatestAsync(default));

        _publiee = false;
        var service = Service("1.0.1");
        await Assert.ThrowsAsync<RefusException>(() => service.CheckAsync(default));
        Assert.Contains("dépôt est privé", service.Status.Error);
    }

    [Fact]
    public async Task Un_paquet_modifie_est_efface()
    {
        var destination = Path.Combine(_donnees, "serveur.msi");
        using var releases = Releases();
        var version = await releases.LatestAsync(default);

        var pourcentages = new List<int>();

        await releases.DownloadAsync(version, destination, default, pourcentages.Add);
        Assert.Equal(100, pourcentages[^1]);
        Assert.Equal(Paquet, File.ReadAllBytes(destination));

        _envoi = "paquet du pirate!"u8.ToArray();
        Assert.Equal(Paquet.Length, _envoi.Length);
        await Assert.ThrowsAsync<RefusException>(() => releases.DownloadAsync(version, destination, default));
        Assert.False(File.Exists(destination));
    }

    public void Dispose()
    {
        Directory.Delete(_donnees, true);
    }
}
