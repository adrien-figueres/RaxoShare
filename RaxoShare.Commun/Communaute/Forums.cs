namespace RaxoShare.Commun;

/// <summary>Auteur affiché. Id est null si le compte a été supprimé.</summary>
public record Auteur(string? Id, string Name, string Color, string? Avatar, string Role, InsigneRole? Badge = null);

public record InfosForum(
    string Id,
    string Name,
    string Description,
    bool Locked,
    int Topics,
    int Posts,
    InfosSujet? Last,
    bool CanCreate
);

public record InfosSujet(
    string Id,
    string ForumId,
    string Title,
    Auteur Author,
    DateTimeOffset Created,
    DateTimeOffset LastDate,
    string LastAuthor,
    int Posts,
    bool Pinned,
    bool Locked
);

public record MessageForum(
    string Id,
    Auteur Author,
    string Text,
    DateTimeOffset Date,
    bool Edited,
    bool Mine,
    bool CanEdit,
    bool CanDelete
);

public record ListeSujets(InfosForum Forum, List<InfosSujet> Topics, int Page, int Pages);

/// <summary>CanModerate : épingler, fermer et supprimer le sujet.</summary>
public record ContenuSujet(
    InfosSujet Topic,
    string ForumName,
    List<MessageForum> Posts,
    int Page,
    int Pages,
    bool CanReply,
    bool CanModerate
);

public record ModificationForum(string Name, string Description, bool Locked);

public record DemandeSujet(string Title, string Text);

/// <summary>Une valeur absente ne change rien. ForumId : forum où déplacer le sujet.</summary>
public record ModificationSujet(
    bool? Pinned = null,
    bool? Locked = null,
    string? Title = null,
    string? ForumId = null
);

public record DemandeTexte(string Text);

public record ReponseCreation(string Id);
