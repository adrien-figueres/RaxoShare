using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>Tous les répertoires ouverts à cette personne.</summary>
sealed class PageRepertoires(Bureau bureau) : Page(bureau)
{
    List<InfosRepertoire>? _liste;

    string _etat = "";
    string _erreur = "";

    DateTime _suivant;
    public override string Section => "shares";

    protected override string Key() => _etat + _erreur + S.Online;

    protected override void Tick()
    {
        if (!S.Online || DateTime.UtcNow < _suivant)
        {
            return;
        }

        _suivant = DateTime.UtcNow.AddSeconds(20);
        Charger();
    }

    async void Charger()
    {
        try
        {
            _liste = await S.Server.SharesAsync();

            var etats = _liste.Select(repertoire =>
                $"{repertoire.Id}{repertoire.Name}{repertoire.Description}{repertoire.Look}{repertoire.Library}{repertoire.Files}{repertoire.Size}{string.Join(',', repertoire.Preview)}"
            );

            _erreur = "";
            _etat = string.Join('|', etats) + _liste.Count;

            if (_liste.Any(repertoire => repertoire.Files < 0))
            {
                _suivant = DateTime.UtcNow.AddSeconds(3); // le serveur compte encore
            }
        }
        catch (Exception erreur)
        {
            _erreur = Bureau.Explain(erreur);
        }

        Update();
    }

    protected override Control Build()
    {
        Ambiance.Rest();

        var corps = Ui.Column(
            34,
            Ui.Column(
                12,
                Ui.Title("Dossiers partagés", 50),
                Ui.Text("Jeux, photos, vidéos, musique et fichiers partagés sur ce serveur.", 16, Ui.Mut)
            )
        );

        if (_liste is null)
        {
            string message;

            if (_erreur != "")
            {
                message = _erreur;
            }
            else if (S.Online)
            {
                message = "Chargement…";
            }
            else
            {
                message = S.OfflineText;
            }

            corps.Children.Add(Ui.Text(message, 16, Ui.Mut));
        }
        else if (_liste.Count == 0)
        {
            string message;

            if (Roles.AtLeast(S.Me?.Role, Roles.Founder))
            {
                message =
                    "Aucun dossier pour l'instant. Partagez le premier dans le backoffice, page « Dossiers et fichiers partagés ».";
            }
            else
            {
                message = "Aucun dossier n'est partagé avec vous pour l'instant.";
            }

            corps.Children.Add(Ui.Text(message, 16));
        }
        else
        {
            var ajoutes = _liste.Where(repertoire => !repertoire.Library).ToList();
            var fixes = _liste.Where(repertoire => repertoire.Library).ToList();

            // Un serveur plus ancien ne distingue pas les deux : une seule liste, sans titre.
            if (ajoutes.Count == 0 || fixes.Count == 0)
            {
                corps.Children.Add(new GrilleCartes(420, _liste.Select(Carte), 26));
            }
            else
            {
                corps.Children.Add(Partie("Dossiers partagés avec vous", ajoutes));
                corps.Children.Add(Partie("Dossiers de RaxoShare", fixes));
            }
        }

        return corps;
    }

    Control Partie(string titre, List<InfosRepertoire> repertoires)
    {
        return Ui.Column(18, Ui.Title(titre, 30), new GrilleCartes(420, repertoires.Select(Carte), 26));
    }

    Control Carte(InfosRepertoire repertoire)
    {
        Task<Bitmap?> Apercu(int i)
        {
            if (i < repertoire.Preview.Count)
            {
                return S.ShareThumb(repertoire.Id, repertoire.Preview[i], "", 320);
            }

            return Task.FromResult<Bitmap?>(null);
        }

        Control presentation;
        var boites = new List<Boite3D>();

        if (repertoire.Look == ApparencesRepertoire.Film)
        {
            presentation = new Viewbox
            {
                Height = 190,
                Child = new BandePellicule(
                    Enumerable.Range(0, 3).Select(i => (Apercu(i), repertoire.Name, (Action?)null)),
                    false
                ),
                IsHitTestVisible = false,
            };
        }
        else
        {
            var trois = new Panel { Width = 330, Height = 200 };

            for (var i = 0; i < 3; i++)
            {
                Task<Bitmap?>? apercu;

                if (repertoire.Kind is TypesRepertoire.Videos or TypesRepertoire.Games && i < repertoire.Preview.Count)
                {
                    apercu = Apercu(i);
                }
                else
                {
                    apercu = null;
                }

                var boite = ObjetsRepertoires.Make(repertoire.Look, repertoire.Name, .92, apercu);

                boite.Turn(
                    i switch
                    {
                        0 => 38,
                        1 => 20,
                        _ => -26,
                    },
                    true
                );

                boite.HorizontalAlignment = i switch
                {
                    0 => HorizontalAlignment.Left,
                    1 => HorizontalAlignment.Center,
                    _ => HorizontalAlignment.Right,
                };

                boite.VerticalAlignment = VerticalAlignment.Center;
                boite.ZIndex = i == 1 ? 1 : 0;
                trois.Children.Add(boite);
                boites.Add(boite);
            }

            presentation = trois;
        }

        presentation.HorizontalAlignment = HorizontalAlignment.Center;
        presentation.VerticalAlignment = VerticalAlignment.Center;
        var teinte = ObjetsRepertoires.Hue(repertoire.Kind);

        var scene = new Border
        {
            Height = 236,
            Child = presentation,
            Background = new LinearGradientBrush
            {
                StartPoint = new(0, 0, RelativeUnit.Relative),
                EndPoint = new(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new(Ambiance.Oklch(.52, .15, teinte), 0),
                    new(Ambiance.Oklch(.36, .12, teinte + 36), 1),
                },
            },
        };

        string contenu;

        if (repertoire.Files < 0)
        {
            contenu = "Calcul de la taille…";
        }
        else
        {
            contenu = $"{Ui.Plural(repertoire.Files, "fichier", "fichiers")}, {Ui.Size(repertoire.Size)}";
        }

        var texte = Ui.Column(
            6,
            Ui.Title(repertoire.Name, 25),
            repertoire.Description == "" ? null : Ui.Text(repertoire.Description, 15, Ui.Mut),
            Ui.Text(contenu, 15, Ui.Mut, true)
        );

        texte.Margin = new(28, 22, 28, 26);

        var bouton = VisuelsJeu.Bare(
            new Border
            {
                CornerRadius = Ui.R(28),
                ClipToBounds = true,
                Background = Ui.Panel,
                Child = Ui.Column(0, scene, texte),
            },
            () => Shell.Go(new PageRepertoire(Shell, repertoire.Id)),
            repertoire.Name
        );

        bouton.HorizontalAlignment = HorizontalAlignment.Stretch;
        bouton.VerticalAlignment = VerticalAlignment.Top;
        bouton.HorizontalContentAlignment = HorizontalAlignment.Stretch;

        if (boites.Count == 3)
        {
            boites[1].Follow(bouton, .6);
        }

        return bouton;
    }
}
