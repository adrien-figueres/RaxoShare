namespace RaxoShare.LauncherClient;

/// <summary>Bruit dont on ne garde que les hauteurs voisines d'une fréquence.</summary>
sealed class FiltreSouffle
{
    const double Amortissement = 0.5;

    // Toujours le même tirage : un son est identique d'un lancement à l'autre.
    readonly Random _hasard = new(12);

    double _grave;
    double _bande;

    public double Suivant(double frequence)
    {
        double bruit = _hasard.NextDouble() * 2 - 1;
        double reglage = 2 * Math.Sin(Math.PI * frequence / SynthetiseurSons.Cadence);

        _grave += reglage * _bande;
        double aigu = bruit - _grave - Amortissement * _bande;
        _bande += reglage * aigu;

        return _bande;
    }
}
