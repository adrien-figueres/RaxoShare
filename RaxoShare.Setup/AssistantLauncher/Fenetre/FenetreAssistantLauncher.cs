using Avalonia.Controls;
using RaxoShare.Setup.Interface;
using static RaxoShare.Setup.Interface.Elements;

namespace RaxoShare.Setup.Launcher;

/// <summary>Installateur du launcher, dans la même fenêtre que celui du serveur.</summary>
sealed class FenetreAssistantLauncher : FenetreParcours
{
    const string IconeLauncher =
        "M7.6 7.4h8.8a4.8 4.8 0 0 1 4.7 3.9l.7 3.7a2.5 2.5 0 0 1-4.4 2l-1.5-1.9H8.1L6.6 17a2.5 2.5 0 0 1-4.4-2l.7-3.7a4.8 4.8 0 0 1 4.7-3.9zM8.4 9.8v3M6.9 11.3h3M15.8 11.3h.1";

    const string IconeServeur = "M4 4.6h16v6H4zM4 13.4h16v6H4zM7.4 7.6h.1M7.4 16.4h.1";

    const string IconeUtilisateur = "M12 11.4a3.9 3.9 0 1 0 0-7.8 3.9 3.9 0 0 0 0 7.8zM4.4 20.4c.6-4 3.6-6 7.6-6s7 2 7.6 6";

    const string IconeEmpreinte = "M12 2.8 19.6 5.6v5.6c0 4.8-3.2 8.2-7.6 10-4.4-1.8-7.6-5.2-7.6-10V5.6zM8.6 11.8l2.4 2.4 4.4-4.6";

    readonly InstallateurLauncher _installateur;
    readonly bool _miseAJour;

    protected override string LibelleInstaller
    {
        get
        {
            if (_miseAJour)
            {
                return "Mettre à jour";
            }

            return "Installer";
        }
    }

    protected override string LibelleFin => "Ouvrir RaxoShare";

    public FenetreAssistantLauncher(InstallateurLauncher installateur)
        : base("Installation du launcher RaxoShare", "Installation du launcher")
    {
        _installateur = installateur;
        _miseAJour = installateur.VersionInstallee is not null;

        Demarrer(
            [
                new("Bienvenue", "Avant de commencer", Accueil, () => !_installateur.PlusRecentInstalle),
                new(
                    "Options",
                    "Dossier, démarrage, raccourci",
                    Options,
                    () => DossierInstallation.Probleme(_installateur.Dossier) is null,
                    VerifierDossierAsync
                ),
                new(NomInstallation, "Vérifier et installer", Resume, () => true),
                new("Terminé", "Ouvrir le launcher", PageTerminee, () => true),
            ]
        );
    }

    Control Accueil()
    {
        if (_installateur.PlusRecentInstalle)
        {
            return Page(
                "Le launcher est déjà à jour",
                "Une version plus récente est installée sur ce PC : il n'y a rien à faire. Vous pouvez fermer cette fenêtre."
            );
        }

        if (_miseAJour)
        {
            return Page(
                "Mettre à jour le launcher",
                "RaxoShare est déjà installé sur ce PC. Votre connexion, vos réglages et vos jeux sont conservés.",
                Carte(
                    Texte(
                        "Le launcher se ferme pendant la mise à jour. Si une partie est en cours, quittez-la d'abord.",
                        16
                    )
                )
            );
        }

        return Page(
            "Installons le launcher",
            "Vos jeux sont gardés par votre serveur RaxoShare. Le launcher les installe et les lance sur ce PC.",
            Carte(
                Colonne(
                    22,
                    RangeeIcone(
                        IconeLauncher,
                        "Toute votre bibliothèque",
                        "Choisissez un jeu : il arrive avec son émulateur, prêt à jouer."
                    ),
                    RangeeIcone(
                        IconeUtilisateur,
                        "Pour votre compte Windows seulement",
                        "Aucun droit d'administrateur n'est demandé."
                    ),
                    RangeeIcone(
                        IconeServeur,
                        "Toujours à jour",
                        "Les nouvelles versions viennent de votre serveur."
                    )
                )
            )
        );
    }

