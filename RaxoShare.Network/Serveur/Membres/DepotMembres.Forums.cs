using System.Text.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Forums, messages privés et signalements. Comme ailleurs, chaque méthode vérifie les droits.</summary>
public sealed partial class DepotMembres
{
    const int TaillePage = 20;
    const int MaxTexteForum = 5000;
    const int MaxMessage = 2000;
    const int MaxTitre = 100;
    const int MaxForums = 30;
    const int MaxSignalements = 500;
    const int ParMinute = 12;

    DonneesCommunaute _communaute = new();
    readonly Dictionary<string, Queue<DateTimeOffset>> _rythme = [];

    internal static string NewId() => Guid.NewGuid().ToString("n");

    static DonneesCommunaute LireCommunaute(string fichier)
    {
        if (File.Exists(fichier))
        {
            return JsonSerializer.Deserialize<DonneesCommunaute>(File.ReadAllText(fichier)) ?? new();
        }

        return DonneesCommunaute.Default();
    }

    void EnregistrerCommunaute()
    {
        File.WriteAllText(_fichierCommunaute + ".tmp", JsonSerializer.Serialize(_communaute));
        File.Move(_fichierCommunaute + ".tmp", _fichierCommunaute, true);
    }

    static string Exiger(string? texte, int maximum, string empty)
    {
        texte = (texte ?? "").Trim();

        if (texte == "")
        {
            throw new RefusException(empty);
        }

        if (texte.Length <= maximum)
        {
            return texte;
        }

        throw new RefusException($"Texte trop long ({maximum} caractères au maximum).");
    }

    /// <summary>Freine l'envoi en rafale.</summary>
    void Ralentir(Compte membre)
    {
        if (!_rythme.TryGetValue(membre.Id, out var file))
        {
            _rythme[membre.Id] = file = new();
        }

        while (file.TryPeek(out var date) && date < Maintenant.AddMinutes(-1))
        {
            file.Dequeue();
        }

        if (file.Count >= ParMinute)
        {
            throw new RefusException("Vous écrivez trop vite. Attendez un instant.", 429);
        }

        file.Enqueue(Maintenant);
    }

    Auteur AuteurDe(string id)
    {
        if (Trouver(id) is { } membre)
        {
            return new(membre.Id, membre.Name, membre.Color, membre.Avatar, membre.Role, Insigne(membre));
        }

        return new(null, "Compte supprimé", Palette.Colors[^1], null, Roles.Member);
    }

    static bool EstModerateur(Compte? membre) => membre is not null && Roles.AtLeast(membre.Role, Roles.Moderator);

    /// <summary>Peut modérer un contenu de cet auteur : lui-même, un rang inférieur, ou un compte supprimé.</summary>
    bool PeutRetirer(Compte? acteur, string idAuteur) =>
        EstModerateur(acteur)
        && (
            Trouver(idAuteur) is not { } membre
            || membre == acteur
            || PeutGerer(acteur!, membre)
        );

    // ---------- forums ----------
    void ExigerForums()
    {
        if (!Config.Current.Forums)
        {
            throw new RefusException("Les forums sont fermés sur ce serveur.", 403);
        }
    }

    DonneesCommunaute.Forum ForumDe(string id) =>
        _communaute.Forums.FirstOrDefault(forum => forum.Id == id) ?? throw new RefusException("Forum inconnu.", 404);

    DonneesCommunaute.Topic SujetDe(string id) =>
        _communaute.Topics.FirstOrDefault(sujet => sujet.Id == id)
        ?? throw new RefusException("Ce sujet n'existe plus.", 404);

    (DonneesCommunaute.Topic Topic, DonneesCommunaute.Post Post) MessageDe(string id)
    {
        foreach (var sujet in _communaute.Topics)
        {
            if (sujet.Posts.FirstOrDefault(message => message.Id == id) is { } messageCourant)
            {
                return (sujet, messageCourant);
            }
        }

        throw new RefusException("Ce message n'existe plus.", 404);
    }

    bool PeutCreer(Compte? membre, DonneesCommunaute.Forum forum) =>
        membre is not null
        && (
            EstModerateur(membre)
            || (!forum.Locked && Config.Current.MembersCreateTopics)
        );

