namespace RaxoShare.Commun;

/// <summary>Fichier de réglages d'un émulateur. Path : relatif à son dossier de réglages, séparateur « / ».</summary>
public record FichierReglages(string Path, string Content);

/// <summary>
/// Réglages publiés par un administrateur, sans identifiant ni chemin propre à son PC. Bios : déjà envoyés un à un ;
/// null quand le launcher est trop ancien pour les connaître.
/// </summary>
public record DemandeReglagesEmulateur(List<FichierReglages> Files, List<BiosPartage>? Bios = null);

public record ReglagesEmulateur(DateTimeOffset Date, List<FichierReglages> Files, List<BiosPartage>? Bios = null);

/// <summary>Library : réglages lus dans l'émulateur portable du serveur, sans partage d'un administrateur.</summary>
public record InfosReglagesEmulateur(string Id, DateTimeOffset Date, bool Library = false);
