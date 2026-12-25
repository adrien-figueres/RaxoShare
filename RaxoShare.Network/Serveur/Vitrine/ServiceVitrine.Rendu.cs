using System.Security.Cryptography;
using System.Text;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

public sealed partial class ServiceVitrine
{
    /// <summary>Remplit les blocs d'une page pour un rôle : tout ce que ce rôle ne peut pas voir en est retiré.
    /// Pour l'éditeur, les blocs masqués ou programmés et tous les éléments libres restent présents.</summary>
    sealed class Rendu
    {
        readonly ServiceVitrine _vitrine;
        readonly string _role;
        readonly IdentiteDossiers _identite;
        readonly bool _pourEditeur;
        readonly DateTimeOffset _maintenant = DateTimeOffset.UtcNow;
        readonly List<InfosJeu> _jeux;
        readonly List<InfosEmulateur> _emulateurs;
        readonly Dictionary<string, InfosJeu> _jeuxParId;
        readonly Lazy<List<InfosRepertoire>> _repertoires;
        readonly Lazy<List<InfosJeu>> _tendances;

        public Rendu(ServiceVitrine vitrine, IdentiteDossiers identite, bool pourEditeur)
        {
            _vitrine = vitrine;
            _role = identite.Role;
            _identite = identite;
            _pourEditeur = pourEditeur;

            var catalogue = Catalogue();
            _jeux = catalogue?.Games ?? [];
            _emulateurs = catalogue?.Emulators ?? [];
            _jeuxParId = _jeux.ToDictionary(jeu => jeu.Id);
            _repertoires = new(() => vitrine._partages.List(identite));
            _tendances = new(Tendances);
        }

        /// <summary>
        /// Catalogue des jeux, ou null si la bibliothèque est absente : les autres blocs s'affichent quand même.
        /// </summary>
        Catalogue? Catalogue()
        {
            try
            {
                return _vitrine._bibliotheque.Get().Catalog;
            }
            catch (Exception erreur)
                when (erreur
                        is RefusException
                            or IOException
                            or UnauthorizedAccessException
                            or System.Xml.XmlException
                            or InvalidOperationException
                )
            {
                return null;
            }
        }

        List<InfosJeu> Tendances()
        {
            var reglages = _vitrine._donnees.Trends;
            var classement = _vitrine._depot.Trends(reglages.Days).Select(tendance => tendance.GameId);

            return
            [
                .. reglages
                    .Pinned
                    .Concat(classement)
                    .Distinct()
                    .Except(reglages.Excluded)
                    .Where(_jeuxParId.ContainsKey)
                    .Select(id => _jeuxParId[id]),
            ];
        }

        public List<BlocAffiche> Page(List<Bloc> blocs, bool estAccueil)
        {
            var vues = new List<BlocAffiche>();

            for (int rang = 0; rang < blocs.Count; rang++)
            {
                if (_pourEditeur || EstVisible(blocs[rang]))
                {
                    vues.Add(Vue(blocs[rang], ouvreAccueil: estAccueil && rang == 0));
                }
            }

            return vues;
        }

        bool EstVisible(Bloc bloc)
        {
            bool estDansLesDates = !(bloc.From > _maintenant) && !(bloc.Until <= _maintenant);

            return !bloc.Hidden
                && estDansLesDates
                && Roles.AtLeast(_role, bloc.Audience);
        }

        BlocAffiche Vue(Bloc bloc, bool ouvreAccueil)
        {
            return new(
                bloc.Id,
                bloc.Kind,
                bloc.Title,
                bloc.Text,
                bloc.Source,
                bloc.Style,
                bloc.Limit,
                bloc.Half,
                [.. Elements(bloc)],
                Image(bloc.Image),
                bloc.Color,
                bloc.Button,
                Lien(bloc.Link),
                bloc.Param,
                ElementsLibres(bloc, ouvreAccueil),
                bloc.Height,
                bloc.TitleSize,
                bloc.TextSize,
                bloc.TextColor,
                Arranged: bloc.Parts is not null
            );
        }

        // ---------- éléments libres ----------
        List<ElementLibre>? ElementsLibres(Bloc bloc, bool ouvreAccueil)
        {
            if (bloc.Kind is not (TypesBloc.Hero or TypesBloc.Banner))
            {
                return null;
            }

            var elements = bloc.Parts ?? DispositionOrigine(bloc, ouvreAccueil);

            if (_pourEditeur)
            {
                return elements;
            }

            return
            [
                .. elements
                    .Where(element => !element.Hidden)
                    .Select(element => element with { Image = Image(element.Image) ?? "", Link = Lien(element.Link) })
                    .Where(AUnObjet),
            ];
        }

