using Avalonia.Controls;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>Tous les jeux qui remplissent une condition : ceux d'un émulateur, par exemple.</summary>
sealed class PageListeJeux(Bureau bureau, string titre, Func<InfosJeu, bool> garder) : Page(bureau)
{
    public override string Section => "store";

    protected override string Key() => $"{S.Catalog?.GetHashCode()}|{Installed}";

    protected override Control Build()
    {
        Ambiance.Rest();
        var jeux = S.Catalog?.Games.Where(garder).ToList() ?? [];

        Control contenu;

        if (jeux.Count == 0)
        {
            contenu = Ui.Text("Aucun jeu ne correspond.", 16, Ui.Mut);
        }
        else
        {
            contenu = new Etagere(jeux.Select(jeu => GameTile(jeu)), true);
        }

        return Ui.Column(
            30,
            Ui.Row(0, Glass("Retour", Shell.Back)),
            Ui.Title(titre == "" ? "Jeux" : titre, 50),
            contenu
        );
    }
}
