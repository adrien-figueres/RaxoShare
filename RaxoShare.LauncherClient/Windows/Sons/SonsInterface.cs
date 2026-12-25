using System.Diagnostics;
using Avalonia.Threading;

namespace RaxoShare.LauncherClient;

/// <summary>Sons de navigation du thème en cours. À appeler depuis le fil de l'interface.</summary>
static class SonsInterface
{
    /// <summary>Écart minimal entre deux survols, pour une touche maintenue ou une souris rapide.</summary>
    const long EcartEntreSurvols = 45;

    /// <summary>Après un son plus marquant, la page qui apparaît ne doit pas en déclencher d'autres.</summary>
    const long SilenceApresAction = 250;

    static readonly Dictionary<(string Theme, GesteInterface Geste), short[]> Prepares = [];
    static readonly Stopwatch Horloge = Stopwatch.StartNew();

    static GesteInterface? _enAttente;
    static long _prochainSurvol;

    /// <summary>Réglage « Sons de navigation » de ce PC.</summary>
    public static bool Enabled { get; set; } = true;

    /// <summary>
    /// Demande le son d'un geste. Un clic peut en cumuler plusieurs (le bouton, puis la page qu'il ouvre) : seul le plus
    /// marquant est joué.
    /// </summary>
    public static void Play(GesteInterface geste)
    {
        if (!Enabled)
        {
            return;
        }

        if (geste == GesteInterface.Survol && Horloge.ElapsedMilliseconds < _prochainSurvol)
        {
            return;
        }

        if (_enAttente is not null)
        {
            if (geste > _enAttente.Value)
            {
                _enAttente = geste;
            }

            return;
        }

        _enAttente = geste;
        Dispatcher.UIThread.Post(JouerEnAttente, DispatcherPriority.Send);
    }

    static void JouerEnAttente()
    {
        if (_enAttente is null)
        {
            return;
        }

        GesteInterface geste = _enAttente.Value;
        _enAttente = null;

        if (geste == GesteInterface.Survol)
        {
            _prochainSurvol = Horloge.ElapsedMilliseconds + EcartEntreSurvols;
        }
        else
        {
            _prochainSurvol = Horloge.ElapsedMilliseconds + SilenceApresAction;
        }

        LecteurSons.Jouer(Preparer(ThemeLauncher.Current, geste));
    }

    /// <summary>Chaque son est calculé une seule fois, à son premier usage.</summary>
    static short[] Preparer(ThemeLauncher theme, GesteInterface geste)
    {
        (string, GesteInterface) cle = (theme.Id, geste);

        if (!Prepares.ContainsKey(cle))
        {
            Prepares[cle] = SynthetiseurSons.Generer(theme.Sounds, geste);
        }

        return Prepares[cle];
    }
}
