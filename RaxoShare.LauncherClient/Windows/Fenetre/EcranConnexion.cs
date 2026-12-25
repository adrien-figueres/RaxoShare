using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.LauncherClient;

/// <summary>Écran d'ouverture de session : serveur, puis compte ou invité.</summary>
sealed class EcranConnexion : UserControl
{
    readonly FenetrePrincipale _fenetre;
    readonly StackPanel _boite = new() { Width = 420, Spacing = 16 };
    readonly TextBlock _erreur = Ui.Text("", 15, Ui.Bad, true);
    ReglagesLauncher _reglages;
    InfosServeur? _infos;

    public EcranConnexion(FenetrePrincipale fenetre, ReglagesLauncher? connus, string? message)
    {
        _fenetre = fenetre;
        _reglages = connus ?? new("", null, "", DossierParDefaut());
        Ambiance.Rest();

        var carte = new Border
        {
            Child = _boite,
            Background = Ui.Solid,
            CornerRadius = Ui.R(36),
            Padding = new(44),
            Margin = new(0, 40),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            BoxShadow = BoxShadows.Parse("0 40 90 0 #59000000"),
        };

        Content = new Panel
        {
            Children =
            {
                new FondEcran(),
                Decor(),
                new ScrollViewer { Content = carte },
            },
        };

        if (_reglages.Server == "")
        {
            DemanderServeur();
        }
        else
        {
            Connecter();
        }

        if (message is not null)
        {
            _erreur.Text = message;
        }
    }

    /// <summary>Boîtes de décor qui flottent autour de la carte.</summary>
    static Panel Decor()
    {
        static Control Situer(
            int motif,
            double lacet,
            double inclinaison,
            HorizontalAlignment horizontal,
            VerticalAlignment vertical,
            Avalonia.Thickness marge
        )
        {
            var boite = new Boite3D(null, null, 1.55, motif: motif)
            {
                Floating = true,
                HorizontalAlignment = horizontal,
                VerticalAlignment = vertical,
                Margin = marge,
                RenderTransform = new RotateTransform(inclinaison),
            };

            boite.Turn(lacet, true);
            return boite;
        }

        return new Panel
        {
            IsHitTestVisible = false,
            Children =
            {
                Situer(1, 34, -9, HorizontalAlignment.Left, VerticalAlignment.Top, new(90, 90, 0, 0)),
                Situer(2, -36, 8, HorizontalAlignment.Right, VerticalAlignment.Top, new(0, 60, 100, 0)),
                Situer(3, 28, 7, HorizontalAlignment.Left, VerticalAlignment.Bottom, new(170, 0, 0, 50)),
                Situer(4, -26, -7, HorizontalAlignment.Right, VerticalAlignment.Bottom, new(0, 0, 190, 70)),
            },
        };
    }

    /// <summary>Le disque fixe avec le plus d'espace libre, car les jeux sont volumineux.</summary>
    static string DossierParDefaut() =>
        Path.Combine(
            DriveInfo
                .GetDrives()
                .Where(disque => disque is { DriveType: DriveType.Fixed, IsReady: true })
                .MaxBy(disque => disque.AvailableFreeSpace)
                ?.Name
                ?? @"C:\",
            "RaxoShare Jeux"
        );

    static TextBox Saisie(string nom, string texte = "", bool secret = false, string? indication = null) =>
        new()
        {
            Name = nom,
            Text = texte,
            MinHeight = 52,
            VerticalContentAlignment = VerticalAlignment.Center,
            PasswordChar = secret ? '•' : default,
            PlaceholderText = indication,
        };

    static Control Champ(string libelle, TextBox saisie)
    {
        Avalonia.Automation.AutomationProperties.SetName(saisie, libelle);
        return Ui.Column(8, Ui.Text(libelle, 15, Ui.Mut, true), saisie);
    }

    static Button BoutonLarge(string texte, Action auClic, bool principal = false)
    {
        var bouton = Ui.Button(texte, auClic, principal);
        bouton.HorizontalAlignment = HorizontalAlignment.Stretch;
        bouton.HorizontalContentAlignment = HorizontalAlignment.Center;
        bouton.MinHeight = 54;
        return bouton;
    }

