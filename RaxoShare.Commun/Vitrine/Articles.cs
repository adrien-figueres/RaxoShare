namespace RaxoShare.Commun;

/// <summary>
/// Actualité (Kind « news ») ou événement (« event »). Elle n'apparaît qu'à partir de Date ; un événement est annoncé
/// avant.
/// </summary>
public record Article(
    string Id,
    string Kind,
    string Title,
    string Text,
    string Image,
    DateTimeOffset Date,
    DateTimeOffset? End,
    string Link,
    string Button,
    bool Pinned
);
