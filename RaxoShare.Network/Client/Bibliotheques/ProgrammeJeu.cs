namespace RaxoShare.Network.Client;

/// <summary>Programme d'un jeu installé, à lancer sans le logiciel de sa boutique.</summary>
public sealed record ProgrammeJeu(string FileName, string Arguments, string Folder);