    static bool PeutRepondre(Compte? membre, DonneesCommunaute.Topic sujet, DonneesCommunaute.Forum forum) =>
        membre is not null
        && (EstModerateur(membre) || !(sujet.Locked || forum.Locked));

    bool PeutSupprimer(
        Compte? membre,
        DonneesCommunaute.Topic sujet,
        DonneesCommunaute.Post message,
        DonneesCommunaute.Forum forum
    ) =>
        PeutRetirer(membre, message.AuthorId)
        || (
            message.AuthorId == membre?.Id
            && PeutRepondre(membre, sujet, forum)
            && (message != sujet.Posts[0] || sujet.Posts.Count == 1)
        );

    InfosSujet Informations(DonneesCommunaute.Topic sujet) =>
        new(
            sujet.Id,
            sujet.ForumId,
            sujet.Title,
            AuteurDe(sujet.Posts[0].AuthorId),
            sujet.Posts[0].Date,
            sujet.Posts[^1].Date,
            AuteurDe(sujet.Posts[^1].AuthorId).Name,
            sujet.Posts.Count,
            sujet.Pinned,
            sujet.Locked
        );

    InfosForum Informations(DonneesCommunaute.Forum forum, Compte? membre)
    {
        var sujets = _communaute.Topics.Where(sujet => sujet.ForumId == forum.Id).ToList();

        return new(
            forum.Id,
            forum.Name,
            forum.Description,
            forum.Locked,
            sujets.Count,
            sujets.Sum(sujet => sujet.Posts.Count),
            sujets.MaxBy(sujet => sujet.Posts[^1].Date) is { } dernier ? Informations(dernier) : null,
            PeutCreer(membre, forum)
        );
    }

    static int Pages(int compte) => Math.Max(1, (compte + TaillePage - 1) / TaillePage);

    public List<InfosForum> Forums(SessionCompte session)
    {
        lock (_verrou)
        {
            ExigerForums();
            return [.. _communaute.Forums.Select(forum => Informations(forum, Trouver(session.UserId)))];
        }
    }

    public ListeSujets Topics(SessionCompte session, string forum, int page)
    {
        lock (_verrou)
        {
            ExigerForums();
            var forumCourant = ForumDe(forum);

            var liste = _communaute
                .Topics
                .Where(sujet => sujet.ForumId == forumCourant.Id)
                .OrderByDescending(sujet => sujet.Pinned)
                .ThenByDescending(sujet => sujet.Posts[^1].Date)
                .ToList();

            var pages = Pages(liste.Count);
            page = Math.Clamp(page, 1, pages);

            return new(
                Informations(forumCourant, Trouver(session.UserId)),
                [
                    .. liste
                        .Skip((page - 1) * TaillePage)
                        .Take(TaillePage)
                        .Select(Informations),
                ],
                page,
                pages
            );
        }
    }

    /// <summary>Messages d'un sujet ; page 0 pour la dernière.</summary>
    public ContenuSujet ReadTopic(SessionCompte session, string id, int page)
    {
        lock (_verrou)
        {
            ExigerForums();
            var sujet = SujetDe(id);
            var membre = Trouver(session.UserId);
            var forum = ForumDe(sujet.ForumId);
            var pages = Pages(sujet.Posts.Count);
            page = page <= 0 ? pages : Math.Min(page, pages);
            var reponse = PeutRepondre(membre, sujet, forum);

            return new(
                Informations(sujet),
                forum.Name,
                [
                    .. sujet
                        .Posts
                        .Skip((page - 1) * TaillePage)
                        .Take(TaillePage)
                        .Select(message => new MessageForum(
                            message.Id,
                            AuteurDe(message.AuthorId),
                            message.Text,
                            message.Date,
                            message.Edited,
                            message.AuthorId == membre?.Id,
                            message.AuthorId == membre?.Id && reponse,
                            PeutSupprimer(membre, sujet, message, forum)
                        )),
                ],
                page,
                pages,
                reponse,
                PeutRetirer(membre, sujet.Posts[0].AuthorId)
            );
        }
    }

