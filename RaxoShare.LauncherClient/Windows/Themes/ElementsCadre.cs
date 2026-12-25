using Avalonia.Controls;

namespace RaxoShare.LauncherClient;

/// <summary>Éléments que la coque prête au thème pour composer son cadre.</summary>
sealed record ElementsCadre(
    Control Page,
    Control Menu,
    Control Playing,
    Control Job,
    Control People,
    Control Clock,
    (string Id, string Name)[] Sections,
    Func<string, string, bool, Button> Button,
    Action<int> Step,
    Action Home
)
{
    /// <summary>Appelé quand la rubrique affichée change.</summary>
    public Action<string>? Moved { get; set; }
}
