using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Réglages des émulateurs portables de la bibliothèque, nettoyés avant d'être envoyés. Régler l'émulateur du serveur
/// suffit alors : il n'y a rien à partager à la main.
/// </summary>
public sealed class ReglagesBibliotheque(DepotReglagesEmulateurs depot, Bibliotheque bibliotheque)
{
    /// <summary>Les plus récents : ceux partagés par un administrateur, ou ceux de la bibliothèque.</summary>
    public ReglagesEmulateur? Get(string id)
    {
        var partages = depot.Get(id);
        var portables = LirePortables(id);

        if (portables is null || (partages is not null && partages.Date >= portables.Date))
        {
            return partages;
        }

        return portables with { Bios = partages?.Bios };
    }

    public List<InfosReglagesEmulateur> List()
    {
        var partages = depot.List().ToDictionary(infos => infos.Id);
        var resultat = new List<InfosReglagesEmulateur>();

        foreach (var id in bibliotheque.Get().Emulators.Keys)
        {
            if (Get(id) is { } reglages)
            {
                resultat.Add(new(id, reglages.Date, Library: !partages.ContainsKey(id)));
                partages.Remove(id);
            }
        }

        // Émulateur retiré de la bibliothèque depuis son partage.
        resultat.AddRange(partages.Values);
        return resultat;
    }

    ReglagesEmulateur? LirePortables(string id)
    {
        var emulateur = bibliotheque.Get().Emulators.GetValueOrDefault(id);
        var profil = ProfilEmulateur.Trouver(emulateur?.Exe);

        if (emulateur is null || profil is null || bibliotheque.FullOf(emulateur.Exe) is not { } executable)
        {
            return null;
        }

        var dossierEmulateur = Path.GetDirectoryName(executable)!;
        var dossier = profil.DonneesPortables(dossierEmulateur);

        if (!profil.EstPortable(dossierEmulateur) || !File.Exists(Path.Combine(dossier, profil.Principal)))
        {
            return null;
        }

        try
        {
            var date = profil
                .Sources.SelectMany(source => NettoyeurReglages.FichiersDe(dossier, source))
                .Max(File.GetLastWriteTimeUtc);

            var fichiers = NettoyeurReglages.Lire(profil, dossier, emulateur.Exe, executable);
            return new(new DateTimeOffset(date), fichiers);
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            return null; // l'émulateur est en train de les écrire
        }
    }
}