    public ReponseCreation CreateTopic(SessionCompte session, string forum, DemandeSujet demande)
    {
        lock (_verrou)
        {
            ExigerForums();
            var membre = ExigerMembre(session);
            var forumCourant = ForumDe(forum);

            if (!PeutCreer(membre, forumCourant))
            {
                throw new RefusException("Vous ne pouvez pas ouvrir de sujet dans ce forum.", 403);
            }

            var sujet = new DonneesCommunaute.Topic
            {
                ForumId = forumCourant.Id,
                Title = Exiger(demande.Title, MaxTitre, "Donnez un titre au sujet.").ReplaceLineEndings(" "),
                Posts =
                [
                    new() { AuthorId = membre.Id, Text = Exiger(demande.Text, MaxTexteForum, "Écrivez un message.") },
                ],
            };

            Ralentir(membre);
            _communaute.Topics.Add(sujet);
            EnregistrerCommunaute();
            return new(sujet.Id);
        }
    }

    public ReponseCreation Reply(SessionCompte session, string sujet, DemandeTexte demande)
    {
        lock (_verrou)
        {
            ExigerForums();
            var membre = ExigerMembre(session);
            var sujetCourant = SujetDe(sujet);

            if (!PeutRepondre(membre, sujetCourant, ForumDe(sujetCourant.ForumId)))
            {
                throw new RefusException("Ce sujet est fermé.", 403);
            }

            var message = new DonneesCommunaute.Post
            {
                AuthorId = membre.Id,
                Text = Exiger(demande.Text, MaxTexteForum, "Écrivez un message."),
            };

            Ralentir(membre);
            sujetCourant.Posts.Add(message);
            EnregistrerCommunaute();
            return new(message.Id);
        }
    }

    public void EditPost(SessionCompte session, string id, DemandeTexte demande)
    {
        lock (_verrou)
        {
            ExigerForums();
            var membre = ExigerMembre(session);
            var (sujet, message) = MessageDe(id);

            if (message.AuthorId != membre.Id || !PeutRepondre(membre, sujet, ForumDe(sujet.ForumId)))
            {
                throw new RefusException("Vous ne pouvez pas modifier ce message.", 403);
            }

            message.Text = Exiger(demande.Text, MaxTexteForum, "Écrivez un message.");
            message.Edited = true;
            EnregistrerCommunaute();
        }
    }

    /// <summary>Supprime un message. Supprimer le premier supprime tout le sujet.</summary>
    public void DeletePost(SessionCompte session, string id)
    {
        lock (_verrou)
        {
            var membre = ExigerMembre(session);
            var (sujet, message) = MessageDe(id);

            if (!PeutSupprimer(membre, sujet, message, ForumDe(sujet.ForumId)))
            {
                throw new RefusException("Vous ne pouvez pas supprimer ce message.", 403);
            }

            var toutEntier = message == sujet.Posts[0];

            _communaute.Reports.RemoveAll(signalement =>
                signalement.TargetId == id
                || (toutEntier && sujet.Posts.Any(messageCourant => messageCourant.Id == signalement.TargetId))
            );

            if (toutEntier)
            {
                _communaute.Topics.Remove(sujet);
            }
            else
            {
                sujet.Posts.Remove(message);
            }

            EnregistrerCommunaute();

            if (message.AuthorId == membre.Id)
            {
                return;
            }

            var nom = AuteurDe(message.AuthorId).Name;

            string action;

            if (toutEntier)
            {
                action = $"a supprimé le sujet « {sujet.Title} » de {nom}";
            }
            else
            {
                action = $"a supprimé un message de {nom} dans « {sujet.Title} »";
            }

            Journaliser(membre, action);
        }
    }

