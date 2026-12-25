using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;
using static RaxoShare.Setup.Interface.Elements;

namespace RaxoShare.Setup;

/// <summary>Étapes « Nom de domaine » et « Sécurité ».</summary>
sealed partial class FenetreAssistant
{
    string? _publique;
    string? _problemePublique;

    // ---------- nom de domaine ----------
    bool DomainePret() =>
        !_choix.UseDomain
        || (
            _choix.CleanDomain is not null
            && FournisseurDns.Info(_choix.Provider) is { } fournisseur
            && fournisseur.Keys.All(cle => _choix.HasKey(cle.Id))
        );

    /// <summary>Carte à choisir, comme un gros bouton radio.</summary>
    Button BoutonDeChoix(string icone, string titre, string texte, bool actif, Action choisir)
    {
        var repere = new Border
        {
            Width = 46,
            Height = 46,
            CornerRadius = new(16),
            Background = actif ? Accent : Hex("#33000000"),
            Child = Repere(icone, 21, actif ? Sombre : Soleil),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new(0, 0, 15, 0),
        };

        DockPanel.SetDock(repere, Dock.Left);

        var bouton = new Button
        {
            Content = new DockPanel
            {
                Children = { repere, Colonne(2, Texte(titre, 17, null, true), Texte(texte, 14, Attenue)) },
            },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Top,
            Padding = new(18, 16),
            CornerRadius = new(22),
            BorderThickness = new(2),
            BorderBrush = actif ? Accent : Brushes.Transparent,
        };

        AutomationProperties.SetName(bouton, titre);
        AutomationProperties.SetItemStatus(bouton, actif ? "choisi" : "");
        bouton.Click += (_, _) => choisir();
        return bouton;
    }

    Control EtapeDomaine()
    {
        var details = Colonne(18);
        var choix = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 16 };

        void Choisir(bool actif)
        {
            _choix.UseDomain = actif;
            Dessiner();
            Actualiser();
        }

        void Dessiner()
        {
            choix.Children.Clear();

            var local = BoutonDeChoix(
                "M4 11.2 12 4l8 7.2V19a1.6 1.6 0 0 1-1.6 1.6H5.6A1.6 1.6 0 0 1 4 19z",
                "Réseau local seulement",
                "Le plus simple et le plus sûr. Rien n'est visible depuis internet.",
                !_choix.UseDomain,
                () => Choisir(false)
            );

            var web = BoutonDeChoix(
                "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM3.4 12h17.2M12 3.2c5 5 5 12.6 0 17.6M12 3.2c-5 5-5 12.6 0 17.6",
                "Nom de domaine",
                "Vos machines joignent le serveur de partout, par internet.",
                _choix.UseDomain,
                () => Choisir(true)
            );

            Grid.SetColumn(web, 1);
            choix.Children.AddRange([local, web]);
            details.Children.Clear();

            if (_choix.UseDomain)
            {
                DetailsDuDomaine(details, Dessiner);
            }
        }

        Dessiner();

