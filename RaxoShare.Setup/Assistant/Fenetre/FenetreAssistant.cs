using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using RaxoShare.Commun;
using RaxoShare.Network.Client;
using RaxoShare.Setup.Interface;
using static RaxoShare.Setup.Interface.Elements;

namespace RaxoShare.Setup;

/// <summary>Installateur du serveur.</summary>
sealed partial class FenetreAssistant : FenetreParcours
{
    readonly ChoixInstallation _choix;
    readonly Installateur _installateur;

    protected override string LibelleInstaller
    {
        get
        {
            if (_choix.Installed)
            {
                return "Mettre à jour";
            }

            return "Installer";
        }
    }

    protected override string LibelleFin => "Ouvrir le backoffice";

    public FenetreAssistant(ChoixInstallation choix)
        : base("Installation du serveur RaxoShare", "Installation du serveur")
    {
        _choix = choix;
        _installateur = new(choix);

        List<EtapeParcours> etapes =
        [
            new("Bienvenue", "Avant de commencer", Accueil, () => Installateur.WindowsProblem is null),
        ];

        if (!_choix.Installed)
        {
            etapes.Add(
                new("Bibliothèque", "Vos jeux et émulateurs", Bibliotheque, () =>
                    Installateur.LaunchBoxProblem(_choix.LaunchBox) is null
                    && Installateur.EmulatorsProblem(_choix.Emulators) is null
                )
            );

            etapes.Add(
                new("Sauvegardes", "Protéger vos données", Backup, () => Installateur.BackupsProblem(_choix) is null)
            );
        }

        etapes.Add(
            new("Réseau", "Le port du serveur", Reseau, () =>
                _choix.Port is > 0 and < 65536 && Installateur.PortFree(_choix.Port)
            )
        );

        etapes.Add(new("Accès", "Réseau local ou domaine", EtapeDomaine, DomainePret, VerifierDomaineAsync));
        etapes.Add(new("Sécurité", "Certificat et chiffrement", EtapeSecurite, SecuritePrete));

        if (!_choix.HasAdmin)
        {
            etapes.Add(new("Administrateur", "Votre compte, obligatoire", Administration, AdministrateurPret));
        }

        etapes.Add(new(NomInstallation, "Vérifier et installer", Resume, () => true));
        etapes.Add(new("Terminé", "Ouvrir le backoffice", PageTerminee, () => true));

        Demarrer(etapes);
    }

    Control ChampDossier(string libelle, string valeur, Action<string> definir, Func<string?> probleme, string correct)
    {
        var (ligne, afficher) = Verifier();

        void Update()
        {
            afficher(probleme(), correct);
            Actualiser();
        }

        var saisie = Saisie(libelle, valeur, valeurCourante =>
        {
            definir(valeurCourante.Trim().Trim('"'));
            Update();
        });

        var parcourir = new Button { Content = "Parcourir", Margin = new(12, 0, 0, 0) };
        AutomationProperties.SetName(parcourir, "Parcourir : " + libelle);

        parcourir.Click += async (_, _) =>
        {
            var choisis = await StorageProvider.OpenFolderPickerAsync(new() { Title = libelle });

            if (choisis.Count > 0 && choisis[0].TryGetLocalPath() is { } chemin)
            {
                saisie.Text = chemin;
            }
        };

        DockPanel.SetDock(parcourir, Dock.Right);
        Update();
        return Colonne(8, Texte(libelle, 15, Attenue, true), new DockPanel { Children = { parcourir, saisie } }, ligne);
    }

