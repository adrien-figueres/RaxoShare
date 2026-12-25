using System.Security.Cryptography;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>BIOS des émulateurs qui les rangent dans le profil Windows, comme leurs réglages.</summary>
public sealed partial class ReglagesEmulateurs
{
    const string DossierBiosHabituel = "bios";

    /// <summary>Dossier de BIOS écrit dans les réglages, ou null s'il n'est pas précisé.</summary>
    static string? LireDossierBios(ProfilEmulateur profil, string texte)
    {
        foreach (var (section, cle, ligne) in NettoyeurReglages.Lignes(texte))
        {
            if (
                cle is not null
                && section.Equals(profil.SectionBios, StringComparison.OrdinalIgnoreCase)
                && cle.Equals(profil.CleBios, StringComparison.OrdinalIgnoreCase)
            )
            {
                var valeur = ligne[(ligne.IndexOf('=') + 1)..].Trim();

                if (valeur != "")
                {
                    return valeur;
                }
            }
        }

        return null;
    }

    static string TexteDesReglages(ProfilEmulateur profil, string dossier)
    {
        var principal = Path.Combine(dossier, profil.Principal);

        if (File.Exists(principal))
        {
            return File.ReadAllText(principal);
        }

        return "";
    }

    static string DossierBios(ProfilEmulateur profil, string dossier)
    {
        var choisi = LireDossierBios(profil, TexteDesReglages(profil, dossier)) ?? DossierBiosHabituel;
        return Path.GetFullPath(Path.Combine(dossier, choisi));
    }

    /// <summary>BIOS de ce PC à partager. Aucun s'ils sont dans le dossier de l'émulateur : le serveur le copie déjà.</summary>
    public List<BiosLocal> ReadBios(string programme, string? executable)
    {
        var trouves = new List<BiosLocal>();
        var profil = ProfilEmulateur.Trouver(programme);

        if (profil?.CleBios is null)
        {
            return trouves;
        }

        var dossier = DossierReglages(profil, executable);
        var texte = NettoyeurReglages.MarquerDossiers(
            TexteDesReglages(profil, dossier),
            dossier,
            executable,
            NettoyeurReglages.NomDuDossier(programme)
        );
        var choisi = LireDossierBios(profil, texte);

        if (choisi is not null && choisi.Contains("{raxo:emulateur:"))
        {
            return trouves;
        }

        var dossierBios = DossierBios(profil, dossier);

        if (!Directory.Exists(dossierBios))
        {
            return trouves;
        }

        var fichiers = new DirectoryInfo(dossierBios)
            .GetFiles()
            .OrderBy(fichier => fichier.Name, StringComparer.Ordinal);

        foreach (var fichier in fichiers)
        {
            if (trouves.Count < BiosPartage.MaxFichiers && BiosPartage.IsAccepted(fichier.Name, fichier.Length))
            {
                var empreinte = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(fichier.FullName)));
                trouves.Add(new(new(fichier.Name, fichier.Length, empreinte), fichier.FullName));
            }
        }

        return trouves;
    }

    /// <summary>BIOS partagés absents de ce PC, avec leur future place. Un BIOS déjà présent n'est jamais remplacé.</summary>
    public List<BiosLocal> MissingBios(string programme, string executable, List<BiosPartage>? partages)
    {
        var absents = new List<BiosLocal>();
        var profil = ProfilEmulateur.Trouver(programme);

        if (profil?.CleBios is null || partages is null)
        {
            return absents;
        }

        var dossierBios = DossierBios(profil, DossierReglages(profil, executable));

        foreach (var bios in partages)
        {
            if (bios.IsValid())
            {
                var local = Path.Combine(dossierBios, bios.Name);

                if (!File.Exists(local))
                {
                    absents.Add(new(bios, local));
                }
            }
        }

        return absents;
    }

    /// <summary>Écrit un BIOS reçu, après contrôle de son empreinte.</summary>
    public static void WriteBios(BiosLocal bios, byte[] contenu)
    {
        if (Convert.ToHexStringLower(SHA256.HashData(contenu)) != bios.Bios.Sha256)
        {
            throw new InvalidDataException($"Le BIOS {bios.Bios.Name} reçu ne correspond pas à celui du serveur.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(bios.LocalPath)!);
        File.WriteAllBytes(bios.LocalPath + ".tmp", contenu);
        File.Move(bios.LocalPath + ".tmp", bios.LocalPath, true);
    }
}
