using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;

namespace RaxoShare.Setup;

public class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime bureau)
        {
            bureau.MainWindow = new FenetreAssistant(new ChoixInstallation())
            {
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://RaxoShare-Serveur-Setup/Assets/raxo.ico"))),
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
