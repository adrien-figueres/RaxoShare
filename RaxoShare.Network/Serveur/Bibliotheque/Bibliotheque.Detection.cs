using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Émulateurs et jeux de console trouvés directement dans les dossiers, sans aucune fiche.</summary>
public sealed partial class Bibliotheque
{
    /// <summary>Un dossier de jeux à parcourir, et le dossier de l'émulateur qui l'accompagne.</summary>
    sealed record DossierDeRoms(DirectoryInfo Dossier, DirectoryInfo? DossierEmulateur);

    // ---------- émulateurs ----------
    /// <summary>
    /// Leurs liens passent en dernier : ils ne servent qu'aux consoles sans émulateur, et à leurs propres jeux.
    /// </summary>
    void AjouterEmulateursReconnus(Construction construction)
    {
        var partage = config.DossierDesEmulateurs();

        foreach (var dossier in DossiersOuverts(partage))
        {
            if (
                ChercheurRoms.EstDossierDeRoms(dossier)
                || !partage.EstOuvert(dossier.Name)
                || EmulateurDuDossier(dossier, construction) is not null
            )
            {
                continue;
            }

            var reconnu = ChercheurEmulateurs.Reconnaitre(dossier);

            if (reconnu is null)
            {
                continue;
            }

            var signature = reconnu.Signature;
            PublierEmulateur(reconnu.Id, signature.Nom, reconnu.Programme, signature.Arguments ?? "", construction);

            // Sans arguments connus, les jeux se lancent depuis l'émulateur lui-même.
            if (signature.Arguments is null)
            {
                continue;
            }

            foreach (var console in signature.Consoles)
            {
                construction.Liens.Add(new LienEmulateur(reconnu.Id, console, signature.Arguments, true, false));
            }
        }
    }

    /// <summary>Numéro de l'émulateur déjà connu dont le programme est dans ce dossier.</summary>
    string? EmulateurDuDossier(DirectoryInfo dossier, Construction construction)
    {
        var debut = CheminRelatif(dossier.FullName) + "/";

        foreach (var emulateurs in new[] { construction.Emulateurs, construction.EmulateursMasques })
        {
            foreach (var (id, emulateur) in emulateurs)
            {
                if (emulateur.Exe.StartsWith(debut, StringComparison.OrdinalIgnoreCase))
                {
                    return id;
                }
            }
        }

        return null;
    }

    // ---------- jeux ----------
    /// <summary>Un jeu qui a déjà une fiche garde la sienne.</summary>
    void AjouterRomsTrouvees(Construction construction)
    {
        var fichiersConnus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var titresConnus = new HashSet<string>();
        var visuelsParConsole = new Dictionary<string, IndexVisuels>();

        foreach (var jeu in construction.Jeux.Values)
        {
            titresConnus.Add(CleDuTitre(jeu.Game.Platform, jeu.Game.Title));
            fichiersConnus.Add(jeu.MainFile);

            foreach (var fichier in jeu.Files)
            {
                fichiersConnus.Add(fichier.Path);
            }
        }

        foreach (var dossier in DossiersDeRoms())
        {
            var emulateur = LireEmulateurVoisin(dossier, construction);
            var consoles = new List<string>();

            foreach (var lien in construction.Liens)
            {
                if (lien.Emulateur == emulateur)
                {
                    consoles.Add(lien.Plateforme);
                }
            }

            foreach (var rom in ChercheurRoms.Chercher(dossier.Dossier, consoles))
            {
                var chemin = CheminRelatif(rom.Principal.FullName);

                if (chemin is null || fichiersConnus.Contains(chemin) || !EstOuvertATous(rom))
                {
                    continue;
                }

                var fiche = CreerFiche(rom, chemin, emulateur, construction);

                if (fiche is null || titresConnus.Contains(CleDuTitre(fiche.Plateforme, fiche.Titre)))
                {
                    continue;
                }

                var index = visuelsParConsole.GetValueOrDefault(rom.Console);

                if (index is null)
                {
                    index = IndexerVisuels(rom.Console);
                    visuelsParConsole[rom.Console] = index;
                }

                AjouterJeu(fiche, rom.Principal, FichiersDeLaRom(rom), index, construction);
            }
        }
    }

    string? LireEmulateurVoisin(DossierDeRoms dossier, Construction construction)
    {
        if (dossier.DossierEmulateur is null)
        {
            return null;
        }

        return EmulateurDuDossier(dossier.DossierEmulateur, construction);
    }

    static string CleDuTitre(string plateforme, string titre)
    {
        return plateforme + "|" + ServiceVisuels.TitleKey(titre);
    }

