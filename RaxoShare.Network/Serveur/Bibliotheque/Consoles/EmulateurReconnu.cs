namespace RaxoShare.Network.Serveur;

/// <summary>Un émulateur trouvé dans le dossier des émulateurs, sans fiche ni téléchargement par RaxoShare.</summary>
public sealed record EmulateurReconnu(string Id, FileInfo Programme, SignatureEmulateur Signature);
