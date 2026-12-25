namespace RaxoShare.Network.Serveur;

/// <summary>
/// Consoles reconnues par le nom d'un dossier ou par l'extension d'un fichier. Leurs noms sont ceux déjà employés par
/// les émulateurs proposés et par les dossiers d'images.
/// </summary>
public static class ConsolesConnues
{
    public const string Arcade = "Arcade";

    public static readonly ConsoleReconnue[] Toutes =
    [
        new(Arcade, ["MAME", "FBNeo", "Neo Geo"], [".7z"]),
        new("Atari 2600", [], [".a26"]),
        new("Microsoft Xbox", ["Xbox"], [".xiso", ".iso"]),
        new("Microsoft Xbox 360", ["Xbox 360", "X360"], [".xex", ".iso", ".zar"]),
        new("NEC TurboGrafx-16", ["PC Engine", "PCE", "TG16"], [".pce", ".cue", ".chd"]),
        new("Nintendo 3DS", ["3DS", "N3DS"], [".3ds", ".cci", ".cxi", ".3dsx"]),
        new("Nintendo 64", ["N64"], [".z64", ".n64", ".v64"]),
        new("Nintendo DS", ["NDS", "DS"], [".nds"]),
        new("Nintendo Entertainment System", ["NES", "Famicom"], [".nes", ".unf", ".fds"]),
        new("Nintendo Game Boy", ["Game Boy", "GB"], [".gb"]),
        new("Nintendo Game Boy Color", ["Game Boy Color", "GBC"], [".gbc"]),
        new("Nintendo Game Boy Advance", ["Game Boy Advance", "GBA"], [".gba"]),
        new("Nintendo GameCube", ["GameCube", "NGC", "GC"], [".m3u", ".rvz", ".gcz", ".gcm", ".iso", ".ciso"]),
        new("Nintendo Switch", ["Switch", "NSW"], [".xci", ".nsp", ".nca"]),
        new("Nintendo Switch 2", ["Switch 2"], [".xci", ".nsp", ".nup"]),
        new("Nintendo Wii", ["Wii"], [".m3u", ".rvz", ".wbfs", ".gcz", ".iso", ".wad", ".ciso"]),
        new("Nintendo Wii U", ["Wii U"], [".wua", ".wud", ".wux", ".rpx"]),
        new("Sammy Atomiswave", ["Atomiswave"], [".lst"]),
        new("Sega Dreamcast", ["Dreamcast", "DC"], [".m3u", ".gdi", ".chd", ".cdi", ".cue"]),
        new("Sega Game Gear", ["Game Gear", "GG"], [".gg"]),
        new("Sega Genesis", ["Mega Drive", "Genesis", "Sega Mega Drive"], [".md", ".gen", ".smd"]),
        new("Sega Master System", ["Master System", "SMS"], [".sms"]),
        new("Sega Naomi", ["Naomi"], [".lst"]),
        new("Sony Playstation", ["PlayStation", "PSX", "PS1"], [".m3u", ".cue", ".chd", ".pbp", ".ccd", ".iso"]),
        new("Sony Playstation 2", ["PlayStation 2", "PS2"], [".m3u", ".cue", ".chd", ".iso", ".cso", ".zso"]),
        new("Sony Playstation 3", ["PlayStation 3", "PS3"], [".iso"]),
        new("Sony PSP", ["PSP", "PlayStation Portable"], [".iso", ".cso", ".chd", ".pbp"]),
        new(
            "Super Nintendo Entertainment System",
            ["Super Nintendo", "SNES", "Super Famicom", "SFC"],
            [".sfc", ".smc"]
        ),
    ];

    static readonly Dictionary<string, ConsoleReconnue> ParCle = Indexer();

    static Dictionary<string, ConsoleReconnue> Indexer()
    {
        var index = new Dictionary<string, ConsoleReconnue>();

        foreach (var console in Toutes)
        {
            index[ServiceVisuels.Plain(console.Nom)] = console;

            foreach (var dossier in console.Dossiers)
            {
                index[ServiceVisuels.Plain(dossier)] = console;
            }
        }

        return index;
    }

    /// <summary>Console désignée par ce nom, sans tenir compte des espaces, des tirets ni de la casse.</summary>
    public static ConsoleReconnue? Trouver(string nom)
    {
        return ParCle.GetValueOrDefault(ServiceVisuels.Plain(nom));
    }
}
