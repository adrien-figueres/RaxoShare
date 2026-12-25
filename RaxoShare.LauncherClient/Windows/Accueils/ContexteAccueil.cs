using Avalonia.Controls;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Ce qu'un accueil peut montrer. Games : jeux mis en avant ; Start : dernier jeu choisi, gardé d'une visite à l'autre.
/// </summary>
sealed record ContexteAccueil(
    Bureau Shell,
    SessionLauncher S,
    List<InfosJeu> Games,
    string Hello,
    string? Start,
    Action<string> Seen
)
{
    public int First => Math.Max(0, Games.FindIndex(jeu => jeu.Id == Start));

    public void Open(InfosJeu jeu) => Shell.Go(new PageJeu(Shell, jeu.Id));

    public bool Ready(InfosJeu jeu) => S.Games.IsInstalled(jeu.Id);

    public string State(InfosJeu jeu) => Ready(jeu) ? "prêt à jouer" : Ui.Size(jeu.Size);

    public Control Actions(InfosJeu jeu) =>
        Ui.Row(
            10,
            Ready(jeu) ? Ui.Button("Jouer", () => Shell.Play(jeu), true) : null,
            Ui.Button("Voir la fiche", () => Open(jeu), !Ready(jeu))
        );
}
