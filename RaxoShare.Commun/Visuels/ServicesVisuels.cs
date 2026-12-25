namespace RaxoShare.Commun;

/// <summary>
/// Service externe de visuels. Les clés ne sont jamais renvoyées : Ready indique seulement qu'elles sont enregistrées.
/// </summary>
public record ChampFournisseur(string Id, string Label);

public record InfosFournisseur(
    string Id,
    string Name,
    string Description,
    string Website,
    List<string> Kinds,
    List<ChampFournisseur> Fields,
    bool Enabled,
    bool Ready
);

public record ModificationFournisseur(bool Enabled, Dictionary<string, string>? Keys);

/// <summary>
/// Token désigne un résultat gardé par le serveur : le navigateur n'envoie jamais d'adresse à télécharger.
/// </summary>
public record CandidatVisuel(string Token, string Provider, string Title, string? Year, string? Notes, bool HasCover);

public record CibleVisuel(string Key, string Title, string Group, string Kind, string? Rom = null);

public record ChoixVisuel(string Key, string Token);

public record EtatVisuels(bool Running, int Done, int Total, int Found, string Current, string? Error, int Stored);
