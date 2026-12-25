using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Network.Client;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Mise à jour demandée par l'utilisateur : jauge du téléchargement, puis passage à Windows Installer, qui ferme le
/// launcher, le remplace et le rouvre.
/// </summary>
sealed class EcranMiseAJour : Panel
{
    /// <summary>Le temps de lire que le launcher va se fermer.</summary>
    static readonly TimeSpan AttenteAvantFermeture = TimeSpan.FromSeconds(3);

    static readonly (EtapeMiseAJour Etape, string Nom)[] Etapes =
    [
        (EtapeMiseAJour.Telechargement, "Téléchargement"),
        (EtapeMiseAJour.Installation, "Installation"),
        (EtapeMiseAJour.Reouverture, "Réouverture"),
    ];

    readonly FenetrePrincipale _fenetre;
    readonly SessionLauncher _session;
    readonly CancellationTokenSource _arret = new();
    readonly TextBlock _titre = Ui.Title("", 32);
    readonly TextBlock _detail = Ui.Text("", 16, Ui.Mut);
    readonly TextBlock _pourcentage = Ui.Title("", 46);
    readonly StackPanel _etapes = Ui.Row(22);
    readonly StackPanel _boutons = Ui.Row(12);

    readonly ProgressBar _jauge = new()
    {
        Maximum = 100,
        Height = 16,
        MinHeight = 16,
        CornerRadius = new(8),
        Foreground = Ui.Acc,
        HorizontalAlignment = HorizontalAlignment.Stretch,
    };

    /// <summary>L'utilisateur revient au launcher sans mettre à jour.</summary>
    public event Action? Closed;

