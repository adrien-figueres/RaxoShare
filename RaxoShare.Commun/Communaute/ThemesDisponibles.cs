namespace RaxoShare.Commun;

/// <summary>
/// Thèmes du launcher qu'un membre peut choisir. Leur apparence est décrite dans ThemeLauncher.cs
/// (RaxoShare.LauncherClient).
/// </summary>
public static class ThemesDisponibles
{
    public const string Default = "raxo";

    public static readonly string[] All =
    [
        Default,
        "aurora",
        "lames",
        "xmb",
        "chaines",
        "blocs",
        "vitesse",
        "vice",
        "legende",
        "clair",
        "nuit",
        "terminal",
    ];
}

public record DemandeTheme(string Theme);
