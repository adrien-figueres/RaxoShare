using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.LauncherClient;

/// <summary>Logiciels, fichiers et réglages envoyés sur ce PC depuis le backoffice.</summary>
sealed class PageEnvois(Bureau bureau) : Page(bureau)
{
    public override string Section => "library";

    protected override string Key()
    {
        var parties = new List<string>();

        foreach (var envoi in S.Deployments.List())
        {
            parties.Add($"{envoi.Id}/{envoi.Version}/{envoi.State}/{envoi.Files.Count}/{envoi.Title}/{envoi.Error}");

            if (envoi.State == EtatsEnvoi.Running)
            {
                parties.Add(S.Deployments.Percent.ToString());
            }
        }

        return string.Join('|', parties);
    }

    protected override Control Build()
    {
        var envois = S.Deployments.List();

        var corps = Ui.Column(
            26,
            Ui.Row(0, Ui.Button("Retour", Shell.Back)),
            Ui.Title("Reçus du serveur", 50),
            Ui.Text(
                "Ce que les fondateurs du serveur ont envoyé sur ce PC. Un logiciel n'est lancé que si vous le demandez.",
                16,
                Ui.Mut
            )
        );

        Ambiance.Rest();
        corps.MinWidth = 620;
        corps.MaxWidth = 860;
        corps.HorizontalAlignment = HorizontalAlignment.Left;

        if (envois.Count == 0)
        {
            corps.Children.Add(Ui.Text("Rien reçu pour l'instant.", 16));
        }

        foreach (var envoi in envois)
        {
            corps.Children.Add(Carte(envoi));
        }

        return corps;
    }

    Border Carte(EnvoiLocal envoi)
    {
        var contenu = Ui.Column(12, Ui.Title(envoi.Title));
        var boutons = Boutons(envoi);
        var couleur = Ui.Mut;

        if (envoi.State == EtatsEnvoi.Done)
        {
            couleur = Ui.Ok;
        }
        else if (envoi.State == EtatsEnvoi.Failed)
        {
            couleur = Ui.Bad;
        }

        if (envoi.Description != "")
        {
            contenu.Children.Add(Ui.Text(envoi.Description, 16));
        }

        contenu.Children.Add(Ui.Text(Etat(envoi), 15, couleur));

        if (envoi.Files.Count > 0 && envoi.Folder is not null)
        {
            contenu.Children.Add(Ui.Text(envoi.Folder, 14, Ui.Mut));
        }

        if (boutons.Children.Count > 0)
        {
            contenu.Children.Add(boutons);
        }

        return Ui.Card(contenu);
    }

    string Etat(EnvoiLocal envoi)
    {
        var genre = envoi.Kind switch
        {
            TypesEnvoi.Software => "Logiciel",
            TypesEnvoi.Settings => "Réglages",
            _ => "Fichiers",
        };

        var etat = envoi.State switch
        {
            EtatsEnvoi.Waiting => "attend votre accord",
            EtatsEnvoi.Running => $"réception en cours, {S.Deployments.Percent} %",
            EtatsEnvoi.Done => "reçu " + Ui.When(envoi.Date),
            EtatsEnvoi.Failed => "échec. " + envoi.Error,
            EtatsEnvoi.Refused => "refusé",
            EtatsEnvoi.Removed => "retiré de ce PC",
            _ => "en attente du serveur",
        };

        return $"{genre} : {etat}";
    }

    WrapPanel Boutons(EnvoiLocal envoi)
    {
        var boutons = Ui.Wrap(10, []);
        var present = envoi.Files.Count > 0;
        var occupe = envoi.State == EtatsEnvoi.Running;

        void Ajouter(string texte, Action action, bool principal = false)
        {
            var bouton = Ui.Button(texte, action, principal);
            AutomationProperties.SetName(bouton, $"{texte} : {envoi.Title}");
            boutons.Children.Add(bouton);
        }

        if (present && envoi.Program is not null && !occupe)
        {
            Ajouter("Lancer", () => Executer(() => S.Deployments.Launch(envoi.Id)), true);
        }

        if (present)
        {
            Ajouter("Ouvrir le dossier", () => Executer(() => S.Deployments.OpenFolder(envoi.Id)));
        }

        if (envoi.State == EtatsEnvoi.Waiting)
        {
            Ajouter("Accepter", () => Accepter(envoi), true);
            Ajouter("Refuser", () => Shell.Run(() => S.Deployments.RefuseAsync(envoi.Id)));
        }
        else if (envoi.State == EtatsEnvoi.Failed)
        {
            Ajouter("Réessayer", () => Accepter(envoi));
        }
        else if (envoi.State is EtatsEnvoi.Refused or EtatsEnvoi.Removed)
        {
            Ajouter("Recevoir de nouveau", () => Accepter(envoi));
        }

        if (!occupe && (present || envoi.Partial.Count > 0))
        {
            var retirer = ElementsForum.Confirm(
                "Retirer",
                "Ses fichiers seront effacés de ce PC, sauf ceux que vous avez modifiés ou ajoutés.",
                () => Retirer(envoi)
            );

            AutomationProperties.SetName(retirer, $"Retirer : {envoi.Title}");
            boutons.Children.Add(retirer);
        }

        return boutons;
    }

    void Accepter(EnvoiLocal envoi)
    {
        Shell.Run(() => S.Deployments.AcceptAsync(envoi.Id));
    }

    void Executer(Action action)
    {
        Shell.Run(() =>
        {
            action();
            return Task.CompletedTask;
        });
    }

    void Retirer(EnvoiLocal envoi)
    {
        Shell.Run(async () =>
        {
            var gardes = await S.Deployments.RemoveAsync(envoi.Id);

            if (gardes == 0)
            {
                S.Notify($"{envoi.Title} est retiré de ce PC.");
            }
            else
            {
                S.Notify($"{envoi.Title} est retiré. {Ui.Plural(gardes, "fichier gardé", "fichiers gardés")} dans son dossier.");
            }
        });
    }
}