    public void EditTopic(SessionCompte session, string id, ModificationSujet modification)
    {
        lock (_verrou)
        {
            var membre = ExigerRole(session, Roles.Moderator);
            var sujet = SujetDe(id);

            if (!PeutRetirer(membre, sujet.Posts[0].AuthorId))
            {
                throw new RefusException("Votre rôle ne permet pas d'agir sur ce sujet.", 403);
            }

            if (modification.Pinned is { } empreinteAttendue && empreinteAttendue != sujet.Pinned)
            {
                sujet.Pinned = empreinteAttendue;
                Journaliser(membre, $"a {(empreinteAttendue ? "épinglé" : "désépinglé")} le sujet « {sujet.Title} »");
            }

            if (modification.Locked is { } ferme && ferme != sujet.Locked)
            {
                sujet.Locked = ferme;
                Journaliser(membre, $"a {(ferme ? "fermé" : "rouvert")} le sujet « {sujet.Title} »");
            }

            if (modification.Title is { } titre)
            {
                var nouveau = Exiger(titre, MaxTitre, "Donnez un titre au sujet.").ReplaceLineEndings(" ");

                if (nouveau != sujet.Title)
                {
                    Journaliser(membre, $"a renommé le sujet « {sujet.Title} » en « {nouveau} »");
                    sujet.Title = nouveau;
                }
            }

            if (modification.ForumId is { } destination && destination != sujet.ForumId)
            {
                var forum = ForumDe(destination);
                sujet.ForumId = forum.Id;
                Journaliser(membre, $"a déplacé le sujet « {sujet.Title} » dans « {forum.Name} »");
            }

            EnregistrerCommunaute();
        }
    }

    public ReponseCreation SaveForum(SessionCompte session, string? id, ModificationForum modification)
    {
        lock (_verrou)
        {
            var membre = ExigerRole(session, Roles.Admin);
            var forum = id is null ? new DonneesCommunaute.Forum() : ForumDe(id);

            if (id is null && _communaute.Forums.Count >= MaxForums)
            {
                throw new RefusException($"{MaxForums} forums au maximum.");
            }

            forum.Name = Exiger(modification.Name, 50, "Donnez un nom au forum.");
            forum.Description = Couper(modification.Description, 200);
            forum.Locked = modification.Locked;

            if (id is null)
            {
                _communaute.Forums.Add(forum);
            }

            EnregistrerCommunaute();
            Journaliser(membre, $"a {(id is null ? "créé" : "modifié")} le forum « {forum.Name} »");
            return new(forum.Id);
        }
    }

    public void MoveForum(SessionCompte session, string id, int sens)
    {
        lock (_verrou)
        {
            ExigerRole(session, Roles.Admin);
            var forum = ForumDe(id);

            var position = Math.Clamp(
                _communaute.Forums.IndexOf(forum) + Math.Sign(sens),
                0,
                _communaute.Forums.Count - 1
            );

            _communaute.Forums.Remove(forum);
            _communaute.Forums.Insert(position, forum);
            EnregistrerCommunaute();
        }
    }

    public void DeleteForum(SessionCompte session, string id)
    {
        lock (_verrou)
        {
            var membre = ExigerRole(session, Roles.Admin);
            var forum = ForumDe(id);

            var messages = _communaute
                .Topics
                .Where(sujet => sujet.ForumId == id)
                .SelectMany(sujet => sujet.Posts)
                .Select(message => message.Id)
                .ToHashSet();

            _communaute.Reports.RemoveAll(signalement => messages.Contains(signalement.TargetId));
            _communaute.Topics.RemoveAll(sujet => sujet.ForumId == id);
            _communaute.Forums.Remove(forum);
            EnregistrerCommunaute();
            Journaliser(membre, $"a supprimé le forum « {forum.Name} » et ses sujets");
        }
    }

    // ---------- messages privés ----------
    void ExigerMessages()
    {
        if (!Config.Current.Messages)
        {
            throw new RefusException("Les messages privés sont désactivés sur ce serveur.", 403);
        }
    }

    static bool Between(DonneesCommunaute.Message message, string premier, string second) =>
        (message.From == premier && message.To == second)
        || (message.From == second && message.To == premier);

    public List<InfosConversation> Conversations(SessionCompte session)
    {
        lock (_verrou)
        {
            ExigerMessages();
            var moi = ExigerMembre(session).Id;

            return
            [
                .. _communaute
                    .Messages
                    .Where(message => message.From == moi || message.To == moi)
                    .GroupBy(message => message.From == moi ? message.To : message.From)
                    .Select(groupe =>
                        (
                            Last: groupe.MaxBy(message => message.Date)!,
                            With: groupe.Key,
                            Unread: groupe.Count(message => message.To == moi && !message.Read)
                        )
                    )
                    .OrderByDescending(conversation => conversation.Last.Date)
                    .Select(conversation => new InfosConversation(
                        AuteurDe(conversation.With),
                        conversation.Last.Text,
                        conversation.Last.From == moi,
                        conversation.Last.Date,
                        conversation.Unread
                    )),
            ];
        }
    }

