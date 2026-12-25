namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Ce que l'utilisateur a rempli dans le panneau d'un émulateur.</summary>
public sealed record SaisieEmulateur(
    string Nom,
    string Console,
    string DossierJeux,
    string Extensions,
    string Options,
    bool Deplacer
);
