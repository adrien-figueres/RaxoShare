using Avalonia.Controls;
using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.LauncherClient;

sealed class PageBibliotheque(Bureau bureau) : Page(bureau)
{
    /// <summary>Jeux d'une boutique affichés ici ; les autres sont derrière « Tout voir ».</summary>
    const int JeuxParBoutique = 20;

    static GestionnaireBibliotheques Libraries => SessionLauncher.Libraries;

    public override string Section => "library";

    protected override string Key() => $"{Installed}|{Libraries.Version}|{Recus().Count}";

    /// <summary>Envois du serveur présents sur ce PC, ou qui attendent une réponse.</summary>
    List<EnvoiLocal> Recus() =>
        S.Deployments.List().Where(envoi => envoi.Files.Count > 0 || envoi.State == EtatsEnvoi.Waiting).ToList();

    protected override void Tick() => ActualiserBoutiques();

    protected override Control Build()
    {
        var jeux = S.Games.InstalledGames();
        Ambiance.Rest();
        var corps = Ui.Column(Between, Ui.Title("Bibliothèque", 50));

        if (jeux.Count == 0)
        {
            corps.Children.Add(
                Ui.Column(
                    24,
                    Ui.Text(
                        "Les jeux installés sur ce PC s'affichent ici. Ils restent jouables même si le serveur est éteint.",
                        16,
                        Ui.Mut
                    ),
                    Ui.Row(0, Ui.Button("Ouvrir le Store", () => Shell.Open("store"), true))
                )
            );
        }

        foreach (
            var plateforme in jeux.GroupBy(jeu => jeu.Platform).OrderBy(plateformeCourante => plateformeCourante.Key)
        )
        {
            corps.Children.Add(
                Ui.Column(
                    8,
                    Ui.Title(plateforme.Key),
                    new Etagere(
                        plateforme.OrderBy(jeu => jeu.Title).Select(jeu => GameTile(jeu, Ui.Size(jeu.Size))),
                        true
                    )
                )
            );
        }

        if (Recus() is { Count: > 0 } recus)
        {
            corps.Children.Add(
                Ui.Card(
                    Ui.Column(
                        16,
                        Ui.Title("Reçus du serveur"),
                        Ui.Text(string.Join(", ", recus.Select(envoi => envoi.Title)), 16, Ui.Mut),
                        Ui.Row(0, Ui.Button("Ouvrir", () => Shell.Go(new PageEnvois(Shell))))
                    )
                )
            );
        }

        foreach (var compte in Libraries.Accounts)
        {
            corps.Children.Add(Boutique(compte));
        }

        corps.Children.Add(ComptesDeJeux());
        return corps;
    }

    Control Boutique(CompteExterne compte)
    {
        var boutique = Libraries.Store(compte.Store);
        var vignettes = new List<Control>();

        if (compte.Games.Count == 0)
        {
            return Part(boutique.Name, Ui.Text("Aucun jeu dans cette bibliothèque.", 16, Ui.Mut));
        }

        // Les jeux prêts à jouer d'abord, puis les plus joués.
        var choisis = compte
            .Games.OrderByDescending(Libraries.IsInstalled)
            .ThenByDescending(jeu => jeu.Seconds)
            .ThenBy(jeu => jeu.Title)
            .Take(JeuxParBoutique);

        foreach (var jeu in choisis)
        {
            vignettes.Add(StoreTile(jeu));
        }

        return Shelf(
            $"{boutique.Name}, {Ui.Plural(compte.Games.Count, "jeu", "jeux")}",
            vignettes,
            () => Shell.Go(new PageJeuxBoutique(Shell, boutique))
        );
    }

    /// <summary>Bas de page : lier un premier compte, ou gérer ceux qui le sont.</summary>
    Control ComptesDeJeux()
    {
        void Gerer() => Shell.Go(new PageComptesJeux(Shell));

        if (Libraries.Accounts.Count == 0)
        {
            return Ui.Card(
                Ui.Column(
                    16,
                    Ui.Title("Vos jeux Steam, GOG et Epic Games"),
                    Ui.Text(
                        "Liez vos comptes pour retrouver toutes vos bibliothèques ici. Elles ne sont visibles que sur ce PC.",
                        16,
                        Ui.Mut
                    ),
                    Ui.Row(0, Ui.Button("Lier un compte", Gerer))
                )
            );
        }

        var texteActualiser = "Actualiser les bibliothèques";

        if (Libraries.Refreshing)
        {
            texteActualiser = "Actualisation…";
        }

        var actualiser = Ui.Button(texteActualiser, () => Shell.Run(ActualiserToutAsync));
        actualiser.IsEnabled = !Libraries.Refreshing;

        return Ui.Column(18, Probleme(), Ui.Row(12, Ui.Button("Gérer mes comptes de jeux", Gerer), actualiser));
    }

    static TextBlock? Probleme()
    {
        foreach (var compte in Libraries.Accounts)
        {
            var nom = Libraries.Store(compte.Store).Name;
            var erreur = Libraries.Error(compte.Store);

            if (compte.Expired)
            {
                return Ui.Text($"{nom} n'accepte plus la connexion enregistrée. Liez de nouveau ce compte.", 16, Ui.Bad);
            }

            if (erreur is not null)
            {
                return Ui.Text(erreur, 16, Ui.Bad);
            }
        }

        return null;
    }

    async Task ActualiserToutAsync()
    {
        await Libraries.RefreshAsync(true);
        Update();
    }
}
