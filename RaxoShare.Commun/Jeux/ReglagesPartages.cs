namespace RaxoShare.Commun;

/// <summary>Fichier de réglages d'un émulateur. Path : relatif à son dossier de réglages, séparateur « / ».</summary>
public record FichierReglages(string Path, string Content);

/// <summary>Réglages publiés par un administrateur, sans identifiant ni chemin propre à son PC.</summary>
public record DemandeReglagesEmulateur(List<FichierReglages> Files);

public record ReglagesEmulateur(DateTimeOffset Date, List<FichierReglages> Files);

public record InfosReglagesEmulateur(string Id, DateTimeOffset Date);
