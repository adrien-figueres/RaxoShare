using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Un thème : couleurs, polices, décor animé, sons, navigation et accueil. Les identifiants sont ceux de
/// RaxoShare.Commun.Themes.
/// </summary>
sealed class ThemeLauncher
{
    public required string Id;
    public required string Name;
    public required string Group;
    public required string About;

    public TypeNavigation Nav;
    public TypeAccueil Home;

    /// <summary>Décor : zone de dessin, largeur, hauteur, secondes écoulées.</summary>
    public required Action<DrawingContext, double, double, double> Wall;

    /// <summary>Sons de navigation.</summary>
    public required SonoriteTheme Sounds;

    /// <summary>Millisecondes entre deux images du décor ; 0 s'il est fixe.</summary>
    public int Pace = 66;

    // Bg : fond ; Deep : voiles sur les images ; Solid : surfaces opaques ; Tint : voiles des cartes et des boutons.
    public required string Bg;
    public required string Deep;
    public required string Solid;
    public required string Ink;
    public required string Mut;
    public required string Acc;
    public required string AccInk;

    public string Tint = "#ffffff";
    public string Sun = "#ffc861";
    public string Ok = "#86e5b4";
    public string Bad = "#ff9c8a";
    public string Field = "#42000000";
    public string Shade = "#4D000000";

    public double PanelAlpha = .09;

    /// <summary>
    /// Couleur des voiles discrets : l'encre sur un fond clair, du blanc quand les cartes sont plus sombres que le
    /// fond.
    /// </summary>
    public string Veil
    {
        get
        {
            if (Light)
            {
                return Ink;
            }

            if (PanelAlpha > .3)
            {
                return "#ffffff";
            }

            return Tint;
        }
    }

    /// <summary>Fond clair et texte foncé.</summary>
    public bool Light;

    /// <summary>Les couleurs suivent le jeu affiché.</summary>
    public bool FollowsGame;

    public FontFamily Display = Polices.System;
    public FontFamily Body = Polices.SystemText;

    public FontWeight TitleWeight = FontWeight.SemiBold;

    public double TitleScale = 1;
    public double TextScale = 1;
    public double Round = 1;

    public bool Caps;

    /// <summary>Jaquettes à plat au lieu des boîtes en relief.</summary>
    public bool Flat;

    /// <summary>Planche sous les jeux, sinon un simple trait ou rien.</summary>
    public bool Plank;
    public bool Line;

    /// <summary>Voile entre un décor chargé et les pages, pour que le texte reste lisible.</summary>
    public double Scrim;

    /// <summary>Place laissée en haut et en bas des pages.</summary>
    public double Top = 40;
    public double Bottom = 60;

    public const string Consoles = "Consoles";
    public const string Games = "Univers de jeux";
    public const string Simple = "Simples";

