namespace RaxoShare.Commun;

// ---------- backoffice ----------
/// <summary>
/// Revision évite que deux administrateurs s'écrasent. Pending : le brouillon diffère de ce que voient les membres.
/// </summary>
public record AdministrationVitrine(
    int Revision,
    List<Bloc> Home,
    List<Bloc> Store,
    bool Pending,
    DateTimeOffset? Published,
    string PublishedBy,
    List<Article> Articles,
    ReglagesTendances Trends
);

public record EnregistrementVitrine(int Revision, List<Bloc> Home, List<Bloc> Store, bool Publish);

/// <summary>Home : la page est l'accueil, et non le Store.</summary>
public record DemandeApercu(List<Bloc> Blocks, string Role, bool Home = false);

public record ReponseApercu(List<BlocAffiche> Blocks);
