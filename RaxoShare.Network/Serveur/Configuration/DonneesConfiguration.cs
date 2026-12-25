using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Réglages faits dans le backoffice. Une valeur absente laisse celle de l'installation.</summary>
public sealed record DonneesConfiguration
{
    public string Name { get; init; } = "RaxoShare";
    public string Welcome { get; init; } = "";
    public Dictionary<string, string> Places { get; init; } = [];
    public bool Forums { get; init; } = true;
    public bool Messages { get; init; } = true;
    public bool MembersCreateTopics { get; init; } = true;

    /// <summary>0 : les messages privés sont gardés sans limite.</summary>
    public int MessageDays { get; init; }
    public PlanSauvegarde Backup { get; init; } = new(true, 4, 1, 7, []);
    public DateTimeOffset? LastBackup { get; init; }
    public string? BackupError { get; init; }

    /// <summary>Installation automatique des nouvelles versions : d'origine à 5 h, après la sauvegarde de 4 h.</summary>
    public PlanMiseAJour Updates { get; init; } = new(true, 5);

    /// <summary>
    /// Base : réglage de l'installateur au moment du changement. S'il change ensuite, c'est l'installateur qui
    /// l'emporte.
    /// </summary>
    public ReglagesReseau? Network { get; init; }
    public ReglagesReseau? NetworkBase { get; init; }
    public ReglagesDomaine Domain { get; init; } = new();

    /// <summary>Null : aucune limite, comme avant l'ajout du nom de domaine.</summary>
    public ReglagesAcces? Access { get; init; }
    public List<RepertoirePartage> Shares { get; init; } = [];

    /// <summary>
    /// Contenu masqué : « game:id », « emulator:id », ou « racine:chemin » pour un fichier ou un dossier.
    /// </summary>
    public List<string> Hidden { get; init; } = [];

    /// <summary>Corrections des jeux PC trouvés, par numéro de jeu.</summary>
    public Dictionary<string, ModificationJeuPc> GameEdits { get; init; } = [];

    /// <summary>Boîtiers des jeux PC montrés à plat plutôt qu'en 3D.</summary>
    public bool FlatGames { get; init; }

    /// <summary>Sources d'émulateurs ajoutées à celles d'origine (SourcesOrigine).</summary>
    public List<SourceEmulateur> EmulatorSources { get; init; } = [];
}
