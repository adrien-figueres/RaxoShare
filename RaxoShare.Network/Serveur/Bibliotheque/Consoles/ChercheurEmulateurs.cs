using System.IO.Enumeration;

namespace RaxoShare.Network.Serveur;

/// <summary>Reconnaît les émulateurs déjà rangés dans le dossier des émulateurs, d'après leur programme.</summary>
public static class ChercheurEmulateurs
{
    /// <summary>Émulateurs courants que RaxoShare ne propose pas au téléchargement.</summary>
    static readonly SignatureEmulateur[] Autres =
    [
        new("MAME", "mame.exe", [ConsolesConnues.Arcade], "-skip_gameinfo"),
        new("Nestopia", "nestopia.exe", ["Nintendo Entertainment System"], ""),
        new("Eden", "eden.exe", ["Nintendo Switch"], "-f -g"),
        new("Eglantine", "eglantine.exe", ["Nintendo Switch 2"], "-f -g"),
    ];

    static readonly List<SignatureEmulateur> Signatures = ReunirSignatures();

    static List<SignatureEmulateur> ReunirSignatures()
    {
        var signatures = new List<SignatureEmulateur>();

        foreach (var source in SourcesOrigine.Toutes)
        {
            if (source.Program != "")
            {
                signatures.Add(
                    new SignatureEmulateur(source.Name, source.Program, source.Platforms, source.Arguments)
                );
            }
        }

        signatures.AddRange(Autres);

        return signatures;
    }

    /// <summary>
    /// Émulateur de ce dossier, ou null. Son programme est cherché dans le dossier, puis un niveau plus bas.
    /// </summary>
    public static EmulateurReconnu? Reconnaitre(DirectoryInfo dossier)
    {
        var trouve = ReconnaitreIci(dossier, dossier.Name);

        if (trouve is not null)
        {
            return trouve;
        }

        foreach (var sousDossier in ChercheurRoms.SousDossiers(dossier))
        {
            if (ChercheurRoms.EstDossierDeRoms(sousDossier))
            {
                continue;
            }

            trouve = ReconnaitreIci(sousDossier, dossier.Name);

            if (trouve is not null)
            {
                return trouve;
            }
        }

        return null;
    }

    static EmulateurReconnu? ReconnaitreIci(DirectoryInfo dossier, string nomDossier)
    {
        foreach (var fichier in ChercheurRoms.Fichiers(dossier))
        {
            foreach (var signature in Signatures)
            {
                if (FileSystemName.MatchesSimpleExpression(signature.Programme, fichier.Name))
                {
                    return new EmulateurReconnu(ChercheurRoms.Numero("emu-", nomDossier), fichier, signature);
                }
            }
        }

        return null;
    }
}
