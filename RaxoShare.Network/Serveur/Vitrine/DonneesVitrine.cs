using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Contenu de « vitrine.json ».</summary>
public sealed record DonneesVitrine
{
    public int Revision { get; init; }
    public List<Bloc> Home { get; init; } = ServiceVitrine.DefaultHome;
    public List<Bloc> Store { get; init; } = ServiceVitrine.DefaultStore;
    public List<Bloc> LiveHome { get; init; } = ServiceVitrine.DefaultHome;
    public List<Bloc> LiveStore { get; init; } = ServiceVitrine.DefaultStore;
    public DateTimeOffset? Published { get; init; }
    public string PublishedBy { get; init; } = "";
    public List<Article> Articles { get; init; } = [];
    public ReglagesTendances Trends { get; init; } = new(30, [], []);
}
