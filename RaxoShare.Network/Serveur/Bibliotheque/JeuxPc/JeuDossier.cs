namespace RaxoShare.Network.Serveur;

/// <summary>Jeu trouvé dans un dossier de jeux. Folder est relatif à ce dossier (Root), Exe au dossier du jeu.
/// OuvertATous : il rejoint la bibliothèque commune.</summary>
public sealed record JeuDossier(
    string Id,
    string Folder,
    string Title,
    string? Year,
    string? Maker,
    string Exe,
    List<string> Programs,
    List<FileInfo> Files,
    string? LocalCover,
    string? DrawnCover,
    bool Hidden,
    bool Edited
)
{
    public string Root { get; init; } = "";
    public bool OuvertATous { get; init; } = true;
    public string Dir => Path.Combine(Root, Folder.Replace('/', Path.DirectorySeparatorChar));
    public long Size { get; } = Files.Sum(fichier => fichier.Length);
}
