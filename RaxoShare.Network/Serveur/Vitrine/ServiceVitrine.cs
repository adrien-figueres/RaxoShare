using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Accueil et Store composés dans le backoffice : brouillon, version publiée, actualités, événements et tendances.
/// Chaque personne ne reçoit que ce que son rôle lui permet de voir.</summary>
public sealed partial class ServiceVitrine
{
    const int MaxBlocs = 40;
    const int MaxElements = 60;
    const int MaxArticles = 300;

    const string NomFichier = "vitrine.json";
    static readonly TimeSpan Recent = TimeSpan.FromSeconds(8);

    readonly Lock _verrou = new();
    readonly string _fichier;
    readonly Bibliotheque _bibliotheque;
    readonly GestionnaireRepertoires _partages;
    readonly DepotMembres _depot;
    readonly Dictionary<string, (DateTime At, VitrineAffichee View)> _vues = [];
    TaskCompletionSource _change = Nouveau();
    DonneesVitrine _donnees;

    /// <summary>Images envoyées depuis le backoffice.</summary>
    public string Images { get; }

    public ServiceVitrine(
        string donnees,
        Bibliotheque bibliotheque,
        GestionnaireRepertoires partages,
        DepotMembres depot
    )
    {
        _bibliotheque = bibliotheque;
        _partages = partages;
        _depot = depot;
        _fichier = Path.Combine(donnees, NomFichier);
        Images = Path.Combine(donnees, "vitrine");
        Directory.CreateDirectory(Images);

        if (File.Exists(_fichier))
        {
            _donnees = JsonSerializer.Deserialize<DonneesVitrine>(File.ReadAllText(_fichier)) ?? new();
        }
        else
        {
            _donnees = new();
        }
    }

    static TaskCompletionSource Nouveau() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    static string NouvelIdentifiant() => Guid.NewGuid().ToString("n")[..12];

    [GeneratedRegex(@"^[0-9a-f]{32}\.(jpg|png)$")]
    private static partial Regex ImageName();

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexColor();

    // ---------- pages d'origine : celles du launcher avant tout réglage ----------
    public static List<Bloc> DefaultHome =>
        [
            new("accueil-une", TypesBloc.Hero, Source: SourcesBloc.Auto, Limit: 6),
            new("accueil-reprendre", TypesBloc.Resume, "Reprendre", Limit: 10),
            new("accueil-installes", TypesBloc.Installed, "Sur ce PC"),
            new(
                "accueil-news",
                TypesBloc.News,
                "Actualités",
                Source: SourcesBloc.Latest,
                Style: StylesBloc.Cards,
                Limit: 6
            ),
            new("accueil-evenements", TypesBloc.Events, "Événements", Limit: 4),
            new(
                "accueil-ajouts",
                TypesBloc.Games,
                "Derniers ajouts",
                Source: SourcesBloc.New,
                Style: StylesBloc.Boxes,
                Limit: 14
            ),
            new("accueil-ligne", TypesBloc.Online, "En ligne maintenant", Limit: 8),
        ];

    public static List<Bloc> DefaultStore =>
        [
            new("store-presentoir", TypesBloc.Games, Source: SourcesBloc.New, Style: StylesBloc.Deck, Limit: 15),
            new("store-consoles", TypesBloc.Consoles, "Par console"),
            new(
                "store-tendances",
                TypesBloc.Games,
                "Les plus joués ici",
                Source: SourcesBloc.Trends,
                Style: StylesBloc.Boxes,
                Limit: 12
            ),
            new(
                "store-images",
                TypesBloc.Games,
                "En images",
                Source: SourcesBloc.New,
                Style: StylesBloc.Wide,
                Limit: 14
            ),
            new("store-rayons", TypesBloc.Platforms, Limit: 20),
        ];

    // ---------- enregistrement ----------
    void Enregistrer(DonneesVitrine suivant)
    {
        File.WriteAllText(_fichier + ".tmp", JsonSerializer.Serialize(suivant));
        File.Move(_fichier + ".tmp", _fichier, true);
        _donnees = suivant;
        Actualiser();
    }