    // ---------- étapes ----------
    Control Accueil()
    {
        if (Installateur.WindowsProblem is { } probleme)
        {
            return Page("Ce PC ne convient pas", probleme);
        }

        if (_choix.Installed)
        {
            return Page(
                "Mettre à jour le serveur",
                "Un serveur RaxoShare est déjà installé sur ce PC. Vos comptes, vos réglages et vos sauvegardes sont conservés.",
                Carte(
                    Texte(
                        "Le serveur s'arrête quelques instants pendant la mise à jour. Les téléchargements en cours reprendront ensuite d'eux-mêmes.",
                        16
                    )
                )
            );
        }

        return Page(
            "Installons votre serveur",
            "Quelques réponses suffisent. Vous pourrez tout changer ensuite dans le backoffice.",
            Carte(
                Colonne(
                    22,
                    RangeeIcone(
                        "M4 4.6h16v6H4zM4 13.4h16v6H4zM7.4 7.6h.1M7.4 16.4h.1",
                        "Un service Windows",
                        "Il démarre avec le PC, même sans session ouverte."
                    ),
                    RangeeIcone(
                        "M3.4 7.4A1.8 1.8 0 0 1 5.2 5.6h4.2l2 2.4h7.4a1.8 1.8 0 0 1 1.8 1.8v7.4a1.8 1.8 0 0 1-1.8 1.8H5.2a1.8 1.8 0 0 1-1.8-1.8z",
                        "Votre bibliothèque, sans la modifier",
                        "Les dossiers de LaunchBox et des émulateurs sont seulement lus."
                    ),
                    RangeeIcone(
                        "M12 2.8 19.6 5.6v5.6c0 4.8-3.2 8.2-7.6 10-4.4-1.8-7.6-5.2-7.6-10V5.6zM8.6 11.8l2.4 2.4 4.4-4.6",
                        "Un compte administrateur",
                        "C'est vous : il ouvre le backoffice et gère tout le serveur."
                    )
                )
            )
        );
    }

    Control Bibliotheque() =>
        Page(
            "Où sont vos jeux ?",
            "Le serveur lit ces deux dossiers pour proposer vos jeux aux autres machines.",
            ChampDossier(
                "Dossier de LaunchBox",
                _choix.LaunchBox,
                valeur => _choix.LaunchBox = valeur,
                () => Installateur.LaunchBoxProblem(_choix.LaunchBox),
                "Bibliothèque LaunchBox trouvée"
            ),
            ChampDossier(
                "Dossier des émulateurs et des jeux",
                _choix.Emulators,
                valeur => _choix.Emulators = valeur,
                () => Installateur.EmulatorsProblem(_choix.Emulators),
                "Dossier trouvé"
            ),
            Texte(
                "Images, vidéos, notices et captures : leurs emplacements se règlent ensuite dans le backoffice.",
                15,
                Attenue
            )
        );

    Control Backup() =>
        Page(
            "Vos sauvegardes",
            "Comptes, profils, forums, messages et captures sont copiés dans ce dossier. Un autre disque que celui du serveur est préférable.",
            ChampDossier(
                "Dossier des sauvegardes",
                _choix.Backups,
                valeur => _choix.Backups = valeur,
                () => Installateur.BackupsProblem(_choix),
                "Ce dossier convient. Il sera créé s'il n'existe pas."
            ),
            Carte(
                Colonne(
                    8,
                    Interrupteur("Sauvegarder tous les jours à 4 h", _choix.AutoBackup, valeur =>
                        _choix.AutoBackup = valeur
                    ),
                    Texte(
                        "Les sept dernières sauvegardes sont gardées. Le backoffice permet aussi de copier la bibliothèque.",
                        15,
                        Attenue
                    )
                )
            )
        );

    Control Reseau()
    {
        var (ligne, afficher) = Verifier();

        void Update()
        {
            string? probleme;

            if (_choix.Port is < 1 or > 65535)
            {
                probleme = "Entrez un nombre entre 1 et 65535.";
            }
            else if (Installateur.PortFree(_choix.Port))
            {
                probleme = null;
            }
            else
            {
                probleme = "Ce port est déjà utilisé par un autre programme.";
            }

            afficher(probleme, "Ce port est disponible");

            Actualiser();
        }

        var port = Saisie("Port", _choix.Port.ToString(), valeur =>
        {
            _choix.Port = int.TryParse(valeur, out var portCourant) ? portCourant : 0;
            Update();
        });

        port.Width = 150;
        port.MaxLength = 5;
        port.HorizontalAlignment = HorizontalAlignment.Left;
        Update();

        return Page(
            "Le réseau",
            "Vos appareils joindront ce PC par ce port. 8443 convient, sauf s'il est déjà pris.",
            Colonne(8, Champ("Port", port), ligne),
            Texte(
                "Le pare-feu de Windows est ouvert pour les réseaux privés seulement, jamais sur un Wi-Fi public.",
                15,
                Attenue
            )
        );
    }

