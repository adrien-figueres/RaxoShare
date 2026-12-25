using RaxoShare.Setup.Interface;

namespace RaxoShare.Setup.Launcher;

static class Program
{
    [STAThread]
    public static int Main(string[] args) =>
        ApplicationAssistant.Lancer(() => new FenetreAssistantLauncher(new InstallateurLauncher()), args);
}
