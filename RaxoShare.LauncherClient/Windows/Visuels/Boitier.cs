using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Media;

namespace RaxoShare.LauncherClient;

/// <summary>Boîtier d'une console, en millimètres. Mêmes valeurs que commun/raxo.css et commun/visuels.js.</summary>
sealed partial record Boitier(double W, double H, double D, Color Plastic, Color Ink, double Hue)
{
    static readonly Color Clair = Color.Parse("#f6f1ea");
    static readonly Color Sombre = Color.Parse("#2b2a30");

    static Boitier Of(
        double largeur,
        double hauteur,
        double profondeur,
        string plastique,
        double teinte,
        bool sombre = false
    ) => new(largeur, hauteur, profondeur, Color.Parse(plastique), sombre ? Sombre : Clair, teinte);

    static readonly Boitier ParDefaut = Of(135, 190, 15, "#24222b", 340);

    static readonly (Regex Name, Boitier Case)[] Tous =
    [
        (new("switch 2", RegexOptions.IgnoreCase), Of(105, 170, 11, "#e4171f", 12)),
        (new("switch", RegexOptions.IgnoreCase), Of(105, 170, 11, "#e4171f", 25)),
        (new("3ds", RegexOptions.IgnoreCase), Of(137, 122, 14, "#f2f1ee", 40, true)),
        (new(@"nintendo ds|\bds\b", RegexOptions.IgnoreCase), Of(137, 123, 17, "#33323a", 230)),
        (new("psp", RegexOptions.IgnoreCase), Of(102, 176, 14, "#d9dde2", 200, true)),
        (new("vita", RegexOptions.IgnoreCase), Of(105, 135, 13, "#2a6fd6", 250)),
        (new("playstation [345]|ps[345]", RegexOptions.IgnoreCase), Of(135, 170, 14, "#1d5bbf", 260)),
        (new("playstation 2|ps2", RegexOptions.IgnoreCase), ParDefaut with { Hue = 268 }),
        (new("playstation", RegexOptions.IgnoreCase), Of(128, 128, 11, "#2c2d33", 310)),
        (new("wii", RegexOptions.IgnoreCase), Of(135, 190, 15, "#f0f0ef", 210, true)),
        (new("xbox", RegexOptions.IgnoreCase), Of(135, 190, 15, "#2f8a34", 145)),
    ];

    public static Boitier For(string? plateforme) =>
        Tous.FirstOrDefault(modele => modele.Name.IsMatch(plateforme ?? "")).Case ?? ParDefaut;
}
