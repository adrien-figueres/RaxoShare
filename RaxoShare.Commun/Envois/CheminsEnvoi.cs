namespace RaxoShare.Commun;

/// <summary>Contrôle des chemins contenus dans un envoi : ils ne sortent jamais de leur dossier.</summary>
public static class CheminsEnvoi
{
    public const int MaxLongueur = 180;

    const string CaracteresInterdits = "\\:*?\"<>|";

    static readonly string[] NomsReserves = ["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$"];

    /// <summary>Vrai pour un chemin relatif, séparé par « / », que Windows peut écrire tel quel.</summary>
    public static bool IsValid(string? chemin)
    {
        if (string.IsNullOrEmpty(chemin) || chemin.Length > MaxLongueur)
        {
            return false;
        }

        foreach (var partie in chemin.Split('/'))
        {
            if (!PartieValide(partie))
            {
                return false;
            }
        }

        return true;
    }

    static bool PartieValide(string partie)
    {
        if (partie.Trim() == "" || partie.EndsWith('.') || partie.EndsWith(' '))
        {
            return false;
        }

        foreach (var caractere in partie)
        {
            if (char.IsControl(caractere) || CaracteresInterdits.Contains(caractere))
            {
                return false;
            }
        }

        return !EstReserve(partie);
    }

    /// <summary>CON, NUL, COM1… désignent des périphériques, même suivis d'une extension.</summary>
    static bool EstReserve(string partie)
    {
        var nom = partie.Split('.')[0].TrimEnd().ToUpperInvariant();

        if (NomsReserves.Contains(nom))
        {
            return true;
        }

        return nom.Length == 4 && (nom.StartsWith("COM") || nom.StartsWith("LPT")) && char.IsDigit(nom[3]);
    }

    /// <summary>Nom de dossier tiré d'un titre libre.</summary>
    public static string FolderName(string titre)
    {
        var caracteres = titre.ToCharArray();
        string nom;

        for (var position = 0; position < caracteres.Length; position++)
        {
            var caractere = caracteres[position];

            if (char.IsControl(caractere) || caractere == '/' || CaracteresInterdits.Contains(caractere))
            {
                caracteres[position] = ' ';
            }
        }

        nom = new string(caracteres).Trim(' ', '.');

        if (nom == "")
        {
            return "Envoi";
        }

        if (!PartieValide(nom))
        {
            return "Envoi " + nom;
        }

        return nom;
    }
}
