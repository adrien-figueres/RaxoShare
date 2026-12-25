using System.Text.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>
/// Compare ce que donne le serveur à ce qui a déjà été annoncé. L'état est gardé sur le disque : ce qui arrive pendant
/// que le PC est éteint est annoncé au démarrage suivant, une seule fois.
/// </summary>
public sealed class VeilleNouveautes
{
    const int MaxTexte = 200;

    /// <summary>Une annonce plus ancienne n'est pas nouvelle : elle réapparaît parce qu'une autre a été retirée.</summary>
    static readonly TimeSpan AgeMaximal = TimeSpan.FromDays(7);

    /// <summary>Une valeur null n'a pas encore été relevée : le premier passage n'annonce rien.</summary>
    sealed class Etat
    {
        public string Account { get; set; } = "";
        public Dictionary<string, DateTimeOffset> Messages { get; set; } = [];
        public HashSet<string>? Games { get; set; }
        public DateTimeOffset? Forums { get; set; }
        public HashSet<string>? News { get; set; }
        public string? Version { get; set; }
    }

    readonly string _fichier;
    readonly Etat _etat;

    /// <summary>Compte : serveur et membre. Un autre compte repart de zéro.</summary>
    public VeilleNouveautes(string fichier, string compte)
    {
        _fichier = fichier;
        _etat = Lire(fichier) is { } connu && connu.Account == compte ? connu : new() { Account = compte };
    }

    static Etat? Lire(string fichier)
    {
        try
        {
            return File.Exists(fichier) ? JsonSerializer.Deserialize<Etat>(File.ReadAllText(fichier)) : null;
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    void Enregistrer()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_fichier)!);
            File.WriteAllText(_fichier + ".tmp", JsonSerializer.Serialize(_etat));
            File.Move(_fichier + ".tmp", _fichier, true);
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            // Au pire, une nouveauté sera annoncée deux fois.
        }
    }

    public List<Nouveaute> Messages(IEnumerable<InfosConversation> conversations)
    {
        var nouveautes = new List<Nouveaute>();

        foreach (var conversation in conversations)
        {
            var auteur = conversation.With.Id ?? "";

            if (
                conversation.Unread == 0
                || conversation.LastMine
                || (_etat.Messages.TryGetValue(auteur, out var vu) && conversation.Date <= vu)
            )
            {
                continue;
            }

            _etat.Messages[auteur] = conversation.Date;

            nouveautes.Add(
                new(
                    TypesNouveaute.Message,
                    conversation.Unread == 1
                        ? conversation.With.Name
                        : $"{conversation.With.Name} ({conversation.Unread} messages non lus)",
                    Couper(conversation.LastText),
                    conversation.With.Id
                )
            );
        }

        if (nouveautes.Count > 0)
        {
            Enregistrer();
        }

        return nouveautes;
    }

    /// <summary>Une seule annonce, même si toute une console vient d'être ajoutée.</summary>
    public List<Nouveaute> Games(IReadOnlyCollection<InfosJeu> jeux)
    {
        if (jeux.Count == 0)
        {
            return []; // bibliothèque vide ou pas encore prête
        }

        if (_etat.Games is null)
        {
            _etat.Games = [.. jeux.Select(jeu => jeu.Id)];
            Enregistrer();
            return [];
        }

        // Un jeu retiré reste connu : le remettre ne l'annonce pas une seconde fois.
        var ajouts = jeux.Where(jeu => _etat.Games.Add(jeu.Id)).ToList();

        if (ajouts.Count == 0)
        {
            return [];
        }

        Enregistrer();

        if (ajouts is [var seul])
        {
            return [new(TypesNouveaute.Game, "Nouveau jeu", $"{seul.Title} ({seul.Platform})", seul.Id)];
        }

        var titres = string.Join(", ", ajouts.Take(3).Select(jeu => jeu.Title));

        var reste = (ajouts.Count - 3) switch
        {
            <= 0 => "",
            1 => " et 1 autre",
            var nombre => $" et {nombre} autres",
        };

        return [new(TypesNouveaute.Game, $"{ajouts.Count} nouveaux jeux", titres + reste)];
    }

    /// <summary>Le dernier sujet actif de chaque forum, sauf si la dernière réponse est de l'utilisateur.</summary>
    public List<Nouveaute> Forums(IEnumerable<InfosForum> forums, string monNom)
    {
        var sujets = forums.Select(forum => forum.Last).OfType<InfosSujet>().OrderBy(sujet => sujet.LastDate).ToList();
        var vu = _etat.Forums;
        var dernier = sujets.Count == 0 ? DateTimeOffset.MinValue : sujets[^1].LastDate;

        if (vu is not null && dernier <= vu)
        {
            return [];
        }

        _etat.Forums = dernier;
        Enregistrer();

        if (vu is null)
        {
            return [];
        }

        return
        [
            .. sujets
                .Where(sujet => sujet.LastDate > vu && sujet.LastAuthor != monNom)
                .Select(sujet => new Nouveaute(
                    TypesNouveaute.Forum,
                    sujet.Posts == 1 ? "Nouveau sujet sur le forum" : "Nouvelle réponse sur le forum",
                    $"{sujet.LastAuthor} : {sujet.Title}",
                    sujet.Id
                )),
        ];
    }

    /// <summary>Actualités et événements affichés sur l'accueil ou dans le Store.</summary>
    public List<Nouveaute> News(VitrineAffichee vitrine)
    {
        var annonces = vitrine
            .Home.Concat(vitrine.Store)
            .SelectMany(bloc => bloc.Items)
            .Where(element => element.Kind is TypesElementBloc.News or TypesElementBloc.Event)
            .DistinctBy(element => element.Id)
            .ToList();

        var premier = _etat.News is null;
        var connues = _etat.News ??= [];
        var ajouts = annonces.Where(annonce => connues.Add(annonce.Id)).ToList();

        if (premier || ajouts.Count > 0)
        {
            Enregistrer();
        }

        if (premier)
        {
            return [];
        }

        return
        [
            .. ajouts
                .Where(annonce => (annonce.End ?? annonce.Date) is not { } date || date > DateTimeOffset.Now - AgeMaximal)
                .Select(annonce => new Nouveaute(
                    TypesNouveaute.News,
                    annonce.Title,
                    annonce.Text != ""
                        ? Couper(annonce.Text)
                        : annonce.Kind == TypesElementBloc.Event ? "Nouvel événement" : "Nouvelle actualité",
                    annonce.Id
                )),
        ];
    }

    /// <summary>À n'appeler que si cette version est plus récente que celle installée.</summary>
    public List<Nouveaute> Update(string version)
    {
        if (_etat.Version == version)
        {
            return [];
        }

        _etat.Version = version;
        Enregistrer();

        return
        [
            new(
                TypesNouveaute.Update,
                $"Launcher RaxoShare {version} est disponible",
                "Ouvrez les réglages pour l'installer."
            ),
        ];
    }

    static string Couper(string texte)
    {
        texte = texte.ReplaceLineEndings(" ").Trim();

        if (texte.Length <= MaxTexte)
        {
            return texte;
        }

        // Ne pas couper un emoji en deux.
        var fin = char.IsHighSurrogate(texte[MaxTexte - 1]) ? MaxTexte - 1 : MaxTexte;
        return texte[..fin] + "…";
    }
}