    /// <summary>Oublie les pages préparées et réveille les launchers en attente.</summary>
    void Actualiser()
    {
        _vues.Clear();
        var ancien = _change;
        _change = Nouveau();
        ancien.TrySetResult();
    }

    public AdministrationVitrine Admin()
    {
        lock (_verrou)
        {
            return new(
                _donnees.Revision,
                _donnees.Home,
                _donnees.Store,
                !SontIdentiques(_donnees.Home, _donnees.LiveHome)
                    || !SontIdentiques(_donnees.Store, _donnees.LiveStore),
                _donnees.Published,
                _donnees.PublishedBy,
                _donnees.Articles,
                _donnees.Trends
            );
        }
    }

    /// <summary>Pages publiées, pour abandonner un brouillon.</summary>
    public EnregistrementVitrine Live()
    {
        lock (_verrou)
        {
            return new(_donnees.Revision, _donnees.LiveHome, _donnees.LiveStore, false);
        }
    }

    static bool SontIdentiques(List<Bloc> premiers, List<Bloc> seconds) =>
        JsonSerializer.Serialize(premiers) == JsonSerializer.Serialize(seconds);

    public AdministrationVitrine SetPages(EnregistrementVitrine vitrine, string auteur)
    {
        var accueil = Nettoyer(vitrine.Home);
        var depot = Nettoyer(vitrine.Store);

        lock (_verrou)
        {
            if (vitrine.Revision != _donnees.Revision)
            {
                throw new RefusException(
                    "Un autre administrateur vient de modifier ces pages. Rechargez l'éditeur pour voir ses changements.",
                    409
                );
            }

            var suivant = _donnees with { Revision = _donnees.Revision + 1, Home = accueil, Store = depot };

            if (vitrine.Publish)
            {
                suivant = suivant with
                {
                    LiveHome = accueil,
                    LiveStore = depot,
                    Published = DateTimeOffset.UtcNow,
                    PublishedBy = auteur,
                };
            }

            Enregistrer(suivant);
            return Admin();
        }
    }

    static string Raccourcir(string? texte, int maximum, string nomChamp)
    {
        texte = (texte ?? "").Trim();

        if (texte.Length > maximum)
        {
            throw new RefusException($"{nomChamp} : {maximum} caractères au maximum.");
        }

        return texte;
    }

    string VerifierImage(string? image)
    {
        image = Raccourcir(image, 600, "Image");

        bool imageReconnue;

        if (image.StartsWith("up:"))
        {
            imageReconnue = ImageName().IsMatch(image[3..]);
        }
        else
        {
            imageReconnue =
                image == ""
                || image.StartsWith("game:")
                || image.StartsWith("share:");
        }

        if (imageReconnue)
        {
            return image;
        }

        throw new RefusException("Image inconnue.");
    }

    static string VerifierLien(string? lien)
    {
        lien = Raccourcir(lien, 600, "Lien");

        // Jamais d'adresse internet : un lien reste dans le launcher.
        if (
            lien == ""
            || new[] { "game:", "share:", "platform:", "article:", "page:" }.Any(prefixe =>
                lien.StartsWith(prefixe) && lien.Length > prefixe.Length
            )
        )
        {
            return lien;
        }

        throw new RefusException("Lien inconnu.");
    }

    // ---------- actualités, événements, tendances ----------
    public Article SaveArticle(string? id, Article article)
    {
        if (article.Kind is not (TypesElementBloc.News or TypesElementBloc.Event))
        {
            throw new RefusException("Type inconnu.");
        }

        var titre = Raccourcir(article.Title, 100, "Titre");

        if (titre == "")
        {
            throw new RefusException("Donnez un titre.");
        }

        if (article.End < article.Date)
        {
            throw new RefusException("La fin doit venir après le début.");
        }

        var propre = article with
        {
            Id = id ?? NouvelIdentifiant(),
            Title = titre,
            Text = Raccourcir(article.Text, 8000, "Texte"),
            Image = VerifierImage(article.Image),
            Link = VerifierLien(article.Link),
            Button = Raccourcir(article.Button, 40, "Bouton"),
            Date = article.Date == default ? DateTimeOffset.UtcNow : article.Date,
            End = article.Kind == TypesElementBloc.Event ? article.End : null,
        };

        lock (_verrou)
        {
            if (id is not null && _donnees.Articles.All(articleCourant => articleCourant.Id != id))
            {
                throw new RefusException("Article inconnu.", 404);
            }

            if (id is null && _donnees.Articles.Count >= MaxArticles)
            {
                throw new RefusException($"{MaxArticles} articles au maximum : supprimez les plus anciens.");
            }

            Enregistrer(
                _donnees with
                {
                    Articles =
                    [
                        .. _donnees
                            .Articles
                            .Where(articleCourant => articleCourant.Id != id)
                            .Append(propre)
                            .OrderByDescending(articleCourant => articleCourant.Date),
                    ],
                }
            );
        }

        return propre;
    }