        /// <summary>Seul le carrousel qui ouvre l'accueil salue la personne.</summary>
        static List<ElementLibre> DispositionOrigine(Bloc bloc, bool ouvreAccueil)
        {
            if (bloc.Kind == TypesBloc.Banner)
            {
                return DispositionsOrigine.Banner(bloc);
            }

            return DispositionsOrigine.Hero(ouvreAccueil);
        }

        /// <summary>
        /// Faux pour un lien vers un contenu interdit à cette personne ou retiré depuis, et pour une image disparue.
        /// </summary>
        static bool AUnObjet(ElementLibre element)
        {
            bool lienPerdu = element.Action == ActionsElementLibre.Link && element.Link == "";
            bool imagePerdue = element.Kind == TypesElementLibre.Image && element.Image == "";

            return !lienPerdu && !imagePerdue;
        }

        // ---------- images et liens ----------
        string? Image(string reference)
        {
            if (reference.StartsWith("up:"))
            {
                string nom = reference["up:".Length..];

                return _vitrine.ImagePath(nom) is null ? null : $"/api/vitrine/images/{nom}?v=1";
            }

            if (reference.StartsWith("game:"))
            {
                var jeu = _jeuxParId.GetValueOrDefault(reference["game:".Length..]);

                return jeu is null ? null : ImageDuJeu(jeu);
            }

            int coupure = reference.IndexOf('/');

            if (!reference.StartsWith("share:") || coupure < 0)
            {
                return null;
            }

            return Fichier(reference["share:".Length..coupure], reference[(coupure + 1)..])?.Image;
        }

        static string? ImageDuJeu(InfosJeu jeu)
        {
            if (jeu.HasBackdrop)
            {
                return $"/api/games/{jeu.Id}/art/{ImagesJeu.Background}?v=1";
            }

            if (jeu.Shots > 0)
            {
                return $"/api/games/{jeu.Id}/art/{ImagesJeu.Shot(0)}?v=1";
            }

            return jeu.HasCover ? $"/api/games/{jeu.Id}/cover?v=1" : null;
        }

        /// <summary>Le lien, ou une chaîne vide s'il mène à un contenu que cette personne ne peut pas ouvrir.</summary>
        string Lien(string lien)
        {
            string id = lien[(lien.IndexOf(':') + 1)..];

            bool jeuInconnu = lien.StartsWith("game:") && !_jeuxParId.ContainsKey(id);
            bool repertoireFerme =
                lien.StartsWith("share:") && _repertoires.Value.All(repertoire => repertoire.Id != id.Split('/')[0]);
            bool annonceAbsente = lien.StartsWith("article:") && AnnonceVisible(id) is null;

            if (
                jeuInconnu
                || repertoireFerme
                || annonceAbsente
            )
            {
                return "";
            }

            return lien;
        }

        // ---------- éléments d'un bloc ----------
        IEnumerable<ElementAffiche> Elements(Bloc bloc)
        {
            if (bloc.Source == SourcesBloc.Manual)
            {
                return Choisis(bloc);
            }

            return bloc.Kind switch
            {
                TypesBloc.Hero => JeuxALaUne(bloc).Take(Nombre(bloc, 6)).Select(Jeu),
                TypesBloc.Games => JeuxDuBloc(bloc).Take(Nombre(bloc, 14)).Select(Jeu),
                TypesBloc.Emulators => _emulateurs.Select(Emulateur),
                TypesBloc.Shares => _repertoires.Value.Select(Repertoire),
                TypesBloc.Files => Dossier(bloc, _ => true),
                TypesBloc.Photos => Dossier(bloc, fichier => fichier.Type == TypesElement.Image),
                TypesBloc.Videos => Dossier(bloc, fichier => fichier.Type == TypesElement.Video),
                TypesBloc.News => Actualites().Take(Nombre(bloc, 6)).Select(Annonce),
                TypesBloc.Events => Evenements().Take(Nombre(bloc, 4)).Select(Annonce),
                _ => [],
            };
        }

        static int Nombre(Bloc bloc, int habituel)
        {
            return bloc.Limit > 0 ? bloc.Limit : habituel;
        }

        IEnumerable<ElementAffiche> Choisis(Bloc bloc)
        {
            var choisis = (bloc.Items ?? []).Select(Choisi).OfType<ElementAffiche>();

            return bloc.Kind switch
            {
                TypesBloc.Photos => choisis.Where(element => element.Image is not null),
                TypesBloc.Videos => choisis.Select(Video).OfType<ElementAffiche>(),
                _ => choisis,
            };
        }

