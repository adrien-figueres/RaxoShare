namespace RaxoShare.LauncherClient;

/// <summary>Les sons d'un thème, un par geste.</summary>
sealed class SonoriteTheme
{
    public required NoteSon[] Survol { get; init; }
    public required NoteSon[] Validation { get; init; }
    public required NoteSon[] Ouverture { get; init; }
    public required NoteSon[] Rubrique { get; init; }
    public required NoteSon[] Retour { get; init; }

    /// <summary>Volume du thème : les timbres riches paraissent plus forts que les sons purs.</summary>
    public double Niveau { get; init; } = 1;

    public NoteSon[] Notes(GesteInterface geste)
    {
        switch (geste)
        {
            case GesteInterface.Survol:
                return Survol;
            case GesteInterface.Validation:
                return Validation;
            case GesteInterface.Ouverture:
                return Ouverture;
            case GesteInterface.Rubrique:
                return Rubrique;
            case GesteInterface.Retour:
                return Retour;
            default:
                throw new ArgumentOutOfRangeException(nameof(geste));
        }
    }
}