    bool AdministrateurPret() =>
        _choix.User.Trim().Length is > 0 and <= 30
        && _choix.Password.Length >= 10
        && _choix.Password == _choix.Confirm;

    Control Administration()
    {
        var regles = new (Func<bool> Done, string Text)[]
        {
            (() => _choix.User.Trim().Length is > 0 and <= 30, "Un identifiant (30 caractères au plus)"),
            (() => _choix.Password.Length >= 10, "10 caractères au moins"),
            (
                () => _choix.Password != "" && _choix.Password == _choix.Confirm,
                "Les deux mots de passe sont identiques"
            ),
        };

        var liste = Colonne(9);

        void Update()
        {
            liste.Children.Clear();

            foreach (var regle in regles)
            {
                var correct = regle.Done();
                var texte = Texte(regle.Text, 15, correct ? Correct : Attenue, true);

                Control repere;

                if (correct)
                {
                    repere = Repere(Coche, 14, Correct);
                }
                else
                {
                    repere = new Ellipse
                    {
                        Width = 8,
                        Height = 8,
                        Margin = new(3, 0),
                        Fill = Hex("#66FFF6EE"),
                        VerticalAlignment = VerticalAlignment.Center,
                    };
                }

                liste.Children.Add(
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 11,
                        Children = { repere, texte },
                    }
                );
            }

            Actualiser();
        }

        var utilisateur = Saisie("Identifiant", _choix.User, valeur =>
        {
            _choix.User = valeur;
            Update();
        });

        Control motDePasse = Champ(
            "Mot de passe",
            Saisie(
                "Mot de passe",
                _choix.Password,
                valeur =>
                {
                    _choix.Password = valeur;
                    Update();
                },
                true
            )
        );

        Control confirmer = Champ(
            "Confirmez",
            Saisie(
                "Confirmez le mot de passe",
                _choix.Confirm,
                valeur =>
                {
                    _choix.Confirm = valeur;
                    Update();
                },
                true
            )
        );

        Grid.SetColumn(confirmer, 1);
        Update();

        // Après l'affichage : pendant la construction, le champ serait perdu pour les lecteurs d'écran.
        utilisateur.AttachedToVisualTree += (_, _) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(
                () => utilisateur.Focus(),
                Avalonia.Threading.DispatcherPriority.Background
            );

