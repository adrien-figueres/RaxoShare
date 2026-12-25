using RaxoShare.Setup.Interface;

namespace RaxoShare.Setup;

static class Program
{
    [STAThread]
    public static int Main(string[] args) =>
        ApplicationAssistant.Lancer(() => new FenetreAssistant(new ChoixInstallation()), args);
}