    public Article DeleteArticle(string id)
    {
        lock (_verrou)
        {
            var article = _donnees.Articles.FirstOrDefault(articleCourant => articleCourant.Id == id)
                ?? throw new RefusException("Article inconnu.", 404);

            Enregistrer(
                _donnees with
                {
                    Articles = [.. _donnees.Articles.Where(articleCourant => articleCourant.Id != id)],
                }
            );

            return article;
        }
    }

    public void SetTrends(ReglagesTendances tendances)
    {
        if (
            tendances.Days is not (0 or 7 or 30 or 90)
            || tendances.Pinned is null
            || tendances.Excluded is null
            || tendances.Pinned.Count > MaxElements
            || tendances.Excluded.Count > 500
            || tendances.Pinned.Concat(tendances.Excluded).Any(valeur => valeur is null or { Length: > 100 })
        )
        {
            throw new RefusException("Réglage de tendances incorrect.");
        }

        lock (_verrou)
        {
            Enregistrer(
                _donnees with
                {
                    Trends = tendances with
                    {
                        Pinned = [.. tendances.Pinned.Distinct()],
                        Excluded = [.. tendances.Excluded.Distinct().Except(tendances.Pinned)],
                    },
                }
            );
        }
    }

    // ---------- images envoyées ----------
    public string? ImagePath(string nom)
    {
        if (
            ImageName().IsMatch(nom)
            && Path.Combine(Images, nom) is var prefixe
            && File.Exists(prefixe)
        )
        {
            return prefixe;
        }

        return null;
    }