    public EcranMiseAJour(FenetrePrincipale fenetre, SessionLauncher session)
    {
        _fenetre = fenetre;
        _session = session;

        var boite = new Boite3D(null, null, 1.1, motif: 2)
        {
            Floating = true,
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        var contenu = Ui.Column(20, boite, _titre, _detail, _pourcentage, _jauge, _etapes, _boutons);

        boite.Turn(28, true);
        contenu.Width = 520;

        foreach (var texte in new[] { _titre, _detail, _pourcentage })
        {
            texte.HorizontalAlignment = HorizontalAlignment.Center;
            texte.TextAlignment = TextAlignment.Center;
        }

        _etapes.HorizontalAlignment = HorizontalAlignment.Center;
        _boutons.HorizontalAlignment = HorizontalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(_jauge, "Avancement de la mise à jour");

        // La touche Tab reste dans cet écran, qui recouvre le bureau.
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        Background = new SolidColorBrush(Color.FromArgb(225, 16, 7, 14));

        Children.Add(
            new ScrollViewer
            {
                Content = new Border
                {
                    Child = contenu,
                    Background = Ui.Solid,
                    CornerRadius = Ui.R(36),
                    Padding = new(44, 38),
                    Margin = new(20),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            }
        );
    }

    /// <summary>Interrompt le téléchargement en cours, s'il y en a un.</summary>
    public void Cancel()
    {
        _arret.Cancel();
    }

    public async void Start()
    {
        string? fichier = null;

        try
        {
            RefuserSiOccupe();
            AfficherTelechargement();

            fichier = await _fenetre.DownloadUpdateAsync(
                _session,
                new Progress<AvancementTelechargement>(AfficherAvancement),
                _arret.Token
            );

            // Une partie a pu être lancée à distance pendant le téléchargement.
            RefuserSiOccupe();
            AfficherInstallation();
            await Task.Delay(AttenteAvantFermeture, _arret.Token);
            _fenetre.InstallUpdate(fichier);
        }
        catch (OperationCanceledException)
        {
            Effacer(fichier);
            Closed?.Invoke();
        }
        catch (Win32Exception)
        {
            Effacer(fichier);
            AfficherEchec("Windows Installer ne démarre pas sur ce PC.");
        }
        catch (Exception erreur)
        {
            Effacer(fichier);
            AfficherEchec(Bureau.Explain(erreur));
        }
    }

    /// <summary>Retire l'installateur qui ne servira pas, avec son dossier temporaire.</summary>
    static void Effacer(string? fichier)
    {
        if (fichier is null)
        {
            return;
        }

        try
        {
            Directory.Delete(Path.GetDirectoryName(fichier)!, true);
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            // Dossier temporaire : Windows finira par le nettoyer.
        }
    }

    /// <summary>L'installation ferme le launcher : une partie perdrait son temps de jeu.</summary>
    void RefuserSiOccupe()
    {
        if (!_session.Idle)
        {
            throw new InvalidOperationException(
                "Un jeu est ouvert ou en cours d'installation. Attendez la fin, puis réessayez."
            );
        }
    }

    // ---------- affichage ----------
    void AfficherTelechargement()
    {
        _titre.Text = "On prépare la nouvelle version";
        _detail.Text = "Connexion au serveur…";
        _pourcentage.Text = "0 %";
        _pourcentage.IsVisible = true;
        _jauge.Value = 0;
        _jauge.IsVisible = true;
        _jauge.IsIndeterminate = false;
        AfficherEtapes(EtapeMiseAJour.Telechargement);
        AfficherBoutons(Ui.Button("Annuler", Cancel));
    }

    void AfficherAvancement(AvancementTelechargement avancement)
    {
        // Le dernier avis peut arriver après le passage à l'étape suivante, ou après une annulation.
        if (_jauge.IsIndeterminate || !_jauge.IsVisible || _arret.IsCancellationRequested)
        {
            return;
        }

        if (avancement.Total <= 0)
        {
            _pourcentage.Text = "";
            _detail.Text = $"{Ui.Size(avancement.Done)} reçus";
            return;
        }

        _jauge.Value = avancement.Done * 100.0 / avancement.Total;
        _pourcentage.Text = $"{Math.Floor(_jauge.Value):0} %";
        _detail.Text = $"{Ui.Size(avancement.Done)} sur {Ui.Size(avancement.Total)}";
    }

    void AfficherInstallation()
    {
        _titre.Text = "Tout est prêt !";
        _detail.Text = "RaxoShare va se fermer, s'installer, puis se rouvrir tout seul. Vous n'avez rien à faire.";
        _pourcentage.IsVisible = false;
        _jauge.IsIndeterminate = true;
        AfficherEtapes(EtapeMiseAJour.Installation);
        AfficherBoutons();
    }

    void AfficherEchec(string message)
    {
        _titre.Text = "La mise à jour n'a pas pu se faire";
        _detail.Text = message + "\nVotre version actuelle continue de fonctionner.";
        _pourcentage.IsVisible = false;
        _jauge.IsVisible = false;
        _jauge.IsIndeterminate = false;
        _etapes.IsVisible = false;
        AfficherBoutons(Ui.Button("Réessayer", Start, true), Ui.Button("Fermer", Fermer));
    }

    void Fermer()
    {
        Closed?.Invoke();
    }

    void AfficherEtapes(EtapeMiseAJour enCours)
    {
        _etapes.IsVisible = true;
        _etapes.Children.Clear();

        foreach (var (etape, nom) in Etapes)
        {
            IBrush couleur = Ui.Mut;
            var texte = nom;

            if (etape < enCours)
            {
                couleur = Ui.Ok;
                texte = "✓ " + nom;
            }
            else if (etape == enCours)
            {
                couleur = Ui.Ink;
            }

            _etapes.Children.Add(Ui.Text(texte, 15, couleur, etape == enCours));
        }
    }

    void AfficherBoutons(params Button[] boutons)
    {
        _boutons.Children.Clear();

        if (boutons.Length > 0)
        {
            boutons[0].AttachedToVisualTree += DonnerFocus;
        }

        foreach (var bouton in boutons)
        {
            _boutons.Children.Add(bouton);
        }
    }

    static void DonnerFocus(object? bouton, EventArgs evenement)
    {
        (bouton as Button)?.Focus();
    }
}
