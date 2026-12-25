namespace RaxoShare.Commun;

public static class TypesSignalement
{
    public const string Post = "post";
    public const string Message = "message";
}

public record DemandeSignalement(string Kind, string Id, string Reason);

/// <summary>Text est une copie du contenu au moment du signalement. TopicId ne sert qu'aux messages de forum.</summary>
public record InfosSignalement(
    string Id,
    string Kind,
    Auteur Author,
    string Text,
    string Reason,
    string Reporter,
    DateTimeOffset Date,
    string? TopicId,
    string? TopicTitle
);
