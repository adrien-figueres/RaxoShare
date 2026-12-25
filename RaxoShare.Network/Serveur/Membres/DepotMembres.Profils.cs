using System.Text.RegularExpressions;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Présence, profils, temps de jeu, succès, captures et vitrines.</summary>
public sealed partial class DepotMembres
{
    const int MaxCaptures = 200;
    const int MaxSessions = 500;
    const int MaxVitrines = 8;
    const int MaxElementsVitrine = 8;

    public const int MaxImageBytes = 8 << 20;

    static readonly (string Id, string Name, string Description, Func<Compte, bool> Done)[] TousLesSucces =
    [
        ("first", "Première partie", "Jouer à un jeu avec RaxoShare", membre => membre.Sessions.Count > 0),
        ("hours10", "Dix heures", "Cumuler 10 heures de jeu", membre => membre.Seconds >= 36_000),
        ("hours100", "Cent heures", "Cumuler 100 heures de jeu", membre => membre.Seconds >= 360_000),
        ("marathon", "Marathon", "Jouer 3 heures d'affilée", membre =>
            membre.Sessions.Any(partie => partie.Seconds >= 10_800)
        ),
        ("explorer", "Curieux", "Essayer 10 jeux différents", membre => membre.Games.Count >= 10),
        ("platforms", "Collectionneur", "Jouer sur 4 consoles différentes", membre =>
            membre
                .Games.Values
                .Select(jeuJoue => jeuJoue.Platform)
                .Distinct()
                .Count() >= 4
        ),
        ("devoted", "Fidèle", "Passer 20 heures sur un même jeu", membre =>
            membre.Games.Values.Any(jeuJoue => jeuJoue.Seconds >= 72_000)
        ),
        ("photo", "Photographe", "Publier une capture d'écran", membre => membre.Captures.Count > 0),
        ("decorator", "Décorateur", "Ajouter une vitrine à son profil", membre => membre.Showcases.Count > 0),
    ];

    static void Attribuer(Compte membre)
    {
        foreach (var succes in TousLesSucces)
        {
            if (!membre.Achievements.ContainsKey(succes.Id) && succes.Done(membre))
            {
                membre.Achievements[succes.Id] = Maintenant;
            }
        }
    }

    Compte ExigerMembre(SessionCompte session) =>
        Trouver(session.UserId) ?? throw new RefusException("Créez un compte pour avoir un profil.", 403);

    // ---------- présence ----------
    bool EstActif(SessionCompte session) => session.LastSeen > Maintenant - DelaiEnLigne;

    bool MembreEnLigne(Compte membre) =>
        _comptes.Sessions.Any(session => session.UserId == membre.Id && EstActif(session));

    string? JeuEnCours(IEnumerable<string?> appareils, Func<string, string?> titre)
    {
        var identifiants = appareils.ToHashSet();

        var id = _comptes
            .Devices.FirstOrDefault(appareil =>
                identifiants.Contains(appareil.Id)
                && EstEnLigne(appareil)
                && appareil.State?.Playing is not null
            )
            ?.State!.Playing;

        return id is null ? null : titre(id);
    }

    string? JeuEnCours(Compte membre, Func<string, string?> titre) =>
        JeuEnCours(
            _comptes.Devices.Where(appareil => appareil.UserId == membre.Id).Select(appareil => (string?)appareil.Id),
            titre
        );

    public Communaute Community(Func<string, string?> titre)
    {
        lock (_verrou)
        {
            var active = _comptes.Sessions.Where(EstActif).ToList();

            var membres = _comptes
                .Users.Where(membre => membre.Visible && active.Any(session => session.UserId == membre.Id))
                .Select(membre => new Presence(
                    membre.Id,
                    membre.Name,
                    false,
                    membre.Color,
                    membre.Avatar,
                    membre.ShowActivity ? JeuEnCours(membre, titre) : null,
                    active.Any(session => session.UserId == membre.Id && session.DeviceId is not null)
                ));

            // Les invités sont anonymes : ni nom de machine, ni adresse.
            var invites = active
                .Where(session => session.UserId is null)
                .Select(session => new Presence(
                    null,
                    session.GuestName!,
                    true,
                    Palette.Colors[^1],
                    null,
                    JeuEnCours([session.DeviceId], titre),
                    session.DeviceId is not null
                ));

            var statistiques = _comptes
                .Users
                .Where(membre => membre.ShowActivity)
                .SelectMany(membre => membre.Games.Values)
                .GroupBy(jeuJoue => jeuJoue.GameId)
                .Select(groupe => new StatistiquesJeu(
                    groupe.Key,
                    groupe.Count(),
                    groupe.Sum(jeuJoue => jeuJoue.Seconds)
                ))
                .OrderByDescending(statistiquesCourantes => statistiquesCourantes.Seconds);

            return new(
                [.. membres.OrderBy(presence => presence.Name), .. invites.OrderBy(presence => presence.Name)],
                [
                    .. _comptes
                        .Users.OrderBy(membre => membre.Name)
                        .Select(membre => new InfosMembre(
                            membre.Id,
                            membre.Name,
                            membre.Color,
                            membre.Avatar,
                            membre.Visible && active.Any(session => session.UserId == membre.Id),
                            membre.ShowActivity ? membre.Seconds : 0,
                            membre.Role,
                            Insigne(membre)
                        )),
                ],
                [.. statistiques]
            );
        }
    }

