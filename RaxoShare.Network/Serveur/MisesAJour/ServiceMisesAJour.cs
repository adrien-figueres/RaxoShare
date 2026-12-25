using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Cherche les nouvelles versions sur GitHub et demande leur installation à l'heure choisie. Les launchers et l'app
/// Android suivent : le paquet du serveur contient leurs installateurs.
/// </summary>
public sealed class ServiceMisesAJour(
    ConfigurationServeur config,
    string donnees,
    Version version,
    ReleasesGitHub releases,
    ILanceurInstallation lanceur,
    ServiceSauvegardes sauvegardes,
    bool actif,
    ILogger<ServiceMisesAJour> journal
) : BackgroundService
{
    /// <summary>Une version qui échoue autant de fois n'est plus installée d'elle-même.</summary>
    public const int EssaisMaximum = 3;

    static readonly TimeSpan AttenteDemarrage = TimeSpan.FromMinutes(2);
    static readonly TimeSpan IntervalleVerification = TimeSpan.FromHours(6);
    static readonly TimeSpan DureeMaximale = TimeSpan.FromHours(1);

    readonly Lock _verrou = new();
    SuiviMiseAJour _suivi = SuiviMiseAJour.Load(donnees);

    bool EstDisponible => _suivi.Latest is not null && _suivi.Latest > version;

    /// <summary>Faux dès que le serveur a redémarré dans la version demandée, avant même le ménage de Follow.</summary>
    bool EstEnCours => _suivi.Requested is not null && _suivi.Requested > version;

    // ---------- état ----------
    public EtatMiseAJour Status
    {
        get
        {
            string? disponible = null;
            string? page = null;
            var etape = "";
            int? avancement = null;
            CompteRenduInstallation compteRendu;

            lock (_verrou)
            {
                if (EstDisponible)
                {
                    disponible = VersionRaxo.Format(_suivi.Latest!);
                    page = _suivi.Page;
                }

                if (EstEnCours)
                {
                    compteRendu = lanceur.Read();

                    // Un compte rendu plus ancien que la demande parle de l'installation précédente.
                    if (compteRendu.Written > _suivi.RequestedAt)
                    {
                        etape = compteRendu.Step;
                        avancement = compteRendu.Progress;
                    }
                }

                return new EtatMiseAJour(
                    config.Current.Updates,
                    VersionRaxo.Format(version),
                    disponible,
                    page,
                    _suivi.Checked,
                    Prochaine(),
                    lanceur.Available,
                    EstEnCours,
                    etape,
                    _suivi.InstallError ?? _suivi.CheckError,
                    avancement
                );
            }
        }
    }

    /// <summary>Première fois où l'heure choisie arrive après ce moment.</summary>
    public static DateTimeOffset NextHour(DateTimeOffset depuis, int heure)
    {
        var depart = depuis.ToLocalTime();
        var jour = depart.Date;

        if (depart.Hour >= heure)
        {
            jour = jour.AddDays(1);
        }

        return new DateTimeOffset(DateTime.SpecifyKind(jour.AddHours(heure), DateTimeKind.Local));
    }

    /// <summary>Installation automatique prévue. Si le PC était éteint à cette heure, elle se fait à son retour.</summary>
    DateTimeOffset? Prochaine()
    {
        var plan = config.Current.Updates;
        var depuis = _suivi.RequestedAt ?? _suivi.Since;

        if (
            !plan.Enabled
            || !lanceur.Available
            || !EstDisponible
            || EstEnCours
            || _suivi.Attempts >= EssaisMaximum
            || depuis is null
        )
        {
            return null;
        }

        return NextHour(depuis.Value, plan.Hour);
    }

    public void SetPlan(PlanMiseAJour plan)
    {
        if (plan.Hour is < 0 or > 23)
        {
            throw new RefusException("Heure incorrecte (0 à 23).");
        }

        config.Update(reglages => reglages with { Updates = plan });
    }

    void Noter(Func<SuiviMiseAJour, SuiviMiseAJour> changement)
    {
        SuiviMiseAJour suivant;

        lock (_verrou)
        {
            suivant = changement(_suivi);
            suivant.Save(donnees);
            _suivi = suivant;
        }
    }

    // ---------- vérification ----------
    public async Task CheckAsync(CancellationToken annulation)
    {
        VersionPubliee publiee;

        try
        {
            publiee = await releases.LatestAsync(annulation);
        }
        catch (RefusException erreur)
        {
            Noter(suivi => suivi with { Checked = DateTimeOffset.Now, CheckError = erreur.Message });
            throw;
        }

        Noter(suivi => RetenirVersion(suivi, publiee));
    }

    static SuiviMiseAJour RetenirVersion(SuiviMiseAJour suivi, VersionPubliee publiee)
    {
        var suivant = suivi with { Checked = DateTimeOffset.Now, CheckError = null, Page = publiee.Page };

        if (suivi.Latest == publiee.Numero)
        {
            return suivant;
        }

        suivant = suivant with { Latest = publiee.Numero, Since = DateTimeOffset.Now };

        // Une installation en cours garde sa trace : elle prend de toute façon la dernière version.
        if (suivi.Requested is null)
        {
            suivant = suivant with { RequestedAt = null, Attempts = 0, InstallError = null };
        }

        return suivant;
    }

    // ---------- installation ----------
    public void Install()
    {
        if (!lanceur.Available)
        {
            throw new RefusException("Ce serveur ne peut pas se mettre à jour lui-même.");
        }

        if (sauvegardes.Status.Running)
        {
            throw new RefusException("Une sauvegarde est en cours. Attendez sa fin.", 409);
        }

        lock (_verrou)
        {
            if (!EstDisponible)
            {
                throw new RefusException("Aucune mise à jour à installer.");
            }

            if (EstEnCours)
            {
                throw new RefusException("Une mise à jour est déjà en cours.", 409);
            }

            Noter(suivi =>
                suivi with
                {
                    Requested = suivi.Latest,
                    RequestedAt = DateTimeOffset.Now,
                    Attempts = suivi.Attempts + 1,
                    InstallError = null,
                }
            );

            try
            {
                lanceur.Start();
            }
            catch (RefusException erreur)
            {
                Noter(suivi => suivi with { Requested = null, InstallError = erreur.Message });
                throw;
            }
        }

        journal.LogInformation("Mise à jour demandée");
    }

    /// <summary>Regarde ce qu'est devenue l'installation demandée.</summary>
    public void Follow()
    {
        lock (_verrou)
        {
            if (_suivi.Requested is null || _suivi.RequestedAt is null)
            {
                return;
            }

            if (version >= _suivi.Requested)
            {
                Noter(suivi => suivi with { Requested = null, RequestedAt = null, Attempts = 0, InstallError = null });
                journal.LogInformation("RaxoShare est à jour : {Version}", VersionRaxo.Format(version));
                Nettoyer();
                return;
            }

            DetectFailure();
        }
    }

    /// <summary>
    /// Retient l'échec de l'installation en cours, s'il y en a un. Sans effet sur le service d'installation : le
    /// backoffice peut l'appeler à chaque lecture pour montrer l'échec aussitôt.
    /// </summary>
    public void DetectFailure()
    {
        CompteRenduInstallation compteRendu;
        string? echec = null;

        lock (_verrou)
        {
            if (!EstEnCours)
            {
                return;
            }

            compteRendu = lanceur.Read();

            if (compteRendu.Error != "" && compteRendu.Written > _suivi.RequestedAt)
            {
                echec = compteRendu.Error;
            }
            else if (DateTimeOffset.Now - _suivi.RequestedAt > DureeMaximale)
            {
                echec = "L'installation n'a pas abouti. Le détail est dans " + InstallateurMiseAJour.Journal;
            }

            if (echec is not null)
            {
                Noter(suivi => suivi with { Requested = null, InstallError = echec });
                journal.LogError("Mise à jour : {Erreur}", echec);
            }
        }
    }

    /// <summary>Sans demande en attente, le service d'installation efface seulement le paquet déjà utilisé.</summary>
    void Nettoyer()
    {
        if (!lanceur.Available)
        {
            return;
        }

        try
        {
            lanceur.Start();
        }
        catch (RefusException erreur)
        {
            journal.LogWarning("Nettoyage après la mise à jour : {Erreur}", erreur.Message);
        }
    }

    // ---------- planification ----------
    protected override async Task ExecuteAsync(CancellationToken arret)
    {
        if (!actif)
        {
            return;
        }

        try
        {
            // Windows Installer doit avoir fini avant le nettoyage.
            await Task.Delay(AttenteDemarrage, arret);

            using var minuterie = new PeriodicTimer(TimeSpan.FromMinutes(1));

            do
            {
                await PasserAsync(arret);
            } while (await minuterie.WaitForNextTickAsync(arret));
        }
        catch (OperationCanceledException)
        {
            // arrêt du serveur
        }
    }

    async Task PasserAsync(CancellationToken arret)
    {
        try
        {
            Follow();

            if (_suivi.Checked is null || DateTimeOffset.Now - _suivi.Checked > IntervalleVerification)
            {
                await CheckAsync(arret);
            }

            if (Status.Next <= DateTimeOffset.Now && !sauvegardes.Status.Running)
            {
                Install();
            }
        }
        catch (RefusException erreur)
        {
            journal.LogWarning("Mise à jour : {Erreur}", erreur.Message);
        }
        catch (Exception erreur) when (erreur is not OperationCanceledException)
        {
            journal.LogError(erreur, "Mise à jour");
        }
    }
}
