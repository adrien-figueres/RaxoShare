using RaxoShare.Commun;
using Dossier = System.Environment.SpecialFolder;

namespace RaxoShare.Network.Client;

/// <summary>
/// Lit et pose les réglages des émulateurs, dans leur dossier en mode portable, sinon dans le profil Windows.
/// Identifiants et chemins propres au PC sont retirés avant l'envoi (NettoyeurReglages).
/// </summary>
public sealed partial class ReglagesEmulateurs(Func<Dossier, string>? dossierWindows = null)
{
    /// <summary>Vrai si les réglages de cet émulateur se partagent. Programme : chemin donné par le serveur.</summary>
    public static bool IsKnown(string? programme) => ProfilEmulateur.Trouver(programme) is not null;

    List<string> DossiersDuProfil(ProfilEmulateur profil)
    {
        return profil
            .Places.Select(place => Path.Combine((dossierWindows ?? Environment.GetFolderPath)(place.Racine), place.Nom))
            .ToList();
    }

    /// <summary>Dossier de réglages de l'émulateur. Executable : son programme sur ce PC, s'il est installé.</summary>
    string DossierReglages(ProfilEmulateur profil, string? executable)
    {
        if (executable is not null)
        {
            var dossierEmulateur = Path.GetDirectoryName(executable)!;

            if (profil.EstPortable(dossierEmulateur))
            {
                return profil.DonneesPortables(dossierEmulateur);
            }
        }

        var dossiers = DossiersDuProfil(profil);
        return dossiers.FirstOrDefault(Directory.Exists) ?? dossiers[^1];
    }

    // ---------- partage ----------
    /// <summary>Réglages de ce PC, prêts à être envoyés.</summary>
    public List<FichierReglages> Read(string programme, string? executable)
    {
        var profil = ProfilEmulateur.Trouver(programme)
            ?? throw new InvalidOperationException("Cet émulateur n'est pas pris en charge.");
        var dossier = DossierReglages(profil, executable);

        if (!File.Exists(Path.Combine(dossier, profil.Principal)))
        {
            throw new InvalidOperationException(
                "Aucun réglage trouvé sur ce PC. Ouvrez l'émulateur et réglez-le d'abord."
            );
        }

        return NettoyeurReglages.Lire(profil, dossier, programme, executable);
    }

    // ---------- pose ----------
    /// <summary>
    /// Pose les réglages reçus. Sans <paramref name="remplacer"/>, un émulateur déjà réglé n'est pas touché. Avec, les
    /// fichiers d'origine sont gardés à côté (.raxo-avant), ainsi que les comptes enregistrés sur ce PC.
    /// </summary>
    public bool Write(string programme, string executable, List<FichierReglages> fichiers, bool remplacer)
    {
        if (ProfilEmulateur.Trouver(programme) is not { } profil)
        {
            return false;
        }

        var dossier = DossierReglages(profil, executable);

        if (!remplacer && File.Exists(Path.Combine(dossier, profil.Principal)))
        {
            return false;
        }

        // Le fichier principal en dernier : une pose interrompue sera reprise.
        var voulus = fichiers
            .Where(fichier => profil.Accepte(fichier.Path))
            .OrderBy(fichier => fichier.Path.Equals(profil.Principal, StringComparison.OrdinalIgnoreCase))
            .Select(fichier => (Local: GestionnaireJeux.SafePath(dossier, fichier.Path), fichier.Content))
            .ToList();

        foreach (var (local, contenu) in voulus)
        {
            var texte = NettoyeurReglages.Demarquer(contenu, dossier, Path.GetDirectoryName(executable)!);

            if (File.Exists(local))
            {
                if (!remplacer)
                {
                    continue;
                }

                if (!File.Exists(local + ProfilEmulateur.SuffixeCopie))
                {
                    File.Copy(local, local + ProfilEmulateur.SuffixeCopie);
                }

                texte = GarderPersonnel(texte, File.ReadAllText(local));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(local)!);
            File.WriteAllText(local + ".tmp", texte);
            File.Move(local + ".tmp", local, true);
        }

        return voulus.Count > 0;
    }

    /// <summary>Remet les comptes et chemins de ce PC, absents des réglages reçus.</summary>
    static string GarderPersonnel(string nouveau, string ancien)
    {
        var lignes = NettoyeurReglages.Lignes(nouveau).ToList();
        var connues = lignes.Select(ligne => (ligne.Section, ligne.Cle)).ToHashSet();

        var gardees = NettoyeurReglages.Lignes(ancien)
            .Where(ligne =>
                ligne.Cle is not null
                && NettoyeurReglages.EstPersonnelle(ligne.Section, ligne.Ligne)
                && !connues.Contains((ligne.Section, ligne.Cle))
            )
            .ToLookup(ligne => ligne.Section, ligne => ligne.Ligne);

        var sortie = new List<string>(gardees[""]);
        var placees = new HashSet<string> { "" };

        foreach (var (section, _, ligne) in lignes)
        {
            sortie.Add(ligne);

            // Juste après l'en-tête de la section.
            if (placees.Add(section))
            {
                sortie.AddRange(gardees[section]);
            }
        }

        foreach (var groupe in gardees.Where(groupe => placees.Add(groupe.Key)))
        {
            sortie.Add($"[{groupe.Key}]");
            sortie.AddRange(groupe);
        }

        return string.Join('\n', sortie) + "\n";
    }
}
