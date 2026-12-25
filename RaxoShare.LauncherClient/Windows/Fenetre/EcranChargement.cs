using System.Diagnostics;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace RaxoShare.LauncherClient;

/// <summary>Recouvre le bureau après la connexion, jusqu'à l'arrivée des premières données du serveur.</summary>
sealed class EcranChargement : UserControl
{
    static readonly TimeSpan DureeFondu = TimeSpan.FromMilliseconds(320);

    // Serveur très lent : mieux vaut montrer le bureau, qui se remplira peu à peu.
    static readonly TimeSpan DureeMaximale = TimeSpan.FromSeconds(20);

    // Vitesse à laquelle la jauge rejoint l'avancement réel.
    const double Vitesse = 7;

    readonly SessionLauncher _session;
    readonly LogoChargement _logo = new() { HorizontalAlignment = HorizontalAlignment.Center };
    readonly Stopwatch _horloge = Stopwatch.StartNew();
    readonly TextBlock _etape = Ui.Text("", 15, Ui.Mut);

    readonly ProgressBar _jauge = new()
    {
        Maximum = 1,
        Width = 340,
        HorizontalAlignment = HorizontalAlignment.Center,
    };

    double _dernierTemps;
    bool _termine;

    /// <summary>Avancement affiché, de 0 à 1.</summary>
    public double Shown { get; private set; }

    /// <summary>Les données sont là, ou ne viendront pas : le bureau peut être montré.</summary>
    public event Action? Finished;

    /// <param name="avancement">Point de départ de la jauge, quand le bureau est reconstruit pendant le chargement.</param>
    public EcranChargement(SessionLauncher session, double avancement)
    {
        TextBlock titre = Ui.Title("Chargement des données", 28);

        _session = session;
        Shown = avancement;
        titre.HorizontalAlignment = HorizontalAlignment.Center;
        _etape.HorizontalAlignment = HorizontalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(_jauge, "Chargement des données");

        var colonne = Ui.Column(20, _logo, titre, _jauge, _etape);
        colonne.HorizontalAlignment = HorizontalAlignment.Center;
        colonne.VerticalAlignment = VerticalAlignment.Center;

        Content = new Panel { Background = Ui.Bg, Children = { new FondEcran(), colonne } };
        Afficher();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs evenement)
    {
        base.OnAttachedToVisualTree(evenement);
        _dernierTemps = _horloge.Elapsed.TotalSeconds;
        DemanderImage();
    }

    void DemanderImage()
    {
        if (!_termine && TopLevel.GetTopLevel(this) is { } fenetre)
        {
            fenetre.RequestAnimationFrame(_ => Avancer());
        }
    }

    void Avancer()
    {
        double maintenant = _horloge.Elapsed.TotalSeconds;
        double ecoule = maintenant - _dernierTemps;

        _dernierTemps = maintenant;

        // La jauge ne recule jamais, même si le bureau vient d'être reconstruit.
        double cible = Math.Max(Shown, _session.LoadingProgress);
        Shown += (cible - Shown) * (1 - Math.Exp(-ecoule * Vitesse));
        Afficher();

        if (DoitFinir())
        {
            _termine = true;
            Finished?.Invoke();
            return;
        }

        DemanderImage();
    }

    bool DoitFinir()
    {
        if (_session.Unreachable || _horloge.Elapsed > DureeMaximale)
        {
            return true;
        }

        return !_session.Loading && Shown > .985;
    }

    void Afficher()
    {
        _logo.Montrer(Shown);
        _jauge.Value = Shown;
        _etape.Text = _session.LoadingStep;
    }

    /// <summary>Laisse apparaître le bureau, puis prévient que l'écran peut être retiré.</summary>
    public async Task FadeOutAsync()
    {
        IsHitTestVisible = false;

        if (!FonctionsWindows.Animations)
        {
            return;
        }

        Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = DureeFondu }];
        Opacity = 0;
        await Task.Delay(DureeFondu);
    }
}
