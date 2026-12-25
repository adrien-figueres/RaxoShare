namespace RaxoShare.Commun;

/// <summary>Dossier que le backoffice peut parcourir. Problem dit pourquoi rien ne peut y être supprimé, ou null.
/// Share, Kind, Look, Player et Write : le partage auquel il correspond (voir AdministrationRepertoire).
/// Rights : droits de la personne connectée dans le dossier ouvert, ou null si ce n'est pas un partage.</summary>
public record RacineContenu(
    string Id,
    string Name,
    string Path,
    string? Problem,
    string Share,
    string Kind,
    string Look,
    string Player,
    string Write,
    DroitsDossier? Rights = null
);

/// <summary>Key désigne l'élément pour le masquer ou le supprimer. Parent : masqué parce que son dossier l'est.
/// Game : numéro du jeu PC reconnu dans ce dossier, ou null.</summary>
public record ElementContenu(
    string Key,
    string Name,
    string Path,
    string Type,
    long Size,
    bool Hidden,
    bool Parent,
    bool HasThumb,
    string Stamp = "",
    string? Title = null,
    string? Year = null,
    string? Game = null
);

public record DossierContenu(RacineContenu Root, string Path, List<ElementContenu> Items, bool Truncated);

public record JeuContenu(string Key, string Id, string Title, string Platform, long Size, bool HasCover, bool Hidden);

public record EmulateurContenu(string Key, string Title, long Size, int Games, bool Hidden);

public record BibliothequeContenu(List<JeuContenu> Games, List<EmulateurContenu> Emulators, List<RacineContenu> Roots);

public record DemandeMasquage(List<string> Keys, bool Hidden);

/// <summary>Media : supprimer aussi les images, vidéos et notices des jeux choisis.</summary>
public record DemandeSuppression(List<string> Keys, bool Media);

/// <summary>Inventaire exact de ce qui sera effacé. Rien ne s'efface sans son Token, valable dix minutes.</summary>
public record PlanSuppression(
    string Token,
    int Files,
    long Size,
    List<string> Sample,
    List<string> Warnings,
    string? Problem
);

public record ConfirmationSuppression(string Token, string Confirm);

public record EtatSuppression(bool Running, int Done, int Total, long Freed, List<string> Failed);
