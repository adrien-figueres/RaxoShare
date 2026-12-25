using Avalonia.Media;

namespace RaxoShare.LauncherClient;

static class Polices
{
    public static readonly FontFamily Fredoka = PoliceIncluse("Fredoka");
    public static readonly FontFamily Nunito = PoliceIncluse("Nunito");
    public static readonly FontFamily Pixel = PoliceIncluse("Press Start 2P");
    public static readonly FontFamily Script = PoliceIncluse("Pacifico");
    public static readonly FontFamily Racing = PoliceIncluse("Racing Sans One");
    public static readonly FontFamily Tale = PoliceIncluse("Almendra");
    public static readonly FontFamily System = new("Segoe UI Variable Display, Segoe UI");
    public static readonly FontFamily SystemText = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily Mono = new("Cascadia Mono, Consolas");

    static FontFamily PoliceIncluse(string nom) => new("avares://RaxoShare/Assets#" + nom);
}
