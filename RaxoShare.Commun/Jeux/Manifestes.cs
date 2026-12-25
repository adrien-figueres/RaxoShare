namespace RaxoShare.Commun;

/// <summary>Chemin relatif à la racine de la bibliothèque, séparateur « / ».</summary>
public record FichierJeu(string Path, long Size, long Mtime);

/// <summary>EmulatorId vide : le jeu est un programme Windows, lancé directement.</summary>
public record ParametresLancement(string EmulatorId, string Exe, string Arguments, bool AutoExtract);

public record ManifesteJeu(InfosJeu Game, string MainFile, List<FichierJeu> Files, ParametresLancement? Launch);

public record ManifesteEmulateur(InfosEmulateur Emulator, string Exe, List<FichierJeu> Files);