        ElementAffiche? Choisi(ElementBloc choix)
        {
            var element = choix.Kind switch
            {
                TypesElementBloc.Game => _jeuxParId.GetValueOrDefault(choix.Id) is { } jeu ? Jeu(jeu) : null,
                TypesElementBloc.Emulator
                    when _emulateurs.FirstOrDefault(emulateurCourant => emulateurCourant.Id == choix.Id)
                        is { } emulateur => Emulateur(emulateur),
                TypesElementBloc.Emulator => null,
                TypesElementBloc.Share
                    when _repertoires.Value.FirstOrDefault(repertoireCourant => repertoireCourant.Id == choix.Id)
                        is { } repertoire => Repertoire(repertoire),
                TypesElementBloc.Share => null,
                TypesElementBloc.File => Fichier(choix.Id, choix.Path ?? ""),
                TypesElementBloc.Image when Image("up:" + choix.Id) is { } adresse => new(
                    choix.Kind,
                    choix.Id,
                    "",
                    Image: adresse
                ),
                TypesElementBloc.Image => null,
                _ => AnnonceVisible(choix.Id) is { } annonce ? Annonce(annonce) : null,
            };

            if (element is null)
            {
                return null;
            }

            return element with
            {
                Title = string.IsNullOrEmpty(choix.Title) ? element.Title : choix.Title,
                Text = string.IsNullOrEmpty(choix.Text) ? element.Text : choix.Text,
            };
        }

        /// <summary>Une vidéo d'un répertoire, ou la bande-annonce d'un jeu ; null pour tout le reste.</summary>
        ElementAffiche? Video(ElementAffiche element)
        {
            if (element.Kind != TypesElementBloc.Game)
            {
                return element.Type == TypesElement.Video ? element : null;
            }

            var jeu = _jeuxParId[element.Id];

            return jeu.HasVideo ? element with { Image = ImageDuJeu(jeu) } : null;
        }

        // ---------- jeux ----------
        IEnumerable<InfosJeu> DerniersAjouts => _jeux.OrderByDescending(jeu => jeu.Added);

        static bool AUnDecor(InfosJeu jeu)
        {
            return jeu.HasBackdrop || jeu.Shots > 0;
        }

        IEnumerable<InfosJeu> JeuxALaUne(Bloc bloc)
        {
            if (bloc.Source == SourcesBloc.Trends)
            {
                return _tendances.Value;
            }

            var ajoutsAvecDecor = DerniersAjouts.Where(AUnDecor);

            if (bloc.Source == SourcesBloc.New)
            {
                return ajoutsAvecDecor;
            }

            return _tendances
                .Value
                .Where(AUnDecor)
                .Take(3)
                .Concat(ajoutsAvecDecor)
                .DistinctBy(jeu => jeu.Id);
        }

        IEnumerable<InfosJeu> JeuxDuBloc(Bloc bloc)
        {
            var jeux = bloc.Source switch
            {
                SourcesBloc.Trends => _tendances.Value,
                SourcesBloc.Platform => DerniersAjouts.Where(jeu => jeu.Platform == bloc.Param),
                SourcesBloc.Emulator => DerniersAjouts.Where(jeu => jeu.EmulatorId == bloc.Param),
                SourcesBloc.Genre => DerniersAjouts.Where(jeu => EstDuGenre(jeu, bloc.Param)),
                SourcesBloc.Random => _jeux.OrderBy(jeu => TirageDuJour(jeu.Id, bloc.Id), StringComparer.Ordinal),
                _ => DerniersAjouts,
            };

            return bloc.Style switch
            {
                StylesBloc.Wide => jeux.Where(AUnDecor),
                StylesBloc.Deck => jeux.Where(jeu => jeu.HasCover),
                _ => jeux,
            };
        }

        static bool EstDuGenre(InfosJeu jeu, string genre)
        {
            var genres = (jeu.Genre ?? "").Split(';', StringSplitOptions.TrimEntries);

            return genres.Contains(genre, StringComparer.CurrentCultureIgnoreCase);
        }

