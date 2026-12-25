using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.LauncherClient;

/// <summary>Réglages : partager la configuration des émulateurs, ou reprendre celle du serveur.</summary>
sealed class CarteEmulateurs : UserControl
{
    readonly Bureau _bureau;
    SessionLauncher S => _bureau.Session;

    public CarteEmulateurs(Bureau bureau)
    {
        _bureau = bureau;
        IsVisible = false;
        AttachedToVisualTree += (_, _) => Charger();
    }

    async void Charger()
    {
        try
        {
            Construire(await S.Server.EmulatorSettingsListAsync());
        }
        catch (Exception)
        {
            // Hors ligne, ou serveur trop ancien : la carte reste cachée.
        }
    }

    void Construire(List<InfosReglagesEmulateur> partages)
    {
        var administrateur = Roles.AtLeast(S.Me?.Role, Roles.Admin);

        var rangees = (S.Catalog?.Emulators ?? [])
            .Where(emulateur => ReglagesEmulateurs.IsKnown(emulateur.Program))
            .Select(emulateur => (Emulateur: emulateur, Partage: partages.Find(partage => partage.Id == emulateur.Id)))
            .Where(paire => administrateur || paire.Partage is not null)
            .Select(paire => (Control)Rangee(paire.Emulateur, paire.Partage, administrateur))
            .ToArray();

        IsVisible = rangees.Length > 0;
        Control? explication = null;
        Control? automatique = null;

        if (administrateur)
        {
            explication = Ui.Text(
                "Seul le PC où cet interrupteur est activé envoie ses réglages, au plus deux minutes après un changement. Les BIOS de PCSX2 et DuckStation sont envoyés avec. Vos comptes et mots de passe ne sont jamais envoyés.",
                14,
                Ui.Mut
            );

            automatique = Ui.Switch(
                "Envoyer automatiquement les réglages de ce PC",
                S.Settings.ShareEmulators,
                valeur => S.Save(S.Settings with { ShareEmulators = valeur })
            );
        }

        Content = Ui.Card(
            Ui.Column(
                18,
                Ui.Title("Réglages des émulateurs"),
                Ui.Text(
                    "Les réglages partagés (manettes, image, son) sont posés à l'installation d'un jeu, si l'émulateur n'a jamais été réglé sur le PC. Les BIOS partagés qui manquent sont toujours ajoutés. Réglages et sauvegardes sont rangés dans le dossier de chaque émulateur.",
                    16,
                    Ui.Mut
                ),
                automatique,
                explication,
                Ui.Column(14, rangees)
            )
        );
    }

    DockPanel Rangee(InfosEmulateur emulateur, InfosReglagesEmulateur? partage, bool administrateur)
    {
        var boutons = Ui.Row(8);

        if (partage is not null && S.Games.IsEmulatorInstalled(emulateur))
        {
            Ajouter(
                "Reprendre",
                "Vos réglages actuels seront remplacés. Une copie est gardée à côté.",
                () => S.Games.TakeSettingsAsync(emulateur),
                $"Réglages de {emulateur.Title} repris."
            );
        }

        if (administrateur)
        {
            Ajouter(
                partage is null ? "Partager" : "Mettre à jour",
                "Les réglages de ce PC seront envoyés au serveur",
                () => S.Sharing.ShareAsync(emulateur),
                $"Réglages de {emulateur.Title} partagés."
            );

            if (partage is { Library: false })
            {
                Ajouter(
                    "Retirer",
                    "Ces réglages ne seront plus partagés",
                    () => S.Sharing.RemoveAsync(emulateur),
                    $"Réglages de {emulateur.Title} retirés."
                );
            }
        }

        void Ajouter(string texte, string avertissement, Func<Task> action, string message)
        {
            var bouton = ElementsForum.Confirm(texte, avertissement, () =>
                _bureau.Run(async () =>
                {
                    await action();
                    S.Notify(message);
                    Charger();
                })
            );

            AutomationProperties.SetName(bouton, $"{texte} : {emulateur.Title}");
            boutons.Children.Add(bouton);
        }

        var nom = Ui.Column(
            2,
            Ui.Text(emulateur.Title, 17, null, true),
            Ui.Text(
                partage is null ? "Pas encore partagés" : "Partagés " + Ui.When(partage.Date),
                14,
                partage is null ? Ui.Mut : Ui.Ok
            )
        );

        nom.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(boutons, Dock.Right);
        return new DockPanel { Children = { boutons, nom } };
    }
}