    void Afficher(string titre, params Control?[] elements)
    {
        _erreur.Text = "";
        _boite.Children.Clear();
        _boite.IsEnabled = true;
        _boite.Children.Add(Ui.Title(titre, 40));

        foreach (var element in elements)
        {
            if (element is not null)
            {
                _boite.Children.Add(element);
            }
        }

        _boite.Children.Add(_erreur);
    }

    async void Executer(Func<Task> action)
    {
        _erreur.Text = "";
        _boite.IsEnabled = false;

        try
        {
            await action();
        }
        catch (Exception erreur)
        {
            _erreur.Text = Bureau.Explain(erreur);
        }

        _boite.IsEnabled = true;
    }

    // ---------- 1. serveur ----------
    void DemanderServeur()
    {
        var adresse = Saisie("Server", _reglages.Server, indication: "192.168.1.14");
        var dossier = Saisie("Folder", _reglages.Folder);

        var parcourir = Ui.Button("Parcourir", async () =>
        {
            var choisis = await TopLevel
                .GetTopLevel(this)!
                .StorageProvider.OpenFolderPickerAsync(new() { Title = "Dossier principal de RaxoShare" });

            if (choisis.Count > 0 && choisis[0].TryGetLocalPath() is { } chemin)
            {
                dossier.Text = chemin;
            }
        });

        var valider = BoutonLarge(
            "Continuer",
            () =>
                Executer(async () =>
                {
                    var adresseCourante = ConnexionServeur.ParseAddress(adresse.Text ?? "");
                    var dossierCourant = RepertoiresLocaux.PrepareRoot(dossier.Text ?? "");
                    // Rien de confidentiel n'est envoyé avant que le serveur soit reconnu.
                    var empreinte = await ConnexionServeur.ProbeAsync(adresseCourante);

                    _reglages = _reglages with
                    {
                        Server = adresseCourante.AbsoluteUri,
                        Fingerprint = empreinte,
                        Folder = dossierCourant,
                    };

                    if (empreinte is null)
                    {
                        await ServeurConnu();
                    }
                    else
                    {
                        DemanderConfiance(empreinte);
                    }
                }),
            true
        );

        valider.IsDefault = true;

        Afficher(
            "Bienvenue",
            Ui.Text("Entrez l'adresse du PC qui héberge RaxoShare.", 15, Ui.Mut),
            Champ("Adresse du serveur", adresse),
            Champ("Dossier principal sur ce PC", dossier),
            Ui.Row(0, parcourir),
            Ui.Text(
                "Jeux, émulateurs, images, vidéos… pourront chacun avoir leur propre répertoire, dans les réglages.",
                14,
                Ui.Mut
            ),
            valider
        );
    }

    void DemanderConfiance(string empreinte) =>
        Afficher(
            "Vérifiez le serveur",
            Ui.Text(
                "Cette empreinte doit être identique à celle affichée sur le PC serveur : menu Démarrer, « Serveur RaxoShare », ou journaux du conteneur avec Docker. Si elle diffère, ne continuez pas.",
                15
            ),
            Ui.Card(
                new SelectableTextBlock
                {
                    Text = empreinte,
                    FontFamily = new("Consolas"),
                    FontSize = 14,
                    Foreground = Ui.Ink,
                    TextWrapping = TextWrapping.Wrap,
                }
            ),
            BoutonLarge("L'empreinte correspond", () => Executer(ServeurConnu), true),
            BoutonLarge("Retour", DemanderServeur)
        );

    ConnexionServeur Ouvrir() => new(new Uri(_reglages.Server), _reglages.Fingerprint, null);

    async Task ServeurConnu()
    {
        using (var serveur = Ouvrir())
        {
            _infos = await serveur.InfoAsync();
        }

        _reglages.Save(Program.SettingsFile);
        Choisir();
    }

    void Connecter()
    {
        Afficher("Connexion au serveur…");

        Executer(async () =>
        {
            try
            {
                await ServeurConnu();
            }
            catch (Exception erreur)
            {
                Afficher(
                    "Serveur injoignable",
                    Ui.Text(Bureau.Explain(erreur), 15, Ui.Mut),
                    BoutonLarge("Réessayer", Connecter, true),
                    BoutonLarge("Changer de serveur", DemanderServeur)
                );
            }
        });
    }

