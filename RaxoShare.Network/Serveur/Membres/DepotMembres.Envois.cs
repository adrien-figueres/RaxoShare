using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Destinataires des envois du backoffice. Les PC des invités n'en font pas partie.</summary>
public sealed partial class DepotMembres
{
    public List<MachineConnue> Machines()
    {
        var machines = new List<MachineConnue>();

        lock (_verrou)
        {
            foreach (var appareil in _comptes.Devices)
            {
                var membre = Trouver(appareil.UserId);

                if (membre is null)
                {
                    continue;
                }

                machines.Add(
                    new(appareil.Id, appareil.Name, membre.Id, membre.Name, EstEnLigne(appareil), appareil.LastSeen)
                );
            }
        }

        return machines;
    }

    public List<DestinataireEnvoi> Recipients()
    {
        var destinataires = new List<DestinataireEnvoi>();

        lock (_verrou)
        {
            foreach (var membre in _comptes.Users)
            {
                var nombre = _comptes.Devices.Count(appareil => appareil.UserId == membre.Id);
                destinataires.Add(new(membre.Id, membre.Name, nombre));
            }
        }

        return destinataires;
    }

    /// <summary>
    /// Prévient ces PC qu'un envoi les attend : aussitôt s'ils sont en ligne, sinon à leur prochaine connexion.
    /// </summary>
    public void AnnounceDeployments(IEnumerable<string> idAppareils)
    {
        lock (_verrou)
        {
            foreach (var id in idAppareils)
            {
                var appareil = _comptes.Devices.FirstOrDefault(appareilCourant => appareilCourant.Id == id);

                if (appareil is null)
                {
                    continue;
                }

                if (!appareil.Pending.Any(commande => commande.Kind == TypesCommande.Deploy))
                {
                    appareil.Pending.Add(new(Guid.NewGuid().ToString("n"), TypesCommande.Deploy, "", Maintenant));
                }

                Reveiller(id);
            }

            _comptes.Save();
        }
    }
}
