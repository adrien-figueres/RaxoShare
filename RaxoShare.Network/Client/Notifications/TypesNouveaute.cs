namespace RaxoShare.Network.Client;

public static class TypesNouveaute
{
    public const string Message = "message";
    public const string Game = "game";
    public const string Forum = "forum";
    public const string News = "news";
    public const string Install = "install";
    public const string Update = "update";
    public const string Deployment = "deployment";

    /// <summary>Le launcher reste actif, fenêtre fermée. Affiché une seule fois, donc absent des réglages.</summary>
    public const string Background = "background";

    /// <summary>Tous les types, avec leur nom dans les réglages.</summary>
    public static readonly (string Kind, string Name)[] All =
    [
        (Message, "Messages privés"),
        (Game, "Nouveaux jeux"),
        (Forum, "Activité des forums"),
        (News, "Actualités et événements"),
        (Install, "Installations terminées ou en échec"),
        (Update, "Mises à jour de RaxoShare"),
        (Deployment, "Logiciels, fichiers et réglages reçus du serveur"),
    ];
}
