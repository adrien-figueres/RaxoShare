namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Réglages de l'import automatique. Les noms sont ceux que lit Surveiller-RomStation.ps1.</summary>
public sealed record ReglagesSurveillance
{
    public bool Actif { get; init; } = true;

    /// <summary>Temps sans activité avant de considérer un téléchargement comme terminé.</summary>
    public int DelaiSecondes { get; init; } = 150;

    /// <summary>Fermer puis rouvrir LaunchBox pour l'import ; sinon, attendre qu'il soit fermé.</summary>
    public bool RedemarrerLaunchBox { get; init; } = true;

    public bool Notifications { get; init; } = true;

    /// <summary>Dossier où RomStation télécharge ; null : celui d'origine.</summary>
    public string? RomStation { get; init; }
}