    /// <summary>Derniers messages échangés avec un membre ; ceux reçus deviennent lus.</summary>
    public Conversation Conversation(SessionCompte session, string idInterlocuteur)
    {
        lock (_verrou)
        {
            ExigerMessages();
            var moi = ExigerMembre(session).Id;

            var liste = _communaute
                .Messages
                .Where(message => Between(message, moi, idInterlocuteur))
                .OrderBy(message => message.Date)
                .TakeLast(300)
                .ToList();

            if (Trouver(idInterlocuteur) is null && liste.Count == 0)
            {
                throw new RefusException("Compte inconnu.", 404);
            }

            var nonLus = _communaute
                .Messages.Where(message =>
                    message.To == moi
                    && message.From == idInterlocuteur
                    && !message.Read
                )
                .ToList();

            foreach (var messageCourant in nonLus)
            {
                messageCourant.Read = true;
            }

            if (nonLus.Count > 0)
            {
                EnregistrerCommunaute();
            }

            return new(
                AuteurDe(idInterlocuteur),
                [
                    .. liste.Select(message => new MessagePrive(
                        message.Id,
                        message.From == moi,
                        message.Text,
                        message.Date,
                        message.Read
                    )),
                ],
                Trouver(idInterlocuteur) is not null && idInterlocuteur != moi
            );
        }
    }

    public ReponseCreation SendMessage(SessionCompte session, string destination, DemandeTexte demande)
    {
        lock (_verrou)
        {
            ExigerMessages();
            var membre = ExigerMembre(session);

            if (Trouver(destination) is null || destination == membre.Id)
            {
                throw new RefusException("Choisissez un autre membre.", 404);
            }

            var message = new DonneesCommunaute.Message
            {
                From = membre.Id,
                To = destination,
                Text = Exiger(demande.Text, MaxMessage, "Écrivez un message."),
            };

            Ralentir(membre);
            _communaute.Messages.Add(message);
            EnregistrerCommunaute();
            return new(message.Id);
        }
    }

    // ---------- signalements ----------
    public void Report(SessionCompte session, DemandeSignalement demande)
    {
        lock (_verrou)
        {
            var membre = ExigerMembre(session);
            string auteur;
            string texte;

            if (demande.Kind == TypesSignalement.Post)
            {
                ExigerForums();
                var message = MessageDe(demande.Id).Post;
                auteur = message.AuthorId;
                texte = message.Text;
            }
            else if (demande.Kind == TypesSignalement.Message)
            {
                // Seul le destinataire peut signaler : personne d'autre n'a accès au message.
                var message = _communaute.Messages.FirstOrDefault(messageCourant =>
                    messageCourant.Id == demande.Id && messageCourant.To == membre.Id
                ) ?? throw new RefusException("Ce message n'existe plus.", 404);

                auteur = message.From;
                texte = message.Text;
            }
            else
            {
                throw new RefusException("Signalement inconnu.");
            }

            if (auteur == membre.Id)
            {
                throw new RefusException("Vous ne pouvez pas signaler votre propre message.");
            }

            if (
                _communaute.Reports.Any(signalement =>
                    signalement.TargetId == demande.Id && signalement.ReporterId == membre.Id
                )
            )
            {
                throw new RefusException("Vous avez déjà signalé ce message.", 409);
            }

            if (_communaute.Reports.Count >= MaxSignalements)
            {
                throw new RefusException("Trop de signalements en attente. Contactez un modérateur.", 429);
            }

            Ralentir(membre);

            _communaute.Reports.Add(
                new()
                {
                    Kind = demande.Kind,
                    TargetId = demande.Id,
                    AuthorId = auteur,
                    ReporterId = membre.Id,
                    Text = texte,
                    Reason = Couper(demande.Reason, 300),
                }
            );

            EnregistrerCommunaute();
        }
    }

    public List<InfosSignalement> Reports(SessionCompte session)
    {
        lock (_verrou)
        {
            ExigerRole(session, Roles.Moderator);
            return Signalements();
        }
    }

