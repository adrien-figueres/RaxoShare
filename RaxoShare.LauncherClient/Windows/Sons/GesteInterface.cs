namespace RaxoShare.LauncherClient;

/// <summary>
/// Gestes qui ont un son, du plus discret au plus marquant : si plusieurs arrivent ensemble, le dernier de la liste
/// l'emporte.
/// </summary>
enum GesteInterface
{
    /// <summary>La sélection passe d'un élément à un autre.</summary>
    Survol,

    /// <summary>Un bouton est actionné, sans changer de page.</summary>
    Validation,

    /// <summary>Une page s'ouvre par-dessus la précédente.</summary>
    Ouverture,

    /// <summary>On passe à une autre rubrique.</summary>
    Rubrique,

    /// <summary>On revient en arrière.</summary>
    Retour,
}
