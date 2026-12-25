using Avalonia;
using Avalonia.Animation;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Pastille clignotante et nom du serveur : verts s'il répond, rouges sinon. Le serveur est interrogé régulièrement,
/// tant que la pastille est affichée.
/// </summary>
sealed class EtatServeur : UserControl
{
    static readonly TimeSpan Intervalle = TimeSpan.FromSeconds(5);
    static readonly TimeSpan AttenteMaximale = TimeSpan.FromSeconds(8);

    readonly string _nomServeur;
    readonly Func<CancellationToken, Task> _interroger;
    readonly DispatcherTimer _minuterie = new() { Interval = Intervalle };
    readonly TextBlock _texte = Ui.Text("", 15, null, true);

    readonly Border _pastille = new()
    {
        Width = 11,
        Height = 11,
        CornerRadius = new(6),
        VerticalAlignment = VerticalAlignment.Center,
    };

    CancellationTokenSource? _arret;
    bool _verificationEnCours;

    /// <param name="interroger">Échange avec le serveur ; une exception signifie qu'il ne répond pas.</param>
    public EtatServeur(string nomServeur, Func<CancellationToken, Task> interroger)
    {
        _nomServeur = nomServeur;
        _interroger = interroger;
        _texte.MaxWidth = 390;
        _texte.TextWrapping = TextWrapping.NoWrap;
        _texte.TextTrimming = TextTrimming.CharacterEllipsis;
        _texte.VerticalAlignment = VerticalAlignment.Center;
        _minuterie.Tick += (_, _) => Verifier();

        HorizontalAlignment = HorizontalAlignment.Center;
        Content = Ui.Row(10, _pastille, _texte);
        Afficher(true);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs evenement)
    {
        base.OnAttachedToVisualTree(evenement);
        _arret = new();
        _minuterie.Start();
        Clignoter(_arret.Token);
        Verifier();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs evenement)
    {
        base.OnDetachedFromVisualTree(evenement);
        _minuterie.Stop();
        _arret?.Cancel();
        _arret = null;
    }

    void Clignoter(CancellationToken arret)
    {
        Animation clignotement;

        if (!FonctionsWindows.Animations)
        {
            return;
        }

        clignotement = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(800),
            IterationCount = IterationCount.Infinite,
            PlaybackDirection = PlaybackDirection.Alternate,
            Children =
            {
                new KeyFrame { Cue = new(0), Setters = { new Setter(OpacityProperty, 1.0) } },
                new KeyFrame { Cue = new(1), Setters = { new Setter(OpacityProperty, 0.2) } },
            },
        };

        _ = clignotement.RunAsync(_pastille, arret);
    }

    async void Verifier()
    {
        bool connecte;
        CancellationToken arret;

        if (_verificationEnCours || _arret is null)
        {
            return;
        }

        arret = _arret.Token;
        _verificationEnCours = true;

        using (var limite = CancellationTokenSource.CreateLinkedTokenSource(arret))
        {
            limite.CancelAfter(AttenteMaximale);

            try
            {
                await _interroger(limite.Token);
                connecte = true;
            }
            catch (Exception)
            {
                connecte = false;
            }
        }

        _verificationEnCours = false;

        if (!arret.IsCancellationRequested)
        {
            Afficher(connecte);
        }
    }

    void Afficher(bool connecte)
    {
        IBrush couleur;
        string texte;

        if (connecte)
        {
            couleur = Ui.Ok;
            texte = $"Connecté au serveur {_nomServeur}";
        }
        else
        {
            couleur = Ui.Bad;
            texte = $"Serveur {_nomServeur} injoignable";
        }

        _pastille.Background = couleur;
        _texte.Foreground = couleur;
        _texte.Text = texte;
        AutomationProperties.SetName(this, texte);
    }
}