    // ---------- 2. utilisateur ----------
    void Choisir()
    {
        if (_infos!.NeedsSetup)
        {
            Afficher(
                "Presque prêt",
                Ui.Text(
                    $"Ouvrez {_reglages.Server} dans un navigateur, rubrique « Administration », pour créer le compte administrateur, puis revenez ici.",
                    15
                ),
                BoutonLarge("Réessayer", Connecter, true)
            );

            return;
        }

        Control? boutonInvite;

        if (_infos.AllowGuests)
        {
            boutonInvite = BoutonLarge("Continuer en invité", () =>
                Executer(() => Entrer(serveur => serveur.GuestAsync(Environment.MachineName)))
            );
        }
        else
        {
            boutonInvite = null;
        }

        Control? noteInvite;

        if (_infos.AllowGuests)
        {
            noteInvite = Ui.Text(
                "Un invité parcourt le Store et lance les jeux de ce PC. Ses heures et ses succès ne sont pas gardés.",
                14,
                Ui.Mut
            );
        }
        else
        {
            noteInvite = null;
        }

        Afficher(
            "Qui joue ?",
            BoutonLarge("Se connecter", DemanderConnexion, true),
            BoutonLarge("Créer un compte", DemanderInscription),
            boutonInvite,
            noteInvite,
            BoutonLarge("Changer de serveur", DemanderServeur),
            new EtatServeur(NomDuServeur(), InterrogerServeurAsync)
        );
    }

    /// <summary>Nom choisi dans le backoffice, ou adresse du serveur s'il n'en a pas.</summary>
    string NomDuServeur()
    {
        if (string.IsNullOrWhiteSpace(_infos!.Name))
        {
            return new Uri(_reglages.Server).Host;
        }

        return _infos.Name;
    }

    async Task InterrogerServeurAsync(CancellationToken annulation)
    {
        using var serveur = Ouvrir();
        await serveur.InfoAsync(annulation);
    }

    async Task Entrer(Func<ConnexionServeur, Task<ReponseConnexion>> ouvrir)
    {
        using var serveur = Ouvrir();
        var connexion = await ouvrir(serveur);
        _reglages = _reglages with { Token = connexion.Token! };
        _reglages.Save(Program.SettingsFile);
        _fenetre.StartSession(_reglages);
    }

    static string Exiger(TextBox saisie, string message) =>
        saisie.Text?.Trim() is { Length: > 0 } valeur ? valeur : throw new ArgumentException(message);

    void DemanderConnexion()
    {
        TextBox utilisateur = Saisie("User");
        TextBox motDePasse = Saisie("Password", secret: true);

        var valider = BoutonLarge(
            "Se connecter",
            () =>
                Executer(() =>
                {
                    var nom = Exiger(utilisateur, "Entrez votre identifiant.");
                    return Entrer(serveur => serveur.LoginAsync(nom, motDePasse.Text ?? "", Environment.MachineName));
                }),
            true
        );

        valider.IsDefault = true;

        Afficher(
            "Se connecter",
            Champ("Identifiant", utilisateur),
            Champ("Mot de passe", motDePasse),
            valider,
            BoutonLarge("Retour", Choisir)
        );

        utilisateur.AttachedToVisualTree += (_, _) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(
                () => utilisateur.Focus(),
                Avalonia.Threading.DispatcherPriority.Background
            );
    }

    void DemanderInscription()
    {
        TextBox invite = Saisie("Invite");
        TextBox nom = Saisie("DisplayName");
        TextBox utilisateur = Saisie("User");
        TextBox motDePasse = Saisie("Password", secret: true);

        var valider = BoutonLarge(
            "Créer mon compte",
            () =>
                Executer(() =>
                {
                    var demande = new DemandeInscription(
                        Exiger(invite, "Entrez le code d'invitation."),
                        Exiger(utilisateur, "Choisissez un identifiant."),
                        nom.Text ?? "",
                        motDePasse.Text ?? "",
                        Environment.MachineName
                    );

                    return Entrer(serveur => serveur.RegisterAsync(demande));
                }),
            true
        );

        valider.IsDefault = true;

        Afficher(
            "Créer un compte",
            Ui.Text("Demandez le code d'invitation à un fondateur ou à un administrateur du serveur.", 15, Ui.Mut),
            Champ("Code d'invitation", invite),
            Champ("Nom affiché", nom),
            Champ("Identifiant", utilisateur),
            Champ("Mot de passe (10 caractères au moins)", motDePasse),
            valider,
            BoutonLarge("Retour", Choisir)
        );
    }
}
