using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Émulateurs proposés d'office, chacun depuis son projet officiel, en version Windows 64 bits. Les consoles portent
/// le nom donné dans ConsolesConnues : c'est lui qui associe les jeux à l'émulateur.
/// </summary>
public static class SourcesOrigine
{
    public static readonly SourceEmulateur[] Toutes =
    [
        new(
            "duckstation",
            "DuckStation",
            "PlayStation, avec une image améliorée. Demande un BIOS.",
            ["Sony Playstation"],
            TypesSource.GitHub,
            "https://github.com/stenzek/duckstation",
            "duckstation-windows-x64-release.zip",
            "duckstation-qt-*.exe",
            "-batch -fullscreen"
        ),
        new(
            "pcsx2",
            "PCSX2",
            "PlayStation 2. Demande un BIOS.",
            ["Sony Playstation 2"],
            TypesSource.GitHub,
            "https://github.com/PCSX2/pcsx2",
            "pcsx2-*-windows-x64-Qt.7z",
            "pcsx2-qt.exe",
            "-batch -fullscreen"
        ),
        new(
            "rpcs3",
            "RPCS3",
            "PlayStation 3. Demande le micrologiciel de Sony, à installer depuis l'émulateur.",
            ["Sony Playstation 3"],
            TypesSource.GitHub,
            "https://github.com/RPCS3/rpcs3-binaries-win",
            "rpcs3-*_win64*.7z",
            "rpcs3.exe",
            "--no-gui"
        ),
        new(
            "shadps4",
            "shadPS4",
            "PlayStation 4, encore expérimental.",
            ["Sony Playstation 4"],
            TypesSource.GitHub,
            "https://github.com/shadps4-emu/shadPS4",
            "shadps4-win64-sdl-*.zip",
            "shadPS4.exe",
            ""
        ),
        new(
            "ppsspp",
            "PPSSPP",
            "PSP, sans BIOS.",
            ["Sony PSP"],
            TypesSource.GitHub,
            "https://github.com/hrydgard/ppsspp",
            "PPSSPP-*-Windows-x64.zip",
            "PPSSPPWindows64.exe",
            "--fullscreen"
        ),
        new(
            "vita3k",
            "Vita3K",
            "PlayStation Vita, encore expérimental. Les jeux s'installent et se lancent depuis l'émulateur.",
            ["Sony Playstation Vita"],
            TypesSource.GitHub,
            "https://github.com/Vita3K/Vita3K",
            "windows-latest.zip",
            "Vita3K.exe"
        ),
        new(
            "mesen",
            "Mesen",
            "Consoles 8 et 16 bits, très fidèle.",
            [
                "Nintendo Entertainment System",
                "Super Nintendo Entertainment System",
                "Nintendo Game Boy",
                "Nintendo Game Boy Color",
                "NEC TurboGrafx-16",
                "Sega Master System",
                "Sega Game Gear",
            ],
            TypesSource.GitHub,
            "https://github.com/SourMesen/Mesen2",
            "Mesen_*_Windows.zip",
            "Mesen.exe",
            "--fullscreen"
        ),
        new(
            "snes9x",
            "Snes9x",
            "Super Nintendo, léger et rapide.",
            ["Super Nintendo Entertainment System"],
            TypesSource.GitHub,
            "https://github.com/snes9xgit/snes9x",
            "snes9x-*-win32-x64.zip",
            "snes9x*.exe",
            "-fullscreen"
        ),
        new(
            "rmg",
            "Rosalie's Mupen GUI",
            "Nintendo 64.",
            ["Nintendo 64"],
            TypesSource.GitHub,
            "https://github.com/Rosalie241/RMG",
            "RMG-Portable-Windows64-*.zip",
            "RMG.exe",
            "--fullscreen --nogui --quit-after-emulation"
        ),
        new(
            "mgba",
            "mGBA",
            "Game Boy Advance, et les Game Boy précédentes.",
            ["Nintendo Game Boy Advance", "Nintendo Game Boy", "Nintendo Game Boy Color"],
            TypesSource.GitHub,
            "https://github.com/mgba-emu/mgba",
            "mGBA-*-win64.7z",
            "mGBA.exe",
            "-f"
        ),
        new(
            "melonds",
            "melonDS",
            "Nintendo DS.",
            ["Nintendo DS"],
            TypesSource.GitHub,
            "https://github.com/melonDS-emu/melonDS",
            "melonDS-*-windows-x86_64.zip",
            "melonDS.exe",
            "-f"
        ),
        new(
            "azahar",
            "Azahar",
            "Nintendo 3DS, successeur de Citra.",
            ["Nintendo 3DS"],
            TypesSource.GitHub,
            "https://github.com/azahar-emu/azahar",
            "azahar-windows-msvc-*.zip",
            "azahar.exe",
            "-f"
        ),
        new(
            "dolphin",
            "Dolphin",
            "GameCube et Wii.",
            ["Nintendo GameCube", "Nintendo Wii"],
            TypesSource.Dolphin,
            "https://dolphin-emu.org/download/",
            "dolphin-*-x64.7z",
            "Dolphin.exe",
            "-b -e"
        ),
        new(
            "cemu",
            "Cemu",
            "Wii U.",
            ["Nintendo Wii U"],
            TypesSource.GitHub,
            "https://github.com/cemu-project/Cemu",
            "cemu-*-windows-x64.zip",
            "Cemu.exe",
            "-f -g"
        ),
        new(
            "ares",
            "ares",
            "Mega Drive et de nombreuses autres consoles, très fidèle.",
            ["Sega Genesis", "Sega Master System", "Sega Game Gear"],
            TypesSource.GitHub,
            "https://github.com/ares-emulator/ares",
            "ares-windows-x64.zip",
            "ares.exe",
            "--fullscreen"
        ),
        new(
            "flycast",
            "Flycast",
            "Dreamcast, et les bornes Naomi et Atomiswave.",
            ["Sega Dreamcast", "Sega Naomi", "Sammy Atomiswave"],
            TypesSource.GitHub,
            "https://github.com/flyinghead/flycast",
            "flycast-win64-*.zip",
            "flycast.exe",
            ""
        ),
        new(
            "xemu",
            "xemu",
            "Première Xbox. Demande un BIOS et une image de disque dur.",
            ["Microsoft Xbox"],
            TypesSource.GitHub,
            "https://github.com/xemu-project/xemu",
            "xemu-win-x86_64-release.zip",
            "xemu.exe",
            "-full-screen -dvd_path"
        ),
        new(
            "xenia",
            "Xenia Canary",
            "Xbox 360.",
            ["Microsoft Xbox 360"],
            TypesSource.GitHub,
            "https://github.com/xenia-canary/xenia-canary-releases",
            "xenia_canary_windows*.zip",
            "xenia_canary.exe",
            "--fullscreen=true"
        ),
        new(
            "stella",
            "Stella",
            "Atari 2600.",
            ["Atari 2600"],
            TypesSource.GitHub,
            "https://github.com/stella-emu/stella",
            "Stella-*-windows.zip",
            "Stella.exe",
            "-fullscreen 1"
        ),
        new(
            "scummvm",
            "ScummVM",
            "Jeux d'aventure classiques sur PC. Les jeux s'ajoutent et se lancent depuis l'émulateur.",
            ["ScummVM"],
            TypesSource.GitHub,
            "https://github.com/scummvm/scummvm",
            Program: "scummvm.exe",
            Template: "https://downloads.scummvm.org/frs/scummvm/{version}/scummvm-{version}-win32-x86_64.zip"
        ),
        new(
            "retroarch",
            "RetroArch",
            "Réunit de nombreux émulateurs, appelés « cœurs », à choisir dans son menu.",
            ["Plusieurs consoles"],
            TypesSource.GitHub,
            "https://github.com/libretro/RetroArch",
            Program: "retroarch.exe",
            Template: "https://buildbot.libretro.com/stable/{version}/windows/x86_64/RetroArch.7z"
        ),
    ];
}
