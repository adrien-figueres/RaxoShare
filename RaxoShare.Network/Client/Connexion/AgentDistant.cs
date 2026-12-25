using System.Net;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>Reçoit les commandes envoyées depuis le web ou le téléphone, et publie l'état de la machine.</summary>
public sealed class AgentDistant(ConnexionServeur serveur, GestionnaireJeux jeux) : IDisposable
{
    readonly CancellationTokenSource _arret = new();
    public bool Online { get; private set; }

    /// <summary>Vrai tant que le premier échange avec le serveur n'a ni réussi ni échoué.</summary>
    public bool Connecting { get; private set; } = true;
    public event Action? OnlineChanged;

    /// <summary>La machine a été révoquée : il faut se reconnecter.</summary>
    public event Action? Revoked;
    public event Action<string>? Failed;

    /// <summary>Des parties viennent d'être ajoutées au profil.</summary>
    public event Action? SessionsSent;

    /// <summary>Un envoi du backoffice attend ce PC.</summary>
    public event Action? DeploymentAnnounced;

    public void Start()
    {
        _ = Task.Run(() => BoucleAsync(RecevoirAsync));
        _ = Task.Run(() => BoucleAsync(SignalerAsync));
    }

    async Task BoucleAsync(Func<CancellationToken, Task> etape)
    {
        while (!_arret.IsCancellationRequested)
        {
            try
            {
                await etape(_arret.Token);
                DefinirEnLigne(true);
            }
            catch (ErreurServeurException erreur) when (erreur.Status == HttpStatusCode.Unauthorized)
            {
                if (!_arret.IsCancellationRequested)
                {
                    _arret.Cancel();
                    Revoked?.Invoke();
                }

                return;
            }
            catch (OperationCanceledException) when (_arret.IsCancellationRequested)
            {
                return;
            }
            catch (Exception erreur)
            {
                // Compte suspendu : le dire une fois, puis réessayer comme pour une coupure.
                if (
                    erreur is ErreurServeurException { Status: HttpStatusCode.Forbidden }
                    && (Online || Connecting)
                )
                {
                    Failed?.Invoke(erreur.Message);
                }

                DefinirEnLigne(false);

                try
                {
                    await Task.Delay(5000, _arret.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    void DefinirEnLigne(bool valeur)
    {
        if (Online == valeur && !Connecting)
        {
            return;
        }

        Online = valeur;
        Connecting = false;
        OnlineChanged?.Invoke();
    }

    async Task RecevoirAsync(CancellationToken annulation)
    {
        var commandes = await serveur.CommandsAsync(annulation);

        if (commandes.Count == 0)
        {
            return;
        }

        // Acquitter d'abord : un lancement ne doit jamais s'exécuter deux fois.
        await serveur.AckAsync([.. commandes.Select(commande => commande.Id)], annulation);

        foreach (var commandeCourante in commandes)
        {
            try
            {
                switch (commandeCourante.Kind)
                {
                    case TypesCommande.Install:
                        jeux.Install(commandeCourante.GameId, "Jeu");
                        break;
                    case TypesCommande.Uninstall:
                        jeux.Uninstall(commandeCourante.GameId);
                        break;
                    case TypesCommande.Cancel:
                        jeux.Cancel(commandeCourante.GameId);
                        break;
                    case TypesCommande.Launch:
                        jeux.Launch(commandeCourante.GameId);
                        break;
                    case TypesCommande.Deploy:
                        DeploymentAnnounced?.Invoke();
                        break;
                }
            }
            catch (Exception erreur)
            {
                Failed?.Invoke(erreur.Message);
            }
        }
    }

    async Task SignalerAsync(CancellationToken annulation)
    {
        var etat = jeux.State();
        await serveur.ReportAsync(etat, annulation);
        DefinirEnLigne(true); // sans attendre la pause qui suit

        if (jeux.Tracker.Unsent() is { Count: > 0 } sessions)
        {
            await serveur.SendSessionsAsync(sessions, annulation);
            jeux.Tracker.Sent(sessions);
            SessionsSent?.Invoke();
        }

        var occupe = etat.Jobs.Any(tache => tache.State is EtatsTache.Queued or EtatsTache.Running);
        await Task.Delay(occupe ? 1000 : 3000, annulation);
    }

    public void Dispose() => _arret.Cancel();
}
