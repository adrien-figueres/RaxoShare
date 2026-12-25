using Avalonia;

namespace RaxoShare.LauncherClient;

static class Program
{
    /// <summary>Dossier des réglages ; remplaçable pour les essais.</summary>
    public static readonly string DataDir = Environment.GetEnvironmentVariable("RAXOSHARE_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RaxoShare");

    public static readonly string SettingsFile = Path.Combine(DataDir, "settings.dat");

    public static readonly EventWaitHandle ShowRequested = new(
        false,
        EventResetMode.AutoReset,
        @"Local\RaxoShare.Show."
            + Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(DataDir))
            )[..16],
        out First
    );

    public static bool First;

    [STAThread]
    public static int Main(string[] args)
    {
        if (!First)
        {
            ShowRequested.Set();
            return 0;
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}
