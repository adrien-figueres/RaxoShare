namespace RaxoShare.Commun;

/// <summary>Flat : boîtier montré à plat, en 2D.
/// Images du jeu : fond, logo, tranche et dos de la boîte, puis Shots captures numérotées à partir de 0 (voir ImagesJeu).</summary>
public record InfosJeu(
    string Id,
    string Title,
    string Platform,
    string? Year,
    string? Developer,
    string? Genre,
    string? Notes,
    long Size,
    string? EmulatorId,
    bool HasCover,
    DateTimeOffset? Added = null,
    bool HasBackdrop = false,
    bool HasLogo = false,
    int Shots = 0,
    bool HasSpine = false,
    bool HasBack = false,
    bool HasVideo = false,
    bool HasManual = false,
    bool Flat = false
);

public static class ImagesJeu
{
    public const string Background = "background";
    public const string Logo = "logo";
    public const string Spine = "spine";
    public const string Back = "back";
    public const string Video = "video";
    public const string Manual = "manual";

    public static string Shot(int i) => "shot-" + i;
}

/// <summary>Program : chemin du programme, comme dans le manifeste. Null si le serveur est trop ancien.</summary>
public record InfosEmulateur(string Id, string Title, long Size, string? Program = null);

public record Catalogue(List<InfosJeu> Games, List<InfosEmulateur> Emulators);
