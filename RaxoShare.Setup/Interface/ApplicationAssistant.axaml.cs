using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;

namespace RaxoShare.Setup.Interface;

/// <summary>Application des installateurs : apparence commune, autour de la fenêtre propre à chacun.</summary>
public sealed partial class ApplicationAssistant : Application
{
    readonly Func<Window> _creerFenetre;

    ApplicationAssistant(Func<Window> creerFenetre)
    {
        _creerFenetre = creerFenetre;
    }

    public static int Lancer(Func<Window> creerFenetre, string[] args) =>
        AppBuilder
            .Configure(() => new ApplicationAssistant(creerFenetre))
            .UsePlatformDetect()
            .StartWithClassicDesktopLifetime(args);

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime bureau)
        {
            var fenetre = _creerFenetre();
            fenetre.Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://RaxoShare.Setup.Interface/Assets/raxo.ico")));
            Name = fenetre.Title;
            bureau.MainWindow = fenetre;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
