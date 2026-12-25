using Avalonia.Controls;

namespace RaxoShare.LauncherClient;

sealed class PageBibliotheque(Bureau bureau) : Page(bureau)
{
    public override string Section => "library";

    protected override string Key() => Installed;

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

        return corps;
    }
}
