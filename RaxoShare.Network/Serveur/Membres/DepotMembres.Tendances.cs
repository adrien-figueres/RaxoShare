using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

public sealed partial class DepotMembres
{
    /// <summary>
    /// Jeux les plus joués sur les derniers jours, ou depuis toujours si days vaut 0. Les membres qui masquent leur
    /// activité ne comptent pas.
    /// </summary>
    public List<InfosTendance> Trends(int jours)
    {
        lock (_verrou)
        {
            var depart = DateTimeOffset.UtcNow.AddDays(-jours);

            var joue = _comptes
                .Users.Where(membre => membre.ShowActivity)
                .SelectMany(membre =>
                {
                    if (jours == 0)
                    {
                        return membre.Games.Values.Select(jeuJoue => (membre.Id, jeuJoue.GameId, jeuJoue.Seconds));
                    }

                    return membre
                        .Sessions.Where(partie => partie.Start >= depart)
                        .Select(partie => (membre.Id, partie.GameId, partie.Seconds));
                });

            return
            [
                .. joue
                    .GroupBy(partie => partie.GameId)
                    .Select(groupe => new InfosTendance(
                        groupe.Key,
                        groupe
                            .Select(partie => partie.Id)
                            .Distinct()
                            .Count(),
                        groupe.Sum(partie => partie.Seconds)
                    ))
                    .OrderByDescending(tendance => tendance.Seconds)
                    .ThenBy(tendance => tendance.GameId, StringComparer.Ordinal),
            ];
        }
    }

    public string NameOf(SessionCompte session)
    {
        lock (_verrou)
        {
            return Trouver(session.UserId)?.Name ?? "";
        }
    }
}