    public static readonly ThemeLauncher[] All =
    [
        new()
        {
            Id = "raxo",
            Name = "RaxoShare",
            Group = "Par défaut",
            About = "Boîtes 3D sur leurs étagères, et des couleurs qui suivent chaque jeu.",
            Nav = TypeNavigation.Dock,
            Home = TypeAccueil.Hero,
            Wall = Decors.Raxo,
            Sounds = SonoritesThemes.Raxo,
            FollowsGame = true,
            Plank = true,
            Bg = "#5a2740",
            Deep = "#3a1a2c",
            Solid = "#673049",
            Ink = "#fff8f1",
            Mut = "#e6cdd8",
            Acc = "#ff7d55",
            AccInk = "#2B0D04",
            Tint = "#FFF6EE",
            Display = Polices.Fredoka,
            Body = Polices.Nunito,
            Top = 96,
            Bottom = 170,
        },
        new()
        {
            Id = "aurora",
            Name = "Aurora",
            Group = Consoles,
            About = "Le mur de jaquettes des Xbox 360 modifiées : reflets, onglets et aurores boréales.",
            Nav = TypeNavigation.Tabs,
            Home = TypeAccueil.Flow,
            Wall = Decors.Aurora,
            Sounds = SonoritesThemes.Aurora,
            Pace = 40,
            Bg = "#050d10",
            Deep = "#03080a",
            Solid = "#0d1f1d",
            Ink = "#f0fff8",
            Mut = "#a3c2b8",
            Acc = "#86d83c",
            AccInk = "#0b1f02",
            Tint = "#c8ffe6",
            Field = "#24c8ffe6",
            Sun = "#b8f36b",
            Scrim = .45,
            Display = Polices.System,
            TitleWeight = FontWeight.Light,
            Round = .35,
        },
        new()
        {
            Id = "lames",
            Name = "Lames",
            Group = Consoles,
            About = "Les panneaux coulissants de la première Xbox 360 : on tourne les rubriques comme des pages.",
            Nav = TypeNavigation.Blades,
            Home = TypeAccueil.Blade,
            Wall = Decors.Blades,
            Sounds = SonoritesThemes.Lames,
            Light = true,
            Bg = "#d9dfe0",
            Deep = "#f3f6f6",
            Solid = "#ffffff",
            Ink = "#1d2a30",
            Mut = "#4d5b62",
            Acc = "#3f7f0c",
            AccInk = "#ffffff",
            Tint = "#ffffff",
            PanelAlpha = .62,
            Sun = "#8f4700",
            Ok = "#2b6e12",
            Bad = "#a8201a",
            Field = "#99ffffff",
            Shade = "#1F1d2a30",
            Round = .5,
        },
        new()
        {
            Id = "xmb",
            Name = "XMB",
            Group = Consoles,
            About = "La croix de la PlayStation 3 : une rangée d'icônes, une colonne, et l'onde qui défile.",
            Nav = TypeNavigation.Cross,
            Home = TypeAccueil.Cross,
            Wall = Decors.Wave,
            Sounds = SonoritesThemes.Croix,
            Pace = 40,
            Bg = Decors.Tide(.5),
            Deep = Decors.Tide(.2),
            Solid = Decors.Tide(.55),
            Field = "#24ffffff",
            Ink = "#ffffff",
            Mut = "#dfe3ea",
            Acc = "#ffffff",
            AccInk = "#14202e",
            Sun = "#ffe39a",
            Scrim = .4,
            TitleWeight = FontWeight.Light,
            Round = .15,
        },
        new()
        {
            Id = "chaines",
            Name = "Chaînes",
            Group = Consoles,
            About = "La grille de la Wii : chaque jeu est une chaîne sur un mur blanc, l'horloge en bas.",
            Nav = TypeNavigation.Channels,
            Home = TypeAccueil.Channels,
            Wall = Decors.Channels,
            Sounds = SonoritesThemes.Chaines,
            Pace = 0,
            Light = true,
            Bg = "#e9edf0",
            Deep = "#f8fafb",
            Solid = "#ffffff",
            Ink = "#3b4247",
            Mut = "#59656d",
            Acc = "#0b78a3",
            AccInk = "#ffffff",
            Tint = "#ffffff",
            PanelAlpha = .85,
            Sun = "#0b78a3",
            Ok = "#1e7a4a",
            Bad = "#b3261e",
            Field = "#14000000",
            Shade = "#14000000",
            Display = Polices.Nunito,
            Body = Polices.Nunito,
            TitleWeight = FontWeight.SemiBold,
            Round = 1.1,
        },
        new()
        {
            Id = "blocs",
            Name = "Monde des blocs",
            Group = Games,
            About =
                "Un ciel de jeu de plateforme : les jeux sont les niveaux d'une carte, les rubriques des blocs à frapper.",
            Nav = TypeNavigation.Ground,
            Home = TypeAccueil.Map,
            Wall = Decors.Blocks,
            Sounds = SonoritesThemes.Blocs,
            Light = true,
            Bg = "#7cc8ff",
            Deep = "#c9ebff",
            Solid = "#fff4cf",
            Ink = "#2a1a12",
            Mut = "#54402f",
            Acc = "#d3261f",
            AccInk = "#ffffff",
            Tint = "#fff8e2",
            PanelAlpha = .86,
            Sun = "#9a4300",
            Ok = "#1c6b1c",
            Bad = "#a31515",
            Field = "#ffffff",
            Shade = "#332a1a12",
            Display = Polices.Pixel,
            Body = Polices.Nunito,
            TitleWeight = FontWeight.Normal,
            TitleScale = .58,
            Round = .25,
            Line = true,
            Scrim = .72,
            Bottom = 90,
        },
        new()
        {
            Id = "vitesse",
            Name = "Zone émeraude",
            Group = Games,
            About = "Collines à damier qui filent, bandes inclinées et lettrage de course : tout va vite.",
            Nav = TypeNavigation.Slant,
            Home = TypeAccueil.Strips,
            Wall = Decors.Speed,
            Sounds = SonoritesThemes.Vitesse,
            Pace = 33,
            Bg = "#1250cc",
            Deep = "#072a70",
            Solid = "#0f3fa8",
            Ink = "#ffffff",
            Mut = "#d2e2ff",
            Acc = "#ffd21f",
            AccInk = "#1b2a5c",
            Tint = "#0a2f86",
            PanelAlpha = .74,
            Sun = "#ffd21f",
            Ok = "#8dffa8",
            Bad = "#ffc0b6",
            Field = "#66031a4d",
            Display = Polices.Racing,
            Body = Polices.Nunito,
            TitleWeight = FontWeight.Normal,
            TitleScale = 1.1,
            Round = .2,
            Line = true,
            Scrim = .74,
        },
        new()
        {
            Id = "vice",
            Name = "Néons de Vice",
            Group = Games,
            About =
                "Coucher de soleil rose, palmiers et néons des années 80, avec une planche de vignettes comme sur une jaquette.",
            Nav = TypeNavigation.Pause,
            Home = TypeAccueil.Collage,
            Wall = Decors.Vice,
            Sounds = SonoritesThemes.Vice,
            Pace = 50,
            Bg = "#3a1259",
            Deep = "#1b0733",
            Solid = "#45185f",
            Ink = "#fff2fb",
            Mut = "#ecc4e2",
            Acc = "#ff5fae",
            AccInk = "#2b0019",
            Tint = "#1c0735",
            PanelAlpha = .62,
            Sun = "#4bf0ee",
            Ok = "#7dffc8",
            Bad = "#ffb0a0",
            Field = "#26ffffff",
            Display = Polices.Script,
            Body = Polices.SystemText,
            TitleWeight = FontWeight.Normal,
            Round = .1,
            Scrim = .72,
        },
        new()
        {
            Id = "legende",
            Name = "Parchemin",
            Group = Games,
            About = "Une carte ancienne, des signets de tissu et un inventaire d'aventurier pour choisir son jeu.",
            Nav = TypeNavigation.Book,
            Home = TypeAccueil.Slots,
            Wall = Decors.Parchment,
            Sounds = SonoritesThemes.Legende,
            Pace = 0,
            Light = true,
            Bg = "#e2cf9f",
            Deep = "#efe1bb",
            Solid = "#f5eacb",
            Ink = "#3a2a17",
            Mut = "#64502f",
            Acc = "#2b5f35",
            AccInk = "#fdf6df",
            Tint = "#fff9e6",
            PanelAlpha = .5,
            Sun = "#8a4b05",
            Ok = "#2b5f35",
            Bad = "#96261b",
            Field = "#73fff9e6",
            Shade = "#2E3a2a17",
            Display = Polices.Tale,
            Body = Polices.Tale,
            TitleWeight = FontWeight.Bold,
            TitleScale = 1.08,
            TextScale = 1.12,
            Round = .2,
            Line = true,
        },
        new()
        {
            Id = "clair",
            Name = "Clair",
            Group = Simple,
            About = "Net et calme : fond blanc, menu à gauche, jaquettes à plat.",
            Nav = TypeNavigation.Side,
            Home = TypeAccueil.Shelves,
            Wall = Decors.Plain,
            Sounds = SonoritesThemes.Clair,
            Pace = 0,
            Light = true,
            Flat = true,
            Bg = "#f6f7f9",
            Deep = "#ffffff",
            Solid = "#ffffff",
            Ink = "#1a1d21",
            Mut = "#59616d",
            Acc = "#2159d6",
            AccInk = "#ffffff",
            Tint = "#ffffff",
            PanelAlpha = 1,
            Sun = "#2159d6",
            Ok = "#187a43",
            Bad = "#b3261e",
            Field = "#0F000000",
            Shade = "#12000000",
            Round = .45,
        },
        new()
        {
            Id = "nuit",
            Name = "Nuit",
            Group = Simple,
            About = "Noir complet et grands titres : rien d'autre que vos jeux. Idéal sur un écran OLED.",
            Nav = TypeNavigation.Top,
            Home = TypeAccueil.Index,
            Wall = Decors.Plain,
            Sounds = SonoritesThemes.Nuit,
            Pace = 0,
            Flat = true,
            Bg = "#000000",
            Deep = "#000000",
            Solid = "#111111",
            Ink = "#f2f2f2",
            Mut = "#a0a0a0",
            Acc = "#f2f2f2",
            AccInk = "#000000",
            Sun = "#f2f2f2",
            Field = "#26ffffff",
            Ok = "#9be59b",
            TitleWeight = FontWeight.Light,
            Round = 0,
        },
        new()
        {
            Id = "terminal",
            Name = "Terminal",
            Group = Simple,
            About = "Un vieil écran vert : la liste de tous les jeux au clavier, les rubriques sur F1 à F8.",
            Nav = TypeNavigation.Keys,
            Home = TypeAccueil.Table,
            Wall = Decors.Terminal,
            Sounds = SonoritesThemes.Terminal,
            Pace = 0,
            Flat = true,
            Line = true,
            Bg = "#020a04",
            Deep = "#010502",
            Solid = "#05170b",
            Ink = "#8dffa9",
            Mut = "#5fcf7d",
            Acc = "#8dffa9",
            AccInk = "#021206",
            Tint = "#8dffa9",
            PanelAlpha = .06,
            Sun = "#ffd166",
            Ok = "#d7ffe0",
            Bad = "#ff8f7a",
            Field = "#1F8dffa9",
            Display = Polices.Mono,
            Body = Polices.Mono,
            TitleWeight = FontWeight.Bold,
            TitleScale = .86,
            TextScale = .94,
            Round = 0,
            Caps = true,
        },
    ];

