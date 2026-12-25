using Avalonia.Controls;

namespace RaxoShare.Setup.Interface;

/// <summary>Étape d'un installateur. Leave vérifie la saisie avant de continuer et renvoie le problème trouvé.</summary>
public sealed record EtapeParcours(
    string Name,
    string Hint,
    Func<Control> Build,
    Func<bool> Ready,
    Func<Task<string?>>? Leave = null
);