    // ---------- temps de jeu ----------
    public void Record(SessionCompte session, List<Partie> sessions, Func<string, InfosJeu?> jeu)
    {
        lock (_verrou)
        {
            if (Trouver(session.UserId) is not { } membre)
            {
                return; // le temps des invités n'est pas suivi
            }

            foreach (var partie in sessions.Take(100))
            {
                if (
                    partie?.GameId is not { } idJeu
                    || jeu(idJeu) is not { } jeuCourant
                    || partie.Seconds is < 1 or > 172_800
                    || partie.Start > Maintenant.AddMinutes(5)
                    || string.IsNullOrEmpty(partie.Id)
                    || partie.Id.Length > 40
                    || membre.Sessions.Any(partieCourante => partieCourante.Id == partie.Id)
                )
                {
                    continue;
                }

                membre.Sessions.Add(partie);
                var ancien = membre.Games.GetValueOrDefault(jeuCourant.Id);

                membre.Games[jeuCourant.Id] = new(
                    jeuCourant.Id,
                    jeuCourant.Title,
                    jeuCourant.Platform,
                    (ancien?.Seconds ?? 0) + partie.Seconds,
                    (ancien?.Count ?? 0) + 1,
                    ancien?.Last > partie.Start ? ancien.Last : partie.Start
                );
            }

            membre.Sessions =
            [
                .. membre.Sessions.OrderByDescending(partieCourante => partieCourante.Start).Take(MaxSessions),
            ];

            Attribuer(membre);
            _comptes.Save();
        }
    }

    // ---------- profils ----------
    public Profil Profile(SessionCompte lecteur, string id, Func<string, string?> titre)
    {
        lock (_verrou)
        {
            var membre = Trouver(id) ?? throw new RefusException("Profil inconnu.", 404);
            var miens = lecteur.UserId == id;
            var ouvrir = miens || membre.ShowActivity;

            var moderer =
                Trouver(lecteur.UserId) is { } membreCourant
                && Roles.AtLeast(membreCourant.Role, Roles.Moderator)
                && PeutGerer(membreCourant, membre);

            string TitreDuJeu(string idJeu) =>
                membre.Games.GetValueOrDefault(idJeu)?.Title ?? titre(idJeu) ?? "Jeu retiré";

            string? partieEnCours;

            if (
                ouvrir
                && (miens || membre.Visible)
            )
            {
                partieEnCours = JeuEnCours(membre, titre);
            }
            else
            {
                partieEnCours = null;
            }

            List<EntreeHistorique> historique;

            if (ouvrir)
            {
                historique =
                [
                    .. membre
                        .Sessions.Take(50)
                        .Select(partie => new EntreeHistorique(
                            partie.GameId,
                            TitreDuJeu(partie.GameId),
                            partie.Start,
                            partie.Seconds
                        )),
                ];
            }
            else
            {
                historique = [];
            }

            List<InfosSucces>? succes;

            if (ouvrir)
            {
                succes =
                [
                    .. TousLesSucces.Select(succesCourant => new InfosSucces(
                        succesCourant.Id,
                        succesCourant.Name,
                        succesCourant.Description,
                        membre.Achievements.TryGetValue(succesCourant.Id, out var date) ? date : null
                    )),
                ];
            }
            else
            {
                succes = [];
            }

            return new(
                membre.Id,
                membre.Name,
                membre.Bio,
                membre.Color,
                membre.Avatar,
                membre.Banner,
                membre.Role,
                membre.Created,
                (miens || membre.Visible)
                    && MembreEnLigne(membre),
                partieEnCours,
                miens,
                membre.Visible,
                membre.ShowActivity,
                !ouvrir,
                ouvrir ? membre.Seconds : 0,
                ouvrir ? [.. membre.Games.Values.OrderByDescending(jeuJoue => jeuJoue.Seconds)] : [],
                historique,
                [.. membre.Captures],
                succes,
                [.. membre.Showcases.Where(vitrine => ouvrir || vitrine.Kind != TypesVitrineProfil.Achievements)],
                moderer,
                moderer && EstSuspendu(membre) ? membre.SuspendedUntil : null,
                Insigne(membre)
            );
        }
    }

