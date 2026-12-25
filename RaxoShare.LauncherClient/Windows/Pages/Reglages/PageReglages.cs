using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.LauncherClient;

sealed class PageReglages(Bureau bureau) : Page(bureau)
{
    InfosAdministration? _admin;
    bool _demandes;
    public override string Section => "settings";

    protected override string Key() =>
        $"{S.Me?.Id}|{S.Me?.Role}|{S.UpdateAvailable}|{S.Info?.Version}|{_admin?.GetHashCode()}|{_machines}";

    List<InfosAppareil>? _appareils;
    string _machines = "";
    DateTime _suivant;

    readonly TextBox _ancien = Secret("Mot de passe actuel");
    readonly TextBox _nouveau = Secret("Nouveau mot de passe");

    static TextBox Secret(string nom)
    {
        var saisie = new TextBox
        {
            PasswordChar = '•',
            PlaceholderText = nom,
            MinHeight = 50,
            VerticalContentAlignment = VerticalAlignment.Center,
        };

        Avalonia.Automation.AutomationProperties.SetName(saisie, nom);
        return saisie;
    }

    static T Centrer<T>(T controle)
        where T : Control
    {
        controle.VerticalAlignment = VerticalAlignment.Center;
        return controle;
    }

    async void ChargerAppareils()
    {
        try
        {
            _appareils = await S.Server.DevicesAsync();

            _machines = string.Join(
                '|',
                _appareils.Select(appareil =>
                    $"{appareil.Id}{appareil.Name}{appareil.Online}{appareil.State?.Installed.Count}"
                )
            );

            Update();
        }
        catch (Exception)
        {
            // nouvel essai au prochain passage
        }
    }

    protected override void Tick()
    {
        if (S.Me is { Guest: false } && DateTime.UtcNow >= _suivant)
        {
            _suivant = DateTime.UtcNow.AddSeconds(20);
            ChargerAppareils();
        }

        if (_demandes || !Roles.AtLeast(S.Me?.Role, Roles.Admin))
        {
            return;
        }

        _demandes = true;

        Shell.Run(async () =>
        {
            _admin = await S.Server.AdminAsync();
            Update();
        });
    }