    /// <summary>Redessine l'image envoyée, puis l'enregistre. Renvoie sa référence.</summary>
    public string AddImage(byte[] donnees)
    {
        var png = donnees.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]);
        var propre = Miniatures.Redraw(new MemoryStream(donnees), 2200, png)
            ?? throw new RefusException("Cette image est illisible.");
        var nom = Guid.NewGuid().ToString("n") + (png ? ".png" : ".jpg");
        File.WriteAllBytes(Path.Combine(Images, nom), propre);

        lock (_verrou)
        {
            RetirerImagesInutiles();
        }

        return "up:" + nom;
    }

    static IEnumerable<string> ImagesEnvoyees(DonneesVitrine donnees) =>
        new[] { donnees.Home, donnees.Store, donnees.LiveHome, donnees.LiveStore }
            .SelectMany(page => page)
            .SelectMany(bloc =>
                (bloc.Items ?? [])
                    .Where(element => element.Kind == TypesElementBloc.Image)
                    .Select(element => "up:" + element.Id)
                    .Append(bloc.Image)
                    .Concat((bloc.Parts ?? []).Select(place => place.Image))
            )
            .Concat(donnees.Articles.Select(article => article.Image))
            .Where(identifiant => identifiant.StartsWith("up:"))
            .Select(identifiant => identifiant[3..])
            .Where(nom => ImageName().IsMatch(nom))
            .Distinct();

    /// <summary>
    /// Supprime les images que plus rien n'affiche. Une semaine de délai laisse le temps d'annuler un changement.
    /// </summary>
    void RetirerImagesInutiles()
    {
        var utilises = ImagesEnvoyees(_donnees).ToHashSet();

        foreach (var fichier in new DirectoryInfo(Images).EnumerateFiles())
        {
            if (!utilises.Contains(fichier.Name) && fichier.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-7))
            {
                try
                {
                    fichier.Delete();
                }
                catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
                {
                    // en cours de lecture
                }
            }
        }
    }

    // ---------- sauvegarde ----------
    public (byte[] Data, List<string> Images) Export()
    {
        lock (_verrou)
        {
            return (
                JsonSerializer.SerializeToUtf8Bytes(_donnees),
                [.. ImagesEnvoyees(_donnees).Select(ImagePath).OfType<string>()]
            );
        }
    }

    public void Import(byte[] json, Func<string, byte[]?> ouvrir)
    {
        var donnees = JsonSerializer.Deserialize<DonneesVitrine>(json)
            ?? throw new RefusException("Cette sauvegarde est illisible.");

        lock (_verrou)
        {
            foreach (var nom in ImagesEnvoyees(donnees))
            {
                if (ImagePath(nom) is null && ouvrir(nom) is { } image)
                {
                    File.WriteAllBytes(Path.Combine(Images, nom), image);
                }
            }

            // Une révision neuve oblige les éditeurs ouverts à recharger.
            Enregistrer(donnees with { Revision = Math.Max(donnees.Revision, _donnees.Revision) + 1 });
        }
    }

    // ---------- pages prêtes à afficher ----------
    public VitrineAffichee View(IdentiteDossiers identite)
    {
        // Une seule page par rôle, sauf pour ceux qui ont des droits à eux dans un dossier partagé.
        var cle = _partages.CleDeVue(identite);

        lock (_verrou)
        {
            if (_vues.TryGetValue(cle, out var preparee) && DateTime.UtcNow - preparee.At < Recent)
            {
                return preparee.View;
            }

            var rendu = new Rendu(this, identite, pourEditeur: false);
            var accueil = rendu.Page(_donnees.LiveHome, estAccueil: true);
            var depot = rendu.Page(_donnees.LiveStore, estAccueil: false);
            byte[] contenu = JsonSerializer.SerializeToUtf8Bytes((List<List<BlocAffiche>>)[accueil, depot]);
            string empreinte = Convert.ToHexString(SHA256.HashData(contenu))[..16];
            var vue = new VitrineAffichee(empreinte, accueil, depot);
            _vues[cle] = (DateTime.UtcNow, vue);

            return vue;
        }
    }

    /// <summary>
    /// Attend que la page change par rapport à la version connue ; null si rien n'a changé pendant ce temps.
    /// </summary>
    public async Task<VitrineAffichee?> WaitAsync(
        Func<IdentiteDossiers> identite,
        string? connus,
        TimeSpan limite,
        CancellationToken annulation
    )
    {
        var fin = DateTime.UtcNow + limite;

        while (true)
        {
            Task change;

            lock (_verrou)
            {
                change = _change.Task;
            }

            // Le rôle est relu à chaque passage : un compte peut changer de droits pendant l'attente.
            if (View(identite()) is var vitrine && vitrine.Version != connus)
            {
                return vitrine;
            }

            var gauche = fin - DateTime.UtcNow;

            if (gauche <= TimeSpan.Zero)
            {
                return null;
            }

            await Task.WhenAny(change, Task.Delay(gauche, annulation));
            annulation.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Annonce ouverte par un lien. Une actualité pas encore parue reste inconnue.</summary>
    public ElementAffiche ArticleOf(string id, IdentiteDossiers identite)
    {
        var annonceSeule = new Bloc(
            "lien",
            TypesBloc.News,
            Source: SourcesBloc.Manual,
            Items: [new(TypesElementBloc.News, id)]
        );

        lock (_verrou)
        {
            var vue = new Rendu(this, identite, pourEditeur: false).Page([annonceSeule], estAccueil: false)[0];

            return vue.Items.FirstOrDefault() ?? throw new RefusException("Annonce inconnue.", 404);
        }
    }

    public List<BlocAffiche> Preview(List<Bloc> blocs, string role, bool estAccueil = false)
    {
        var blocsVerifies = Nettoyer(blocs);

        lock (_verrou)
        {
            return new Rendu(this, IdentiteDossiers.DuRole(role), pourEditeur: true).Page(blocsVerifies, estAccueil);
        }
    }
}