    public static ThemeLauncher Current { get; private set; } = All[0];

    public static ThemeLauncher Of(string? id) => All.FirstOrDefault(theme => theme.Id == id) ?? All[0];

    public static Color Alpha(string couleur, double alpha)
    {
        var couleurCourante = Color.Parse(couleur);
        return Color.FromArgb((byte)(alpha * 255), couleurCourante.R, couleurCourante.G, couleurCourante.B);
    }

    /// <summary>Mélange vers le blanc (positif) ou le noir (négatif).</summary>
    static Color Decaler(string couleur, double ecart)
    {
        var couleurCourante = Color.Parse(couleur);

        byte Vers(byte octet) => (byte)(octet + ((ecart > 0 ? 255 : 0) - octet) * Math.Abs(ecart));

        return Color.FromRgb(Vers(couleurCourante.R), Vers(couleurCourante.G), Vers(couleurCourante.B));
    }

    /// <summary>
    /// Applique les couleurs, les polices et les arrondis. Les pages déjà ouvertes doivent ensuite être reconstruites.
    /// </summary>
    public static void Apply(string? id)
    {
        var theme = Current = Of(id);

        void Peindre(SolidColorBrush pinceau, Color couleur) => pinceau.Color = couleur;

        Peindre(Ui.Ink, Color.Parse(theme.Ink));
        Peindre(Ui.Acc, Color.Parse(theme.Acc));
        Peindre(Ui.AccInk, Color.Parse(theme.AccInk));
        Peindre(Ui.Sun, Color.Parse(theme.Sun));
        Peindre(Ui.Ok, Color.Parse(theme.Ok));
        Peindre(Ui.Bad, Color.Parse(theme.Bad));
        Peindre(Ui.Shade, Color.Parse(theme.Shade));
        Peindre(Ui.Panel, Alpha(theme.Tint, theme.PanelAlpha));

        var app = Application.Current!;
        app.RequestedThemeVariant = theme.Light ? ThemeVariant.Light : ThemeVariant.Dark;
        var ressources = app.Resources;

        void B(string cle, Color couleur) => ressources[cle] = new SolidColorBrush(couleur).ToImmutable();

        // Sur fond clair, les boutons sont teintés avec l'encre : un voile blanc ne se verrait pas.
        var voile = theme.Veil;
        B("Veil1", Alpha(voile, .07));
        B("Veil2", Alpha(voile, .10));
        B("Veil3", Alpha(voile, .15));
        B("Veil4", Alpha(voile, .17));
        B("Veil5", Alpha(voile, .22));
        B("Veil6", Alpha(voile, .28));
        B("Ink", Color.Parse(theme.Ink));
        B("Mut", Color.Parse(theme.Mut));
        B("Solid", Color.Parse(theme.Solid));
        B("Acc", Color.Parse(theme.Acc));
        B("AccInk", Color.Parse(theme.AccInk));
        B("AccHot", theme.Id == "raxo" ? Color.Parse("#FF946F") : Decaler(theme.Acc, theme.Light ? -.16 : .3));
        B("AccDown", theme.Id == "raxo" ? Color.Parse("#F06C44") : Decaler(theme.Acc, -.24));
        // Élément choisi : l'encre et le fond s'inversent.
        B("On", Color.Parse(theme.Ink));
        B("OnHot", theme.Light ? Decaler(theme.Ink, .16) : Decaler(theme.Ink, .5));

        Color encreChoisie;

        if (theme.Id == "raxo")
        {
            encreChoisie = Color.Parse("#35202D");
        }
        else if (theme.Light)
        {
            encreChoisie = Colors.White;
        }
        else
        {
            encreChoisie = Color.Parse(theme.Deep);
        }

        B("OnInk", encreChoisie);

        B("Field", Color.Parse(theme.Field));
        B("FieldHot", theme.Id == "raxo" ? Color.Parse("#57000000") : Color.Parse(theme.Field));
        B("Focus", Color.Parse(theme.Sun));
        B("Glass", theme.Light ? Alpha("#ffffff", .72) : Color.Parse("#66000000"));
        B("GlassHot", theme.Light ? Alpha("#ffffff", .92) : Color.Parse("#90000000"));
        B("Track", theme.Light ? Alpha(theme.Ink, .2) : Color.Parse("#4D000000"));

        foreach (var (cle, taille) in new[] { ("RSmall", 16.0), ("RField", 18), ("RMid", 20), ("RBig", 26) })
        {
            ressources[cle] = Ui.R(taille);
        }

        ressources["ControlCornerRadius"] = Ui.R(16);
        ressources["OverlayCornerRadius"] = Ui.R(20);
        ressources["ContentControlThemeFontFamily"] = theme.Body;
        ressources["SystemAccentColor"] = Color.Parse(theme.Acc);
        Ambiance.Reset();
    }
}