    Control Options() =>
        Page(
            "Vos préférences",
            "Relancez cet installateur pour changer d'avis.",
            Carte(
                Colonne(
                    12,
                    ChampDossier(
                        "Dossier d'installation",
                        _installateur.Dossier,
                        dossier => _installateur.Dossier = dossier,
                        () => DossierInstallation.Probleme(_installateur.Dossier),
                        "Chemin correct.",
                        DossierInstallation.Completer
                    ),
                    Texte(
                        "Seul le launcher va ici. Le dossier des jeux se choisit ensuite, à son premier démarrage.",
                        15,
                        Attenue
                    )
                )
            ),
            Carte(
                Colonne(
                    8,
                    Interrupteur(
                        "Démarrer avec Windows",
                        _installateur.DemarrerAvecWindows,
                        valeur => _installateur.DemarrerAvecWindows = valeur
                    ),
                    Texte(
                        "Nécessaire pour installer des jeux à distance sur ce PC, depuis le téléphone ou le navigateur. Le launcher reste alors discret, près de l'horloge.",
                        15,
                        Attenue
                    )
                )
            ),
            Carte(
                Colonne(
                    8,
                    Interrupteur(
                        "Créer un raccourci sur le bureau",
                        _installateur.RaccourciBureau,
                        valeur => _installateur.RaccourciBureau = valeur
                    ),
                    Texte("RaxoShare figure de toute façon dans le menu Démarrer.", 15, Attenue)
                )
            )
        );

    Task<string?> VerifierDossierAsync()
    {
        string dossier = _installateur.Dossier;
        return Task.Run(() => DossierInstallation.ProblemeEcriture(dossier));
    }

    Control Resume()
    {
        string titre;

        if (_miseAJour)
        {
            titre = "Prêt à mettre à jour";
        }
        else
        {
            titre = "Tout est prêt";
        }

        return Page(
            titre,
            "Vérifiez vos choix. « Retour » permet de les corriger.",
            Carte(
                Colonne(
                    15,
                    RangeeResume("Version", _installateur.VersionAffichee),
                    RangeeResume("Dossier", _installateur.Dossier),
                    RangeeResume("Avec Windows", OuiOuNon(_installateur.DemarrerAvecWindows)),
                    RangeeResume("Sur le bureau", OuiOuNon(_installateur.RaccourciBureau))
                )
            )
        );
    }

    static string OuiOuNon(bool choix)
    {
        if (choix)
        {
            return "Oui";
        }

        return "Non";
    }

    protected override Task InstallerAsync()
    {
        string titre;

        if (_miseAJour)
        {
            titre = "Mise à jour en cours";
        }
        else
        {
            titre = "Installation en cours";
        }

        return ExecuterAsync(
            titre,
            "Cela prend moins d'une minute. Gardez cette fenêtre ouverte.",
            _installateur.Travaux,
            _installateur.InstallerAsync
        );
    }

    Control PageTerminee()
    {
        if (_miseAJour)
        {
            return Page(
                "Le launcher est à jour",
                $"La version {_installateur.VersionAffichee} est installée. Vous retrouvez vos jeux et vos réglages."
            );
        }

        return Page(
            "RaxoShare est installé",
            "Il ne reste qu'à le relier à votre serveur.",
            Carte(
                Colonne(
                    22,
                    RangeeIcone(
                        IconeServeur,
                        "L'adresse du serveur",
                        "C'est celle du site où vous avez téléchargé cet installateur."
                    ),
                    RangeeIcone(
                        IconeEmpreinte,
                        "L'empreinte du serveur",
                        "Si le launcher vous la montre, comparez-la avec celle donnée par la personne qui gère le serveur."
                    ),
                    RangeeIcone(
                        IconeUtilisateur,
                        "Votre compte",
                        "Connectez-vous, ou créez un compte si vous n'en avez pas encore."
                    )
                )
            )
        );
    }

    protected override void Terminer()
    {
        _installateur.OuvrirLauncher();
        Close();
    }
}
