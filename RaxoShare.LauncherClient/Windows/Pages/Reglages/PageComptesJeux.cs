using System.Diagnostics;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using RaxoShare.Network.Client;

namespace RaxoShare.LauncherClient;

/// <summary>Comptes Steam, GOG et Epic Games de cette personne, liés sur ce PC seulement.</summary>
sealed class PageComptesJeux : Page
{
    readonly Dictionary<string, TextBox> _comptes = [];
    readonly Dictionary<string, TextBox> _codes = [];

    /// <summary>Boutique en cours de liaison, ou un texte vide.</summary>
    string _liaison = "";

    public PageComptesJeux(Bureau bureau)
        : base(bureau)
    {
        foreach (var boutique in Libraries.Stores)
        {
            _codes[boutique.Id] = Saisie(boutique.CodeLabel);
            _codes[boutique.Id].PasswordChar = '•';

            // Sans cela, seule la première ligne d'un texte collé serait gardée.
            _codes[boutique.Id].AcceptsReturn = true;

            if (boutique.AccountLabel is not null)
            {
                _comptes[boutique.Id] = Saisie(boutique.AccountLabel);
                _comptes[boutique.Id].Text = boutique.DetectAccount();
            }
        }
    }

    static GestionnaireBibliotheques Libraries => SessionLauncher.Libraries;

    public override string Section => "settings";

    protected override string Key() => $"{Libraries.Version}|{_liaison}";

    static TextBox Saisie(string nom)
    {
        var saisie = new TextBox
        {
            MinHeight = 50,
            VerticalContentAlignment = VerticalAlignment.Center,
        };

        AutomationProperties.SetName(saisie, nom);
        return saisie;
    }

    protected override Control Build()
    {
        var corps = Ui.Column(26, Ui.Row(0, Ui.Button("Retour", Shell.Back)), Ui.Title("Mes comptes de jeux", 50));

        Ambiance.Rest();
        corps.MinWidth = 620;
        corps.MaxWidth = 860;
        corps.HorizontalAlignment = HorizontalAlignment.Left;

        corps.Children.Add(
            Ui.Text(
                "Vos jeux Steam, GOG et Epic Games s'affichent dans votre bibliothèque. Tout reste sur ce PC, chiffré avec votre session Windows : le serveur RaxoShare et ses membres n'en voient rien.",
                16,
                Ui.Mut
            )
        );

        foreach (var boutique in Libraries.Stores)
        {
            corps.Children.Add(Carte(boutique));
        }

        return corps;
    }

    Border Carte(BoutiqueExterne boutique)
    {
        var contenu = Ui.Column(16, Ui.Title(boutique.Name));
        var compte = Libraries.Account(boutique.Id);

        if (compte is not null)
        {
            AjouterCompteLie(contenu, boutique, compte);
        }

        if (compte is null || compte.Expired)
        {
            AjouterFormulaire(contenu, boutique);
        }

        return Ui.Card(contenu);
    }

    void AjouterCompteLie(StackPanel contenu, BoutiqueExterne boutique, CompteExterne compte)
    {
        var jeux = Ui.Plural(compte.Games.Count, "jeu", "jeux");
        var erreur = Libraries.Error(boutique.Id);

        contenu.Children.Add(Ui.Text($"Lié à {compte.Name}, {jeux}.", 16, null, true));
        contenu.Children.Add(Ui.Text($"Bibliothèque lue {Ui.When(compte.Updated)}.", 15, Ui.Mut));

        if (compte.Expired)
        {
            contenu.Children.Add(
                Ui.Text($"{boutique.Name} n'accepte plus cette connexion. Liez de nouveau votre compte.", 16, Ui.Bad)
            );
        }
        else if (erreur is not null)
        {
            contenu.Children.Add(Ui.Text(erreur, 16, Ui.Bad));
        }

        contenu.Children.Add(Ui.Row(0, Ui.Button("Délier ce compte", () => Delier(boutique))));
    }

    void AjouterFormulaire(StackPanel contenu, BoutiqueExterne boutique)
    {
        var code = Detacher(_codes[boutique.Id]);
        var compte = _comptes.GetValueOrDefault(boutique.Id);
        var occupe = _liaison == boutique.Id;
        var texteBouton = $"Lier {boutique.Name}";

        if (occupe)
        {
            texteBouton = "Lecture de vos jeux…";
        }

        var lier = Ui.Button(texteBouton, () => Lier(boutique), true);
        lier.IsEnabled = _liaison == "";

        contenu.Children.Add(Ui.Text(boutique.Instructions, 16, Ui.Mut));
        contenu.Children.Add(Ui.Row(0, Ui.Button(boutique.LinkAddressLabel, () => Ouvrir(boutique.LinkAddress))));

        if (compte is not null)
        {
            contenu.Children.Add(Champ(boutique.AccountLabel!, Detacher(compte)));
        }

        contenu.Children.Add(Champ(boutique.CodeLabel, code));
        contenu.Children.Add(Ui.Row(0, lier));
    }

    static StackPanel Champ(string nom, TextBox saisie) => Ui.Column(6, Ui.Text(nom, 14, Ui.Mut, true), saisie);

    /// <summary>Le champ est gardé d'une construction de la page à l'autre, avec ce qui y est écrit.</summary>
    static TextBox Detacher(TextBox saisie)
    {
        var parent = saisie.Parent as Panel;
        parent?.Children.Remove(saisie);
        return saisie;
    }

    void Lier(BoutiqueExterne boutique) =>
        Shell.Run(async () =>
        {
            var saisieCompte = _comptes.GetValueOrDefault(boutique.Id);
            var code = _codes[boutique.Id];

            _liaison = boutique.Id;
            Update();

            try
            {
                await Libraries.LinkAsync(boutique.Id, saisieCompte?.Text ?? "", code.Text ?? "");
                code.Text = "";
                S.Notify($"Compte {boutique.Name} lié.");
            }
            finally
            {
                _liaison = "";
                Update();
            }
        });

    void Delier(BoutiqueExterne boutique)
    {
        Shell.Run(() =>
        {
            Libraries.Unlink(boutique.Id);
            S.Notify($"Compte {boutique.Name} délié.");
            Update();
            return Task.CompletedTask;
        });
    }

    static void Ouvrir(string adresse)
    {
        var infos = new ProcessStartInfo(adresse) { UseShellExecute = true };
        Process.Start(infos)?.Dispose();
    }
}
