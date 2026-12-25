namespace RaxoShare.Commun;

public static class TypesCommande
{
    public const string Install = "install";
    public const string Uninstall = "uninstall";
    public const string Launch = "launch";
    public const string Cancel = "cancel";

    public static readonly string[] All = [Install, Uninstall, Launch, Cancel];
}

public static class EtatsTache
{
    public const string Queued = "queued";
    public const string Running = "running";
    public const string Done = "done";
    public const string Failed = "failed";
    public const string Cancelled = "cancelled";
}

public record CommandeAppareil(string Id, string Kind, string GameId, DateTimeOffset Created);

public record DemandeCommande(string Kind, string GameId);

public record DemandeAccuse(List<string> Ids);