        /// <summary>Clé de tri qui change une fois par jour, la même pour tout le monde.</summary>
        static string TirageDuJour(string idJeu, string idBloc)
        {
            string graine = idJeu + DateTime.Today.ToString("yyyyMMdd") + idBloc;

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(graine)));
        }

        static ElementAffiche Jeu(InfosJeu jeu)
        {
            return new(TypesElementBloc.Game, jeu.Id, jeu.Title);
        }

        static ElementAffiche Emulateur(InfosEmulateur emulateur)
        {
            return new(TypesElementBloc.Emulator, emulateur.Id, emulateur.Title, Size: emulateur.Size);
        }

        // ---------- répertoires et fichiers ----------
        static ElementAffiche Repertoire(InfosRepertoire repertoire)
        {
            string? image =
                repertoire.Preview.Count > 0 ? AdresseMiniature(repertoire.Id, repertoire.Preview[0]) : null;

            return new(
                TypesElementBloc.Share,
                repertoire.Id,
                repertoire.Name,
                repertoire.Description,
                image,
                Type: repertoire.Kind,
                Size: Math.Max(0, repertoire.Files),
                Look: repertoire.Look
            );
        }

        static string AdresseMiniature(string idRepertoire, string chemin)
        {
            return $"/api/shares/{idRepertoire}/thumb?path={Uri.EscapeDataString(chemin)}";
        }

        IEnumerable<ElementAffiche> Dossier(Bloc bloc, Func<ElementRepertoire, bool> aGarder)
        {
            int coupure = bloc.Param.IndexOf('/');
            string idRepertoire = coupure < 0 ? bloc.Param : bloc.Param[..coupure];
            string chemin = coupure < 0 ? "" : bloc.Param[(coupure + 1)..];

            if (idRepertoire == "")
            {
                return [];
            }

            try
            {
                return _vitrine
                    ._partages
                    .Open(idRepertoire, _identite, chemin)
                    .Items
                    .Where(aGarder)
                    .OrderByDescending(fichier => fichier.Date)
                    .Take(Nombre(bloc, 12))
                    .Select(fichier => FichierPartage(idRepertoire, fichier))
                    .ToList();
            }
            catch (RefusException)
            {
                return [];
            }
        }

        /// <summary>Null si le fichier a été retiré, ou si le répertoire est réservé à d'autres.</summary>
        ElementAffiche? Fichier(string idRepertoire, string chemin)
        {
            try
            {
                return FichierPartage(idRepertoire, _vitrine._partages.One(idRepertoire, _identite, chemin));
            }
            catch (RefusException)
            {
                return null;
            }
        }

        ElementAffiche FichierPartage(string idRepertoire, ElementRepertoire fichier)
        {
            string? image;

            if (fichier.HasThumb)
            {
                image = $"{AdresseMiniature(idRepertoire, fichier.Path)}&v={fichier.Stamp}";
            }
            else
            {
                image = null;
            }

            return new(
                TypesElementBloc.File,
                idRepertoire,
                fichier.Title ?? fichier.Name,
                Image: image,
                Path: fichier.Path,
                Type: fichier.Type,
                Size: fichier.Size,
                Date: fichier.Date,
                Look: Objet(_vitrine._partages.Find(idRepertoire, _identite), fichier)
            );
        }

        /// <summary>Objet en 3D qui représente un fichier, selon le répertoire où il est rangé.</summary>
        static string Objet(RepertoirePartage repertoire, ElementRepertoire fichier)
        {
            if (fichier.Type == TypesElement.Image)
            {
                return "photo";
            }

            if (repertoire.Kind == TypesRepertoire.Games)
            {
                return ApparencesRepertoire.Box;
            }

            return fichier.Type switch
            {
                TypesElement.Folder when fichier.HasThumb && repertoire.Kind == TypesRepertoire.Videos =>
                    repertoire.Look,
                TypesElement.Folder => ApparencesRepertoire.Binder,
                TypesElement.Video when repertoire.Kind == TypesRepertoire.Videos => repertoire.Look,
                TypesElement.Video => ApparencesRepertoire.Dvd,
                TypesElement.Audio when repertoire.Kind == TypesRepertoire.Music => repertoire.Look,
                TypesElement.Audio => ApparencesRepertoire.Cd,
                _ => "doc",
            };
        }

        // ---------- annonces ----------
        /// <summary>Un événement est annoncé à l'avance ; une actualité attend sa date de parution.</summary>
        bool EstParue(Article annonce)
        {
            return annonce.Kind == TypesElementBloc.Event || annonce.Date <= _maintenant;
        }

        Article? AnnonceVisible(string id)
        {
            return _vitrine._donnees.Articles.FirstOrDefault(annonce => annonce.Id == id && EstParue(annonce));
        }

        IEnumerable<Article> Actualites()
        {
            return _vitrine
                ._donnees.Articles
                .Where(annonce => annonce.Kind == TypesElementBloc.News && EstParue(annonce))
                .OrderByDescending(annonce => annonce.Pinned)
                .ThenByDescending(annonce => annonce.Date);
        }

        /// <summary>Sans date de fin, un événement reste affiché pendant une journée.</summary>
        IEnumerable<Article> Evenements()
        {
            return _vitrine
                ._donnees.Articles
                .Where(annonce =>
                    annonce.Kind == TypesElementBloc.Event && (annonce.End ?? annonce.Date.AddDays(1)) > _maintenant
                )
                .OrderByDescending(annonce => annonce.Pinned)
                .ThenBy(annonce => annonce.Date);
        }

        ElementAffiche Annonce(Article annonce)
        {
            return new(
                annonce.Kind,
                annonce.Id,
                annonce.Title,
                annonce.Text,
                Image(annonce.Image),
                Lien(annonce.Link),
                annonce.Button,
                Date: annonce.Date,
                End: annonce.End,
                Pinned: annonce.Pinned
            );
        }
    }
}