        return Page(
            "Votre compte administrateur",
            "Il ouvre le backoffice : emplacements, comptes, forums, sauvegardes. Il sert aussi à vous connecter au launcher.",
            Champ("Identifiant", utilisateur),
            new Grid
            {
                ColumnDefinitions = new("*,*"),
                ColumnSpacing = 18,
                Children = { motDePasse, confirmer },
            },
            liste
        );
    }

    Control Resume()
    {
        var rangees = Colonne(15);

        if (!_choix.Installed)
        {
            rangees.Children.AddRange([
                RangeeResume("LaunchBox", _choix.LaunchBox),
                RangeeResume("Émulateurs", _choix.Emulators),
                RangeeResume("Sauvegardes", _choix.Backups + (_choix.AutoBackup ? ", chaque nuit" : ", à la demande")),
            ]);
        }

        rangees.Children.Add(RangeeResume("Port", _choix.Port + (_choix.Tls12 ? ", Windows 10 accepté" : "")));

        string acces;

        if (_choix.UseDomain)
        {
            acces = $"{_choix.CleanDomain} ({FournisseurDns.Info(_choix.Provider)!.Name})";
        }
        else
        {
            acces = "Réseau local seulement";
        }

        rangees.Children.Add(RangeeResume("Accès", acces));

        if (_choix.UseDomain)
        {
            string certificat;

            if (_choix.Certificate)
            {
                certificat = "Let's Encrypt, renouvelé tout seul";
            }
            else
            {
                certificat = "Celui du serveur, à vérifier par empreinte";
            }

            rangees.Children.Add(RangeeResume("Certificat", certificat));
        }

        rangees.Children.Add(
            RangeeResume(
                "Chiffrement",
                "TLS 1.3" + (_choix.Tls12 ? " et 1.2" : "") + (_choix.EncryptBackups ? ", sauvegardes en AES-256" : "")
            )
        );

        rangees.Children.Add(
            RangeeResume("Administrateur", _choix.HasAdmin ? "Compte existant conservé" : _choix.User.Trim())
        );

        return Page(
            _choix.Installed ? "Prêt à mettre à jour" : "Tout est prêt",
            "Vérifiez vos choix. « Retour » permet de les corriger.",
            Carte(rangees)
        );
    }

    protected override async Task InstallerAsync()
    {
        string titre;
        string duree;

        if (_choix.Installed)
        {
            titre = "Mise à jour en cours";
        }
        else
        {
            titre = "Installation en cours";
        }

        if (_choix is { UseDomain: true, Certificate: true })
        {
            duree = "Cela prend deux à cinq minutes, le temps d'obtenir le certificat. Gardez cette fenêtre ouverte.";
        }
        else
        {
            duree = "Cela prend une ou deux minutes. Gardez cette fenêtre ouverte.";
        }

        await ExecuterAsync(titre, duree, _installateur.Stages, InstallerServeurAsync);
    }

    async Task InstallerServeurAsync(IProgress<int> progression)
    {
        await _installateur.RunAsync(progression);
        _choix.Password = "";
        _choix.Confirm = "";
        _choix.BackupPassword = "";
        _choix.BackupConfirm = "";
        _choix.Keys.Clear();
    }

    protected override string MessageErreur(Exception erreur)
    {
        if (erreur is ErreurServeurException)
        {
            return erreur.Message;
        }

        return base.MessageErreur(erreur);
    }

    string Adresse => $"https://localhost:{_choix.Port}/admin.html";

    protected override void Terminer()
    {
        Parcourir(Adresse);
        Close();
    }

    Control PageTerminee()
    {
        var noms = (_choix.UseDomain ? new[] { _choix.CleanDomain! } : [])
            .Concat(AdressesLocales())
            .Append(Environment.MachineName);

        var copie = new Button
        {
            Content = "Copier",
            VerticalAlignment = VerticalAlignment.Top,
            MinHeight = 40,
            Padding = new(18, 4),
            FontSize = 14,
        };

        copie.Click += async (_, _) =>
        {
            if (Clipboard is { } tableau)
            {
                await tableau.SetTextAsync(_installateur.Fingerprint);
                copie.Content = "Copié";
            }
        };

        DockPanel.SetDock(copie, Dock.Right);

        Control? avertissement;

        if (_installateur.Warning is { } mot)
        {
            avertissement = new Border
            {
                Padding = new(22, 18),
                CornerRadius = new(20),
                Background = Hex("#33FFC861"),
                Child = Texte(mot, 16),
            };
        }
        else
        {
            avertissement = null;
        }

        string titreEmpreinte;

        if (_choix.UseDomain)
        {
            titreEmpreinte = "Empreinte, à comparer si vous n'utilisez pas le nom de domaine";
        }
        else
        {
            titreEmpreinte = "Empreinte, à comparer lors de la première connexion";
        }

        return Page(
            "Votre serveur est prêt",
            "Le service tourne et démarrera avec Windows. Le raccourci « Serveur RaxoShare » du menu Démarrer redonne ces informations.",
            avertissement,
            RouterCard(),
            Carte(
                Colonne(
                    6,
                    Texte("Adresse à entrer dans le launcher", 15, Attenue, true),
                    new SelectableTextBlock
                    {
                        Text = string.Join(
                            "\n",
                            noms.Select(nom => _choix.Port == 8443 ? nom : $"{nom}:{_choix.Port}")
                        ),
                        FontSize = 20,
                        FontFamily = Titrage,
                        Foreground = Encre,
                    }
                )
            ),
            Carte(
                Colonne(
                    8,
                    new DockPanel { Children = { copie, Texte(titreEmpreinte, 15, Attenue, true) } },
                    new SelectableTextBlock
                    {
                        Text = _installateur.Fingerprint,
                        FontFamily = new("Consolas"),
                        FontSize = 14,
                        LineHeight = 21,
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = Encre,
                    }
                )
            ),
            Texte(
                "Le navigateur signalera un certificat inconnu : c'est celui que votre serveur vient de créer. Choisissez « Avancé » puis « Continuer ».",
                15,
                Attenue
            )
        );
    }
}
