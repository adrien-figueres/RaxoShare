namespace RaxoShare.Network.Serveur;

/// <summary>Accès du serveur au service qui installe les mises à jour.</summary>
public interface ILanceurInstallation
{
    /// <summary>Faux sous Docker, ou si le serveur a été lancé à la main.</summary>
    bool Available { get; }

    void Start();

    CompteRenduInstallation Read();
}

/// <summary>
/// Compte rendu du service d'installation. Written : moment où il l'a écrit. Progress : pourcentage du téléchargement,
/// null pour les autres étapes.
/// </summary>
public sealed record CompteRenduInstallation(string Step, string Error, DateTimeOffset? Written, int? Progress = null);
