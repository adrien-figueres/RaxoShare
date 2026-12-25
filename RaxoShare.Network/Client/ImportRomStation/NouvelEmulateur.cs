namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>
/// Un programme choisi, avant son ajout. DejaPresent : il est déjà dans la liste, pour une autre console.
/// Deplacable : tout son dossier peut être déplacé avec les autres émulateurs.
/// </summary>
public sealed record NouvelEmulateur(
    string Chemin,
    string NomPropose,
    EmulateurConnu? Connu,
    bool DejaPresent,
    bool Deplacable
);
