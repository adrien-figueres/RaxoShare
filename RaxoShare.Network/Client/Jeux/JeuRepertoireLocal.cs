using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>Jeu d'un répertoire copié sur ce PC. Program : programme DOS choisi, relatif au dossier du jeu.</summary>
public sealed record JeuRepertoireLocal(string Share, string Path, PlanPartie Plan, string? Program);

public readonly record struct EtapeCopie(string Text, long Done, long Total);