    List<InfosSignalement> Signalements() =>
        [
            .. _communaute
                .Reports.OrderByDescending(signalement => signalement.Date)
                .Select(signalement =>
                {
                    DonneesCommunaute.Topic? sujet;

                    if (signalement.Kind == TypesSignalement.Post)
                    {
                        sujet = _communaute.Topics.FirstOrDefault(sujetCourant =>
                            sujetCourant.Posts.Any(message => message.Id == signalement.TargetId)
                        );
                    }
                    else
                    {
                        sujet = null;
                    }

                    return new InfosSignalement(
                        signalement.Id,
                        signalement.Kind,
                        AuteurDe(signalement.AuthorId),
                        signalement.Text,
                        signalement.Reason,
                        AuteurDe(signalement.ReporterId).Name,
                        signalement.Date,
                        sujet?.Id,
                        sujet?.Title
                    );
                }),
        ];

    /// <summary>Clôt un signalement, en supprimant ou non le contenu signalé.</summary>
    public void CloseReport(SessionCompte session, string id, bool retirer)
    {
        lock (_verrou)
        {
            var membre = ExigerRole(session, Roles.Moderator);
            var signalement = _communaute.Reports.FirstOrDefault(signalementCourant => signalementCourant.Id == id)
                ?? throw new RefusException("Ce signalement est déjà traité.", 404);
            var nom = AuteurDe(signalement.AuthorId).Name;

            if (!retirer)
            {
                Journaliser(membre, $"a classé un signalement visant {nom}");
            }
            else if (signalement.Kind == TypesSignalement.Message)
            {
                if (!PeutRetirer(membre, signalement.AuthorId))
                {
                    throw new RefusException("Votre rôle ne permet pas d'agir sur ce compte.", 403);
                }

                _communaute.Messages.RemoveAll(message => message.Id == signalement.TargetId);
                Journaliser(membre, $"a supprimé un message privé signalé de {nom}");
            }
            else if (_communaute.Topics.Any(sujet => sujet.Posts.Any(message => message.Id == signalement.TargetId)))
            {
                DeletePost(session, signalement.TargetId);
            }

            _communaute.Reports.RemoveAll(signalementCourant =>
                signalementCourant.Id == id
                || (retirer && signalementCourant.TargetId == signalement.TargetId)
            );

            EnregistrerCommunaute();
        }
    }

    // ---------- backoffice ----------
    public AdministrationCommunaute CommunityAdmin(SessionCompte session)
    {
        lock (_verrou)
        {
            var membre = ExigerRole(session, Roles.Admin);
            var donnees = Config.Current;

            return new(
                new(donnees.Forums, donnees.Messages, donnees.MembersCreateTopics, donnees.MessageDays),
                [.. _communaute.Forums.Select(forum => Informations(forum, membre))],
                Signalements(),
                _communaute.Topics.Count,
                _communaute.Topics.Sum(sujet => sujet.Posts.Count),
                _communaute.Messages.Count
            );
        }
    }

    public void SetCommunity(SessionCompte session, ReglagesCommunaute reglages)
    {
        lock (_verrou)
        {
            var membre = ExigerRole(session, Roles.Admin);

            if (reglages.MessageDays is < 0 or > 3650)
            {
                throw new RefusException("Durée de conservation incorrecte.");
            }

            Config.Update(donnees =>
                donnees with
                {
                    Forums = reglages.Forums,
                    Messages = reglages.Messages,
                    MembersCreateTopics = reglages.MembersCreateTopics,
                    MessageDays = reglages.MessageDays,
                }
            );

            Purge();
            Journaliser(membre, "a modifié les réglages de la communauté");
        }
    }

    /// <summary>Supprime les messages privés plus anciens que la durée de conservation.</summary>
    public void Purge()
    {
        lock (_verrou)
        {
            if (
                Config.Current.MessageDays is > 0 and var jours
                && _communaute.Messages.RemoveAll(message => message.Date < Maintenant.AddDays(-jours)) > 0
            )
            {
                EnregistrerCommunaute();
            }
        }
    }

    void OublierUtilisateur(string id)
    {
        _communaute.Messages.RemoveAll(message => message.From == id || message.To == id);

        _communaute.Reports.RemoveAll(signalement =>
            signalement.ReporterId == id
            || (signalement.AuthorId == id && signalement.Kind == TypesSignalement.Message)
        );

        EnregistrerCommunaute();
    }
}