    public void Edit(SessionCompte session, ModificationProfil modification)
    {
        lock (_verrou)
        {
            var membre = ExigerMembre(session);
            var nom = Couper(modification.Name, 30);

            if (nom == "")
            {
                throw new RefusException("Indiquez un nom.");
            }

            if (!Palette.Colors.Contains(modification.Color))
            {
                throw new RefusException("Couleur inconnue.");
            }

            membre.Showcases =
            [
                .. (modification.Showcases ?? [])
                    .Where(vitrine => TypesVitrineProfil.All.Contains(vitrine.Kind))
                    .Take(MaxVitrines)
                    .Select(vitrine => new VitrineProfil(
                        vitrine.Kind,
                        Couper(vitrine.Title, 60),
                        [
                            .. (vitrine.Items ?? [])
                                .Where(identifiant => identifiant is { Length: <= 80 })
                                .Distinct()
                                .Take(MaxElementsVitrine),
                        ],
                        vitrine.Kind == TypesVitrineProfil.Text ? Couper(vitrine.Text, 1000) : null
                    )),
            ];

            membre.Name = nom;
            membre.Bio = Couper(modification.Bio, 500);
            membre.Color = modification.Color;
            membre.Visible = modification.Visible;
            membre.ShowActivity = modification.ShowActivity;

            Attribuer(membre);
            _comptes.Save();
        }
    }

    public void SetTheme(SessionCompte session, string? theme)
    {
        lock (_verrou)
        {
            if (!ThemesDisponibles.All.Contains(theme))
            {
                throw new RefusException("Thème inconnu.");
            }

            ExigerMembre(session).Theme = theme;
            _comptes.Save();
        }
    }

    // ---------- images ----------
    [GeneratedRegex(@"^[0-9a-f]{32}\.(jpg|png)$")]
    private static partial Regex MediaName();

    public string? MediaPath(string nom)
    {
        if (MediaName().IsMatch(nom))
        {
            return new[] { DossierCaptures, DossierPhotos }
                .Select(dossier => Path.Combine(dossier, nom))
                .FirstOrDefault(File.Exists);
        }

        return null;
    }

    /// <summary>
    /// Enregistre une image après avoir vérifié sa vraie nature ; le type annoncé n'est jamais utilisé.
    /// </summary>
    string EnregistrerMedia(byte[] donnees, string dossier)
    {
        var extension = donnees.AsSpan() switch
        {
            [0xFF, 0xD8, 0xFF, ..] => "jpg",
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..] => "png",
            _ => throw new RefusException("Seules les images JPEG et PNG sont acceptées."),
        };

        var nom = $"{Guid.NewGuid():n}.{extension}";
        File.WriteAllBytes(Path.Combine(dossier, nom), donnees);
        return nom;
    }

    void SupprimerMedia(string? nom)
    {
        if (nom is not null && MediaPath(nom) is { } chemin)
        {
            File.Delete(chemin);
        }
    }

    public string SetImage(SessionCompte session, bool banniere, byte[]? donnees)
    {
        lock (_verrou)
        {
            var membre = ExigerMembre(session);
            var nom = donnees is null ? null : EnregistrerMedia(donnees, DossierPhotos);
            SupprimerMedia(banniere ? membre.Banner : membre.Avatar);

            if (banniere)
            {
                membre.Banner = nom;
            }
            else
            {
                membre.Avatar = nom;
            }

            _comptes.Save();
            return nom ?? "";
        }
    }

    public string AddCapture(SessionCompte session, byte[] donnees, InfosJeu? jeu, string? legende)
    {
        lock (_verrou)
        {
            var membre = ExigerMembre(session);

            if (membre.Captures.Count >= MaxCaptures)
            {
                throw new RefusException($"Limite de {MaxCaptures} captures atteinte. Supprimez-en pour continuer.");
            }

            var nom = EnregistrerMedia(donnees, DossierCaptures);
            membre.Captures.Insert(0, new(nom, jeu?.Id, jeu?.Title, Couper(legende, 140), Maintenant));
            Attribuer(membre);
            _comptes.Save();
            return nom;
        }
    }

    public void RemoveCapture(SessionCompte session, string nom)
    {
        lock (_verrou)
        {
            RetirerCapture(ExigerMembre(session), nom);
            _comptes.Save();
        }
    }

    void RetirerCapture(Compte membre, string nom)
    {
        if (membre.Captures.RemoveAll(capture => capture.Media == nom) == 0)
        {
            throw new RefusException("Capture inconnue.", 404);
        }

        SupprimerMedia(nom);

        membre.Showcases =
        [
            .. membre.Showcases.Select(vitrine =>
                vitrine with
                {
                    Items = [.. vitrine.Items.Where(identifiant => identifiant != nom)],
                }
            ),
        ];
    }
}