    protected override Control Build()
    {
        Ambiance.Rest();
        var corps = Ui.Column(26, Ui.Title("Réglages", 50));
        corps.MinWidth = 620;
        corps.MaxWidth = 860;
        corps.HorizontalAlignment = HorizontalAlignment.Left;
        var versionLauncher = VersionRaxo.Of(typeof(PageReglages).Assembly);
        var versionBackoffice = "inconnue, serveur injoignable";

        if (S.Info is not null)
        {
            versionBackoffice = S.Info.Version;
        }

        if (S.UpdateAvailable)
        {
            corps.Children.Add(
                Ui.Card(
                    Ui.Column(
                        18,
                        Ui.Title($"Launcher {S.Info!.LauncherVersion} est disponible"),
                        Ui.Text("Le launcher se ferme pendant l'installation.", 16, Ui.Mut),
                        Ui.Row(0, Ui.Button("Mettre à jour", Shell.InstallUpdate, true))
                    )
                )
            );
        }

        corps.Children.Add(
            Ui.Card(
                Ui.Column(
                    16,
                    Ui.Title("Affichage et son"),
                    Ui.Switch("Jouer la mélodie au démarrage", S.Settings.Sound, valeur =>
                        S.Save(S.Settings with { Sound = valeur })
                    ),
                    Ui.Switch("Sons de navigation", S.Settings.InterfaceSounds, valeur =>
                    {
                        S.Save(S.Settings with { InterfaceSounds = valeur });
                        SonsInterface.Enabled = valeur;
                    }),
                    Ui.Text("Chaque thème a les siens.", 13, Ui.Mut),
                    Ui.Switch("Plein écran", S.Settings.Fullscreen, valeur =>
                    {
                        S.Save(S.Settings with { Fullscreen = valeur });
                        Shell.Fullscreen(valeur);
                    }),
                    Ui.Text("F11 bascule aussi le plein écran.", 13, Ui.Mut),
                    Ui.Row(
                        18,
                        Ui.Button("Changer de thème", () => Shell.Go(new PageThemes(Shell))),
                        Centrer(Ui.Text($"Thème actuel : {ThemeLauncher.Current.Name}", 16, Ui.Mut))
                    )
                )
            )
        );

        corps.Children.Add(
            Ui.Card(
                Ui.Column(
                    16,
                    [
                        Ui.Title("Notifications"),
                        Ui.Text(
                            "Affichées par Windows, ou dans RaxoShare quand il est en plein écran.",
                            16,
                            Ui.Mut
                        ),
                        .. TypesNouveaute.All.Select(type =>
                            Ui.Switch(
                                type.Name,
                                S.Announces(type.Kind),
                                valeur => S.SetAnnounced(type.Kind, valeur)
                            )
                        ),
                    ]
                )
            )
        );

        corps.Children.Add(new CarteRepertoires(Shell));
        corps.Children.Add(new CarteEmulateurs(Shell));

        corps.Children.Add(
            Ui.Card(
                Ui.Column(
                    16,
                    Ui.Title("Ce PC"),
                    Ui.Text($"Connecté à {S.Settings.Server}", 16),
                    Ui.Text($"Version du launcher : {versionLauncher}", 16, Ui.Mut),
                    Ui.Text($"Version du backoffice : {versionBackoffice}", 16, Ui.Mut),
                    Ui.Switch("Installer les mises à jour automatiquement", S.Settings.AutoUpdate, valeur =>
                        S.Save(S.Settings with { AutoUpdate = valeur })
                    ),
                    Ui.Text("Seulement quand la fenêtre est fermée et qu'aucun jeu ne tourne.", 13, Ui.Mut)
                )
            )
        );

        corps.Children.Add(
            Ui.Card(
                Ui.Column(
                    16,
                    Ui.Title("Reçus du serveur"),
                    Ui.Text(
                        "Les fondateurs du serveur peuvent envoyer sur ce PC des logiciels déjà configurés, des fichiers et des réglages. Un logiciel reçu n'est jamais lancé sans vous.",
                        16,
                        Ui.Mut
                    ),
                    Ui.Switch("Recevoir sans me demander", S.Settings.AcceptDeployments, valeur =>
                        S.Save(S.Settings with { AcceptDeployments = valeur })
                    ),
                    Ui.Row(0, Ui.Button("Voir ce que j'ai reçu", () => Shell.Go(new PageEnvois(Shell))))
                )
            )
        );

        corps.Children.Add(
            Ui.Card(
                Ui.Column(
                    16,
                    Ui.Title("Mes comptes de jeux"),
                    Ui.Text("Vos jeux Steam, GOG et Epic Games dans votre bibliothèque, sur ce PC.", 16, Ui.Mut),
                    Ui.Row(0, Ui.Button("Gérer mes comptes de jeux", () => Shell.Go(new PageComptesJeux(Shell))))
                )
            )
        );

        corps.Children.Add(
            Ui.Card(
                Ui.Column(
                    16,
                    Ui.Title("Services"),
                    Ui.Text("Vos succès RetroAchievements, et les LED de votre borne avec LEDBlinky.", 16, Ui.Mut),
                    Ui.Row(0, Ui.Button("Ouvrir les services", () => Shell.Go(new PageServices(Shell))))
                )
            )
        );

        if (_admin is { } administration && Roles.AtLeast(S.Me?.Role, Roles.Admin))
        {
            void Definir(ReglagesAdministration reglages) =>
                Shell.Run(async () =>
                {
                    await S.Server.SetAdminAsync(reglages);
                    _admin = await S.Server.AdminAsync();
                    Update();
                });

            Control? choixInvites;

            if (administration.CanEditSettings)
            {
                choixInvites = Ui.Switch("Accepter les invités sans compte", administration.AllowGuests, valeur =>
                    Definir(new(valeur, administration.GuestsCanInstall))
                );
            }
            else
            {
                choixInvites = null;
            }

            Control? choixInstallation;

            if (administration.CanEditSettings)
            {
                choixInstallation = Ui.Switch(
                    "Autoriser les invités à installer des jeux",
                    administration.GuestsCanInstall,
                    valeur => Definir(new(administration.AllowGuests, valeur))
                );
            }
            else
            {
                choixInstallation = null;
            }

            corps.Children.Add(
                Ui.Card(
                    Ui.Column(
                        16,
                        Ui.Title("Serveur"),
                        Ui.Text("Code d'invitation, à donner pour créer un compte :", 16),
                        Ui.Row(
                            14,
                            new SelectableTextBlock
                            {
                                Text = administration.Invite,
                                FontFamily = Ui.Display,
                                FontWeight = FontWeight.SemiBold,
                                FontSize = 32,
                                Foreground = Ui.Ink,
                                VerticalAlignment = VerticalAlignment.Center,
                            },
                            Ui.Button("Changer le code", () =>
                                Shell.Run(async () =>
                                {
                                    _admin = await S.Server.RenewInviteAsync();
                                    Update();
                                })
                            )
                        ),
                        choixInvites,
                        choixInstallation,
                        Ui.Text(
                            "Emplacements, sauvegardes, comptes et forums se gèrent dans le backoffice, qui s'ouvre dans le navigateur.",
                            16,
                            Ui.Mut
                        ),
                        Ui.Row(
                            0,
                            Ui.Button("Ouvrir le backoffice", () =>
                                System
                                    .Diagnostics.Process.Start(
                                        new System.Diagnostics.ProcessStartInfo(
                                            new Uri(new Uri(S.Settings.Server), "admin.html").ToString()
                                        )
                                        {
                                            UseShellExecute = true,
                                        }
                                    )
                                    ?.Dispose()
                            )
                        )
                    )
                )
            );
        }

        if (_appareils is { Count: > 0 } appareils)
        {
            corps.Children.Add(
                Ui.Card(
                    Ui.Column(
                        18,
                        Ui.Title("Mes machines"),
                        Ui.Column(
                            14,
                            [
                                .. appareils.Select(appareil =>
                                {
                                    string presence;

                                    if (appareil.Online)
                                    {
                                        presence = "En ligne";
                                    }
                                    else if (appareil.LastSeen is { } vu)
                                    {
                                        presence = "Vue " + Ui.When(vu);
                                    }
                                    else
                                    {
                                        presence = "Hors ligne";
                                    }

                                    string jeuxInstalles;

                                    if (appareil.State is { } etat)
                                    {
                                        jeuxInstalles =
                                            $", {Ui.Plural(etat.Installed.Count, "jeu installé", "jeux installés")}";
                                    }
                                    else
                                    {
                                        jeuxInstalles = "";
                                    }

                                    var texte = Ui.Column(
                                        2,
                                        Ui.Text(appareil.Name + (appareil.Current ? " (ce PC)" : ""), 17, null, true),
                                        Ui.Text(presence + jeuxInstalles, 14, appareil.Online ? Ui.Ok : Ui.Mut)
                                    );

                                    texte.VerticalAlignment = VerticalAlignment.Center;
                                    var rangee = new DockPanel { Children = { texte } };

                                    if (appareil.Current)
                                    {
                                        return (Control)rangee;
                                    }

                                    var retirer = ElementsForum.Confirm(
                                        "Révoquer",
                                        "Cette machine devra se reconnecter",
                                        () =>
                                            Shell.Run(async () =>
                                            {
                                                await S.Server.RemoveDeviceAsync(appareil.Id);
                                                S.Notify($"{appareil.Name} est révoqué.");
                                                ChargerAppareils();
                                            })
                                    );

                                    DockPanel.SetDock(retirer, Dock.Right);
                                    rangee.Children.Insert(0, retirer);
                                    return rangee;
                                }),
                            ]
                        )
                    )
                )
            );
        }

        if (S.Me is { Guest: false })
        {
            foreach (var saisie in new[] { _ancien, _nouveau })
            {
                (saisie.Parent as Panel)?.Children.Remove(saisie);
            }

            corps.Children.Add(
                Ui.Card(
                    Ui.Column(
                        16,
                        Ui.Title("Mot de passe"),
                        _ancien,
                        _nouveau,
                        Ui.Text("10 caractères au moins.", 14, Ui.Mut),
                        Ui.Row(
                            0,
                            Ui.Button("Changer le mot de passe", () =>
                                Shell.Run(async () =>
                                {
                                    await S.Server.ChangePasswordAsync(_ancien.Text ?? "", _nouveau.Text ?? "");
                                    _ancien.Text = "";
                                    _nouveau.Text = "";
                                    S.Notify("Mot de passe changé.");
                                })
                            )
                        )
                    )
                )
            );
        }

        string resume;

        if (S.Me is { Guest: true })
        {
            resume = "Avec un compte, vos heures, succès et captures sont gardés sur votre profil.";
        }
        else
        {
            resume = $"Session ouverte : {S.Me?.Name ?? "hors ligne"}";
        }

        corps.Children.Add(
            Ui.Card(
                Ui.Column(
                    18,
                    Ui.Title(S.Me is { Guest: true } ? "Vous êtes invité" : "Compte"),
                    Ui.Text(resume, 15, Ui.Mut),
                    Ui.Row(
                        0,
                        Ui.Button(
                            S.Me is { Guest: true } ? "Créer un compte ou se connecter" : "Changer d'utilisateur",
                            Shell.SwitchUser
                        )
                    )
                )
            )
        );

        return corps;
    }
}
