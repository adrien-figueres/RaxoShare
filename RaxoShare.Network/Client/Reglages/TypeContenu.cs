namespace RaxoShare.Network.Client;

/// <summary>
/// Type de contenu rangé dans son propre répertoire. Sub est son sous-dossier quand un seul dossier sert à tout.
/// </summary>
public sealed record TypeContenu(string Id, string Name, string Description, string Sub);
