namespace RaxoShare.Network.Serveur;

/// <summary>Construit le catalogue dès le démarrage du serveur, pour que la première page ouverte ne l'attende pas.</summary>
public sealed class PreparationBibliotheque(
    Bibliotheque bibliotheque,
    DossierJeuxPc dossierJeux,
    ILogger<PreparationBibliotheque> journal
) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken arret)
    {
        return Task.Run(() => PreparerAsync(arret), arret);
    }

    async Task PreparerAsync(CancellationToken arret)
    {
        try
        {
            // Les jeux PC d'abord : les trouver après coup obligerait à construire le catalogue une seconde fois.
            await dossierJeux.Refresh().WaitAsync(arret);
            bibliotheque.Get();
        }
        catch (OperationCanceledException)
        {
            // Le serveur s'arrête.
        }
        catch (Exception erreur)
        {
            journal.LogWarning("Catalogue non préparé : {Message}", erreur.Message);
        }
    }
}
