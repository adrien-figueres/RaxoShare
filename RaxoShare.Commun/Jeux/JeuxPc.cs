namespace RaxoShare.Commun;

/// <summary>
/// Correction faite à la main sur un jeu trouvé. Null laisse la valeur trouvée. Exe est relatif au dossier du jeu.
/// </summary>
public record ModificationJeuPc(string? Title, string? Exe, bool Hidden);

/// <summary>
/// D'où vient la jaquette : « found » pour une vraie image, « drawn » pour une jaquette dessinée avec l'icône.
/// </summary>
public record JeuPc(
    string Id,
    string Folder,
    string Title,
    string? Year,
    string? Maker,
    string Exe,
    List<string> Programs,
    long Size,
    int Files,
    string Cover,
    bool Hidden,
    bool Edited,
    bool Known
);

/// <summary>Known, sur un jeu : il est déjà dans LaunchBox, sa fiche LaunchBox est gardée.</summary>
public record ListeJeuxPc(string Path, bool Scanning, bool Flat, List<JeuPc> Games);

public record ReglagesJeuxPc(bool Flat);