    /// <summary>Null pour un BIOS ou une machine d'arcade qui ne se joue pas.</summary>
    FicheJeu? CreerFiche(RomTrouvee rom, string chemin, string? emulateur, Construction construction)
    {
        var titre = rom.Titre;
        var arcade = rom.Console == ConsolesConnues.Arcade;
        string? annee = null;
        string? editeur = null;

        if (arcade && outils?.Arcade(rom.Principal.Name) is { } machine)
        {
            if (!machine.Playable)
            {
                return null;
            }

            titre = machine.Title;
            annee = machine.Year;
            editeur = machine.Maker;
        }

        // L'émulateur rangé à côté du jeu ne sert que s'il connaît cette console.
        var convient = construction.Liens.Exists(lien => lien.Emulateur == emulateur && lien.Plateforme == rom.Console);

        if (!convient)
        {
            emulateur = null;
        }

        var archive = rom.Principal.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase);
        var archiveLueTelleQuelle = arcade || rom.Console is "Sega Naomi" or "Sammy Atomiswave";

        return new FicheJeu(
            ChercheurRoms.Numero("rom-", chemin),
            titre,
            rom.Console,
            emulateur,
            DateSortie: annee,
            Developpeur: editeur,
            DateAjout: new DateTimeOffset(rom.Principal.CreationTimeUtc),
            ExtraireArchive: archive && !archiveLueTelleQuelle
        );
    }

    static List<FileInfo> FichiersDeLaRom(RomTrouvee rom)
    {
        if (rom.DossierPropre is not null)
        {
            return ParcourirDossier(rom.DossierPropre).ToList();
        }

        return FichiersVoisins(rom.Principal);
    }

    // ---------- dossiers ----------
    /// <summary>Vrai pour « Roms » et pour un dossier au nom d'une console.</summary>
    static bool ContientDesConsoles(DirectoryInfo dossier)
    {
        return ChercheurRoms.EstDossierDeRoms(dossier) || ConsolesConnues.Trouver(dossier.Name) is not null;
    }

    /// <summary>
    /// « Émulateur/Roms », « Roms » ou « Console » dans le dossier des émulateurs, et « Console » dans celui des jeux.
    /// </summary>
    List<DossierDeRoms> DossiersDeRoms()
    {
        var dossiers = new List<DossierDeRoms>();

        foreach (var dossier in DossiersOuverts(config.DossierDesEmulateurs()))
        {
            var sousDossiersDeRoms = ChercheurRoms.SousDossiers(dossier).Where(ChercheurRoms.EstDossierDeRoms).ToList();

            foreach (var roms in sousDossiersDeRoms)
            {
                dossiers.Add(new DossierDeRoms(roms, dossier));
            }

            // « Mame/Roms » : « Mame » est à la fois un émulateur et un nom de console.
            if (sousDossiersDeRoms.Count == 0 && ContientDesConsoles(dossier))
            {
                dossiers.Add(new DossierDeRoms(dossier, null));
            }
        }

        foreach (var dossierDeJeux in config.DossiersDeJeux())
        {
            foreach (var dossier in DossiersOuverts(dossierDeJeux))
            {
                if (ConsolesConnues.Trouver(dossier.Name) is not null)
                {
                    dossiers.Add(new DossierDeRoms(dossier, null));
                }
            }
        }

        return dossiers;
    }

    /// <summary>Sous-dossiers d'un dossier que tout le monde peut lire. Vide s'il est absent ou réservé.</summary>
    static List<DirectoryInfo> DossiersOuverts(ConfigurationServeur.DossierDeJeux partage)
    {
        if (!partage.OuvertATous || !Directory.Exists(partage.Chemin))
        {
            return [];
        }

        return ChercheurRoms
            .SousDossiers(new DirectoryInfo(partage.Chemin))
            .Where(dossier => !partage.EstReserveEnEntier(dossier.Name))
            .ToList();
    }

    /// <summary>Un jeu d'un sous-dossier réservé ne rejoint pas la bibliothèque commune.</summary>
    bool EstOuvertATous(RomTrouvee rom)
    {
        var chemin = rom.DossierPropre?.FullName ?? rom.Principal.FullName;

        foreach (var partage in config.DossiersDeJeux().Prepend(config.DossierDesEmulateurs()))
        {
            if (partage.Chemin == "")
            {
                continue;
            }

            var relatif = ConfigurationServeur.Under(partage.Chemin, chemin);

            if (relatif is not null && !partage.EstOuvert(relatif))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Change dès qu'un jeu est ajouté ou retiré à la racine d'un dossier de roms.</summary>
    string DatesDesRoms()
    {
        var dates = new List<string>();

        foreach (var dossier in DossiersDeRoms())
        {
            // La date donnée en listant le dossier parent peut être en retard : celle-ci est lue sur le dossier.
            var date = Directory.GetLastWriteTimeUtc(dossier.Dossier.FullName);
            dates.Add($"{dossier.Dossier.FullName}:{date.Ticks}");
        }

        return string.Join('|', dates);
    }
}
