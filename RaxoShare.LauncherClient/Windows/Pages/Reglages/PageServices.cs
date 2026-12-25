using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>Services liés à cette personne ou à ce PC, ouverts depuis les réglages.</summary>
sealed class PageServices(Bureau bureau) : Page(bureau)
{
    ProgressionRetro? _retro;
    bool _demandes;
    int _version;

    readonly TextBox _nom = new()
    {
        PlaceholderText = "Votre pseudo RetroAchievements",
        MaxLength = 40,
        MinHeight = 50,
        VerticalContentAlignment = VerticalAlignment.Center,
    };

    public override string Section => "settings";

    protected override string Key() => $"{_version}|{S.Online}|{S.Me?.Guest}";

    protected override void Tick()
    {
        if (_demandes || !S.Online)
        {
            return;
        }

        _demandes = true;
        Charger();
    }

    async void Charger()
    {
        try
        {
            _retro = await S.Server.RetroMeAsync();
            _version++;
            Update();
        }
        catch (Exception)
        {
            _demandes = false;
        }
    }

    protected override Control Build()
    {
        Ambiance.Rest();
        (_nom.Parent as Panel)?.Children.Remove(_nom);
        var corps = Ui.Column(26, Ui.Row(0, Ui.Button("Retour", Shell.Back)), Ui.Title("Services", 50));
        corps.MinWidth = 620;
        corps.MaxWidth = 860;
        corps.HorizontalAlignment = HorizontalAlignment.Left;

        Control retro = _retro switch
        {
            null => Ui.Text(S.Online ? "Chargement…" : S.OfflineText, 16, Ui.Mut),
            _ when S.Me?.Guest == true => Ui.Text(
                "Connectez-vous avec un compte RaxoShare pour lier le vôtre.",
                16,
                Ui.Mut
            ),
            { Available: false } => Ui.Text(
                "Ce service n'est pas encore connecté sur le serveur. Un fondateur peut le faire dans le backoffice, page API Externe.",
                16,
                Ui.Mut
            ),
            { User: { } utilisateur } progression => Ui.Column(
                14,
                Ui.Text(
                    $"Lié à {utilisateur}, {progression.Points} points dont {progression.HardcorePoints} en hardcore.",
                    16,
                    null,
                    true
                ),
                Ui.Row(0, Ui.Button("Délier ce compte", () => Lier("")))
            ),
            _ => Ui.Column(14, _nom, Ui.Row(0, Ui.Button("Lier ce compte", () => Lier(_nom.Text ?? ""), true))),
        };

        corps.Children.Add(
            Ui.Card(
                Ui.Column(
                    16,
                    Ui.Title("RetroAchievements"),
                    Ui.Text(
                        "Affiche vos succès sur la fiche des jeux. Indiquez seulement votre pseudo public : votre mot de passe n'est jamais demandé ici. Pour débloquer des succès, connectez-vous aussi dans les réglages de l'émulateur.",
                        16,
                        Ui.Mut
                    ),
                    retro
                )
            )
        );

        var led = S.Led;

        Control? commandeLed;

        if (led.Folder == "")
        {
            commandeLed = null;
        }
        else
        {
            commandeLed = Ui.Switch("Commander les LED pendant les parties", led.Enabled, valeur =>
                Shell.Run(() =>
                {
                    led.Set(valeur);
                    _version++;
                    Update();
                    return Task.CompletedTask;
                })
            );
        }

        corps.Children.Add(
            Ui.Card(
                Ui.Column(
                    16,
                    Ui.Title("LEDBlinky"),
                    Ui.Text(
                        "Allume les boutons d'une borne d'arcade selon le jeu lancé. LEDBlinky est un logiciel séparé, à télécharger sur ledblinky.net et à installer sur ce PC. Sa version d'essai est gratuite.",
                        16,
                        Ui.Mut
                    ),
                    led.Folder == "" ? null : Ui.Text($"Installé dans {led.Folder}", 15),
                    commandeLed,
                    Ui.Row(
                        12,
                        Ui.Button(
                            led.Folder == "" ? "Choisir LEDBlinky.exe" : "Changer de dossier",
                            ChoisirLedBlinky,
                            led.Folder == ""
                        ),
                        Ui.Button("Ouvrir ledblinky.net", () =>
                            Process
                                .Start(new ProcessStartInfo("https://www.ledblinky.net/") { UseShellExecute = true })
                                ?.Dispose()
                        )
                    )
                )
            )
        );

        return corps;
    }

    void Lier(string utilisateur) =>
        Shell.Run(async () =>
        {
            await S.Server.LinkRetroAsync(utilisateur);
            S.ForgetRetro();
            S.Notify(utilisateur == "" ? "Compte RetroAchievements délié." : "Compte RetroAchievements lié.");
            Charger();
        });

    async void ChoisirLedBlinky()
    {
        if (TopLevel.GetTopLevel(this) is not { } haut)
        {
            return;
        }

        var fichiers = await haut.StorageProvider.OpenFilePickerAsync(
            new()
            {
                Title = "Choisir LEDBlinky.exe",
                FileTypeFilter = [new FilePickerFileType("LEDBlinky") { Patterns = ["LEDBlinky.exe"] }],
            }
        );

        if (fichiers.FirstOrDefault()?.TryGetLocalPath() is { } chemin)
        {
            Shell.Run(() =>
            {
                S.Led.Set(true, chemin);
                S.Notify("LEDBlinky est connecté.");
                _version++;
                Update();
                return Task.CompletedTask;
            });
        }
    }
}