        return Page(
            "Accès au serveur",
            "D'où voulez-vous joindre vos jeux ? Vous pourrez changer plus tard.",
            choix,
            details
        );
    }

    void DetailsDuDomaine(StackPanel boite, Action redessiner)
    {
        var (ligne, afficher) = Verifier();

        void Update()
        {
            string? probleme;

            if (_choix.CleanDomain is null)
            {
                if (_choix.Domain == "")
                {
                    probleme = "Par exemple : jeux.mondomaine.fr";
                }
                else
                {
                    probleme = "Ce nom est incorrect. Exemple : jeux.mondomaine.fr";
                }
            }
            else
            {
                probleme = null;
            }

            afficher(probleme, $"Adresse du serveur : {_choix.CleanDomain}:{_choix.Port}");

            Actualiser();
        }

        var nom = Saisie("Nom de domaine", _choix.Domain, valeur =>
        {
            _choix.Domain = valeur;
            Update();
        });

        Update();
        boite.Children.Add(Colonne(8, Texte("Nom de domaine", 15, Attenue, true), nom, ligne));

        var pastilles = new WrapPanel { ItemSpacing = 9, LineSpacing = 9 };

        foreach (var fournisseur in FournisseurDns.All)
        {
            var actif = fournisseur.Id == _choix.Provider;

            var bouton = new Button
            {
                Content = fournisseur.Name,
                MinHeight = 42,
                Padding = new(18, 4),
                FontSize = 15,
                CornerRadius = new(21),
            };

            if (actif)
            {
                bouton.Background = Encre;
                bouton.Foreground = Hex("#35202d");
            }

            AutomationProperties.SetItemStatus(bouton, actif ? "choisi" : "");

            bouton.Click += (_, _) =>
            {
                _choix.Provider = fournisseur.Id;
                redessiner();
                Actualiser();
                AfficherCles(boite);
            };

            pastilles.Children.Add(bouton);
        }

        boite.Children.Add(Colonne(9, Texte("Où ce nom est-il géré ?", 15, Attenue, true), pastilles));

        if (FournisseurDns.Info(_choix.Provider) is not { } infos)
        {
            return;
        }

        var carte = Colonne(14, Texte(infos.Help, 15));

        if (infos.KeyPage != "")
        {
            var ouvrir = new Button
            {
                Content = "Ouvrir la page des clés",
                MinHeight = 42,
                Padding = new(18, 4),
                FontSize = 15,
                CornerRadius = new(21),
            };

            ouvrir.Click += (_, _) => Parcourir(infos.KeyPage);
            carte.Children.Add(ouvrir);
        }

        var cles = new Grid
        {
            ColumnDefinitions = new(infos.Keys.Length > 1 ? "*,*" : "*"),
            RowDefinitions = new("Auto,Auto"),
            ColumnSpacing = 14,
            RowSpacing = 12,
        };

        foreach (var (cle, i) in infos.Keys.Select((cleCourante, i) => (k: cleCourante, i)))
        {
            var saisie = Saisie(
                cle.Label,
                _choix.Keys.GetValueOrDefault(cle.Id, ""),
                valeur =>
                {
                    _choix.Keys[cle.Id] = valeur.Trim();
                    Actualiser();
                },
                true
            );

            if (_choix.SavedKeys.Contains(cle.Id))
            {
                saisie.PlaceholderText = "Déjà enregistrée";
            }

            var controle = Champ(cle.Label, saisie);
            Grid.SetColumn(controle, i % 2);
            Grid.SetRow(controle, i / 2);
            cles.Children.Add(controle);
        }

        if (infos.Keys.Length > 0)
        {
            carte.Children.Add(cles);
        }

        var adresse = Texte("", 14, Attenue);

        void AfficherAdresse()
        {
            if (_publique is null)
            {
                adresse.Text = _problemePublique ?? "Recherche de l'adresse publique…";
                return;
            }

            adresse.Text =
                $"Adresse publique vue d'internet : {_publique}. Si un VPN est actif sur ce PC, c'est la sienne "
                + "et non celle de votre box : coupez-le avant d'installer.";
        }

        AfficherAdresse();

        if (_publique is null)
        {
            Rechercher();
        }

        async void Rechercher()
        {
            try
            {
                _publique = (await FournisseurDns.PublicAddressAsync()).ToString();
            }
            catch (DomaineException erreur)
            {
                _problemePublique = erreur.Message;
            }

            AfficherAdresse();
        }

        carte.Children.Add(adresse);
        boite.Children.Add(Carte(carte));
    }

    /// <summary>Les clés à remplir sont en bas de page : on y descend dès que le fournisseur est choisi.</summary>
    static void AfficherCles(StackPanel boite) =>
        Avalonia.Threading.Dispatcher.UIThread.Post(
            () => boite.Children[^1].BringIntoView(),
            Avalonia.Threading.DispatcherPriority.Background
        );

    /// <summary>
    /// Essaie les clés avant de passer à la suite : une erreur se corrige mieux ici qu'après l'installation.
    /// </summary>
    async Task<string?> VerifierDomaineAsync()
    {
        if (!_choix.UseDomain)
        {
            return null;
        }

        try
        {
            using var fournisseurDns = FournisseurDns.Open(_choix.Provider, _choix.AllKeys());

            if (fournisseurDns is not null)
            {
                await fournisseurDns.CheckAsync(_choix.CleanDomain!);
            }

            return null;
        }
        catch (DomaineException erreur)
        {
            return erreur.Message;
        }
    }

    // ---------- sécurité ----------
    bool SecuritePrete() =>
        (
            !_choix.UseDomain
            || !_choix.Certificate
            || _choix.Terms
        )
        && (
            !_choix.EncryptBackups
            || _choix.BackupKeySaved && _choix.BackupPassword == ""
            || (
                _choix.BackupPassword.Length >= FichierChiffre.MinPassword
                && _choix.BackupPassword == _choix.BackupConfirm
            )
        );

    Control EtapeSecurite()
    {
        var corps = Colonne(16);

        Control Option(string titre, string texte, bool valeur, Action<bool> definir, params Control?[] suite) =>
            Carte(Colonne(9, [Interrupteur(titre, valeur, definir), Texte(texte, 14, Attenue), .. suite]));

        void Dessiner()
        {
            corps.Children.Clear();

            if (_choix.UseDomain)
            {
                Control? conditions = null;

                if (_choix.Certificate)
                {
                    var boite = new CheckBox
                    {
                        CornerRadius = new(7),
                        IsChecked = _choix.Terms,
                        Content = Texte("J'accepte les conditions de Let's Encrypt", 15, null, true),
                    };

                    AutomationProperties.SetName(boite, "J'accepte les conditions de Let's Encrypt");

                    boite.IsCheckedChanged += (_, _) =>
                    {
                        _choix.Terms = boite.IsChecked == true;
                        Actualiser();
                    };

                    var boutonLire = new Button
                    {
                        Content = "Les lire",
                        MinHeight = 36,
                        Padding = new(16, 2),
                        FontSize = 14,
                        CornerRadius = new(18),
                        HorizontalAlignment = HorizontalAlignment.Right,
                    };

                    boutonLire.Click += (_, _) => Parcourir("https://letsencrypt.org/repository/");
                    DockPanel.SetDock(boutonLire, Dock.Right);
                    conditions = new DockPanel { Children = { boutonLire, boite } };
                }

                string noteCertificat;

                if (_choix.Provider == FournisseurDns.Other)
                {
                    noteCertificat =
                        "Gratuit, demandé à Let's Encrypt et renouvelé tout seul. Le port 80 de votre box doit aussi mener à ce PC. Le nom de domaine figurera dans un registre public.";
                }
                else
                {
                    noteCertificat =
                        "Gratuit, demandé à Let's Encrypt et renouvelé tout seul : plus d'avertissement ni d'empreinte à vérifier. Le nom de domaine figurera dans un registre public.";
                }

                corps.Children.Add(
                    Option(
                        "Certificat HTTPS reconnu",
                        noteCertificat,
                        _choix.Certificate,
                        valeur =>
                        {
                            _choix.Certificate = valeur;
                            Dessiner();
                        },
                        conditions
                    )
                );

                corps.Children.Add(
                    Carte(
                        Colonne(
                            10,
                            Interrupteur("Backoffice sur le réseau local seulement", _choix.AdminLocal, valeur =>
                                _choix.AdminLocal = valeur
                            ),
                            Interrupteur("Invités sur le réseau local seulement", _choix.GuestsLocal, valeur =>
                                _choix.GuestsLocal = valeur
                            ),
                            Texte(
                                "Conseillé : depuis internet, il faut alors un compte, et l'administration est fermée.",
                                14,
                                Attenue
                            )
                        )
                    )
                );

                if (_choix.Certificate)
                {
                    corps.Children.Add(
                        Option(
                            "Imposer HTTPS aux navigateurs (HSTS)",
                            "Un navigateur déjà venu refusera ensuite toute connexion à ce nom sans certificat valable.",
                            _choix.Hsts,
                            valeur => _choix.Hsts = valeur
                        )
                    );
                }
            }

            var motDePasse = _choix.EncryptBackups ? MotsDePasse() : null;

            corps.Children.Add(
                Option(
                    "Chiffrer les sauvegardes",
                    "En AES-256, avec un mot de passe à part. Sans lui, personne ne pourra les ouvrir, vous compris. La copie de la bibliothèque n'est pas chiffrée.",
                    _choix.EncryptBackups,
                    valeur =>
                    {
                        _choix.EncryptBackups = valeur;
                        Dessiner();
                    },
                    motDePasse
                )
            );

            corps.Children.Add(
                Option(
                    "Accepter les appareils sous Windows 10",
                    "Ajoute TLS 1.2. À laisser éteint si tous vos PC sont sous Windows 11 : TLS 1.3 cache aussi le certificat du serveur.",
                    _choix.Tls12,
                    valeur => _choix.Tls12 = valeur
                )
            );
        }

        Control MotsDePasse()
        {
            var un = Champ(
                "Mot de passe des sauvegardes",
                Saisie(
                    "Mot de passe des sauvegardes",
                    _choix.BackupPassword,
                    valeur =>
                    {
                        _choix.BackupPassword = valeur;
                        Actualiser();
                    },
                    true
                )
            );

            var deux = Champ(
                "Confirmez",
                Saisie(
                    "Confirmez le mot de passe des sauvegardes",
                    _choix.BackupConfirm,
                    valeur =>
                    {
                        _choix.BackupConfirm = valeur;
                        Actualiser();
                    },
                    true
                )
            );

            Grid.SetColumn(deux, 1);

            string consigne;

            if (_choix.BackupKeySaved)
            {
                consigne = "Laissez vide pour garder le mot de passe actuel.";
            }
            else
            {
                consigne = "10 caractères au moins. Gardez-le ailleurs que sur ce PC.";
            }

            return Colonne(
                8,
                new Grid
                {
                    ColumnDefinitions = new("*,*"),
                    ColumnSpacing = 14,
                    Children = { un, deux },
                },
                Texte(consigne, 14, Attenue)
            );
        }

        Dessiner();

        return Page(
            "Sécurité et chiffrement",
            "Tous les échanges, téléchargements compris, sont déjà chiffrés en TLS 1.3. Ces réglages vont plus loin.",
            corps
        );
    }

    // ---------- fin ----------
    /// <summary>
    /// L'installateur a les droits d'administrateur : l'explorateur ouvre le navigateur avec ceux de l'utilisateur.
    /// </summary>
    static void Parcourir(string adresse) =>
        Process
            .Start(
                new ProcessStartInfo(
                    System.IO.Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                        "explorer.exe"
                    ),
                    $"\"{adresse}\""
                )
                {
                    UseShellExecute = false,
                }
            )
            ?.Dispose();

    static List<string> AdressesLocales() =>
        [
            .. NetworkInterface
                .GetAllNetworkInterfaces()
                .Where(carte => carte.OperationalStatus == OperationalStatus.Up)
                .Select(carte => carte.GetIPProperties())
                .Where(proprietes =>
                    proprietes.GatewayAddresses.Any(passerelle =>
                        passerelle.Address.AddressFamily == AddressFamily.InterNetwork
                    )
                )
                .SelectMany(proprietes => proprietes.UnicastAddresses)
                .Where(adresse => adresse.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(adresse => adresse.Address.ToString())
                .Distinct(),
        ];

    /// <summary>Ce qui reste à faire sur la box : l'installateur ne peut pas la régler.</summary>
    Control? RouterCard()
    {
        if (!_choix.UseDomain)
        {
            return null;
        }

        var adressePc = AdressesLocales().FirstOrDefault(adresse => adresse.StartsWith("192.168."))
            ?? AdressesLocales().FirstOrDefault()
            ?? "ce PC";

        string ports;

        if (_choix.Provider == FournisseurDns.Other && _choix.Certificate)
        {
            ports = $"les ports TCP {_choix.Port} et 80";
        }
        else
        {
            ports = $"le port TCP {_choix.Port}";
        }

        return new Border
        {
            Padding = new(24, 20),
            CornerRadius = new(22),
            Background = Hex("#33FFC861"),
            Child = Colonne(
                6,
                Texte("Il reste une chose à faire sur votre box", 17, null, true),
                Texte(
                    $"Dans sa page de réglages (rubrique « redirection de ports » ou « NAT »), redirigez {ports} vers {adressePc}. Gardez cette adresse fixe pour ce PC (« bail DHCP statique »).",
                    15
                )
            ),
        };
    }
}
