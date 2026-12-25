using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>Contenu d'un répertoire ou d'un de ses dossiers.</summary>
/// <param name="simple">Montre les fichiers, même si le répertoire a un émulateur.</param>
sealed class PageRepertoire(Bureau bureau, string id, string chemin = "", bool simple = false) : Page(bureau)
{
    ContenuRepertoire? _dossier;
    string _erreur = "";
    int _version;
    DateTime _suivant;
    readonly TextBlock _progression = Ui.Text("", 15, Ui.Mut, true);
    CancellationTokenSource? _copie;
    public override string Section => "shares";

    protected override string Key() => $"{_version}{_erreur}{_dossier is null && S.Online}{_copie is not null}";

    /// <summary>
    /// Seuls ces types s'ouvrent d'un clic. Un programme ou un script venu d'un répertoire n'est jamais lancé.
    /// </summary>
    internal static readonly HashSet<string> Opens =
    [
        ".mp4",
        ".m4v",
        ".webm",
        ".mkv",
        ".avi",
        ".mov",
        ".wmv",
        ".mpg",
        ".mpeg",
        ".mp3",
        ".flac",
        ".wav",
        ".ogg",
        ".opus",
        ".m4a",
        ".aac",
        ".wma",
        ".pdf",
        ".txt",
        ".gif",
        ".bmp",
    ];

    protected override void Tick()
    {
        if (!S.Online || DateTime.UtcNow < _suivant)
        {
            return;
        }

        _suivant = DateTime.UtcNow.AddSeconds(30);
        Charger();
    }

    async void Charger()
    {
        try
        {
            var contenu = await S.Server.ShareItemsAsync(id, chemin);

            if (
                _dossier is null
                || !_dossier.Items.SequenceEqual(contenu.Items)
                || Droits(_dossier.Share) != Droits(contenu.Share)
            )
            {
                _dossier = contenu;
                _version++;
            }

            _erreur = "";
        }
        catch (Exception erreur)
        {
            _erreur = Bureau.Explain(erreur);
        }

        Update();
    }

    /// <summary>
    /// Droits dans ce dossier. Un serveur plus ancien dit seulement si l'on peut y ajouter des fichiers.
    /// </summary>
    static DroitsDossier Droits(InfosRepertoire repertoire)
    {
        if (repertoire.Rights is not null)
        {
            return repertoire.Rights;
        }

        if (repertoire.CanWrite)
        {
            return DroitsDossier.Ecriture;
        }

        return DroitsDossier.Lecture;
    }

    void Recharger()
    {
        _suivant = default;
        Tick();
    }

    protected override Control Build()
    {
        Ambiance.Rest();
        (_progression.Parent as Panel)?.Children.Remove(_progression);
        var retour = Ui.Row(12, Glass("Retour", Shell.Back));

        if (_dossier is not { } contenu)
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

            return Ui.Column(30, retour, Ui.Text(message, 16, Ui.Mut));
        }

        var repertoire = contenu.Share;

        var droits = Droits(repertoire);

        if (droits.CreateFiles && _copie is null)
        {
            retour.Children.Add(Ui.Button("Ajouter des fichiers", ChoisirFichiers, true));
        }

        if (droits.CreateFolders && _copie is null)
        {
            retour.Children.Add(NouveauDossier());
        }

        if (_copie is not null)
        {
            retour.Children.Add(Ui.Button("Interrompre", () => _copie?.Cancel()));
        }

        _progression.VerticalAlignment = VerticalAlignment.Center;
        retour.Children.Add(_progression);

        var corps = Ui.Column(
            34,
            retour,
            Ui.Column(
                8,
                Ui.Title(chemin == "" ? repertoire.Name : chemin.Split('/')[^1], 50),
                Ui.Text(
                    chemin == "" ? repertoire.Description : $"{repertoire.Name} / {chemin.Replace("/", " / ")}",
                    16,
                    Ui.Mut
                )
            )
        );

        List<ElementRepertoire> pellicule;

        if (repertoire.Look == ApparencesRepertoire.Film)
        {
            pellicule = contenu.Items.Where(element => element.Type == TypesElement.Image).ToList();
        }
        else
        {
            pellicule = [];
        }

        var reste = contenu.Items.Where(element => !pellicule.Contains(element)).ToList();

        if (reste.Count > 0)
        {
            corps.Children.Add(
                new Etagere(
                    reste.Select(element =>
                    {
                        var taille = element.Type == TypesElement.Folder ? null : Ui.Size(element.Size);

                        var note = string.Join(
                            ", ",
                            new[] { element.Year, taille }.Where(valeur => valeur is not null)
                        );

                        if (note == "")
                        {
                            note = "Dossier";
                        }

                        return Menu(
                            new LauncherClient.VignetteJeu(
                                ObjetsRepertoires.For(S, repertoire, element, LauncherClient.VignetteJeu.U),
                                ObjetsRepertoires.Title(element),
                                note,
                                Ui.Mut,
                                () => Ouvrir(element)
                            ),
                            element
                        );
                    }),
                    true
                )
            );
        }

        if (pellicule.Count > 0)
        {
            var bande = new BandePellicule(
                pellicule.Select<ElementRepertoire, (Task<Bitmap?>, string, Action?)>(element =>
                    (S.ShareThumb(id, element.Path, element.Stamp, 640), element.Name, () => Ouvrir(element))
                )
            );

            foreach (var (bouton, element) in bande.Children.OfType<Button>().Zip(pellicule))
            {
                Menu(bouton, element);
            }

            corps.Children.Add(bande);
        }

        if (contenu.Items.Count == 0)
        {
            string message;

            if (droits.CreateFiles)
            {
                message =
                    "Ce dossier est vide. Glissez-y des fichiers, ou utilisez le bouton « Ajouter des fichiers ».";
            }
            else
            {
                message = "Ce dossier est vide.";
            }

            corps.Children.Add(Ui.Text(message, 16, Ui.Mut));
        }

        if (contenu.Truncated)
        {
            corps.Children.Add(Ui.Text("Seuls les 5 000 premiers éléments sont affichés.", 15, Ui.Mut));
        }

        DragDrop.SetAllowDrop(this, droits.CreateFiles);

        if (droits.CreateFiles)
        {

            AddHandler(DragDrop.DragOverEvent, (_, evenement) =>
            {
                evenement.DragEffects = DragDropEffects.None;

                if (evenement.DataTransfer.Contains(DataFormat.File))
                {
                    evenement.DragEffects = DragDropEffects.Copy;
                }
            });

            if (!_depotEnCours)
            {
                _depotEnCours = true;

                AddHandler(DragDrop.DropEvent, (_, evenement) =>
                    Envoyer(evenement.DataTransfer.TryGetFiles()?.OfType<IStorageFile>())
                );
            }
        }

        return corps;
    }

    bool _depotEnCours;

    static TextBox ChampNom(string texte, string invitation)
    {
        return new TextBox
        {
            Text = texte,
            PlaceholderText = invitation,
            Width = 260,
            MinHeight = 48,
            MaxLength = 150,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
    }

    Control NouveauDossier()
    {
        var nom = ChampNom("", "Nom du dossier");
        var bouton = Ui.Button("Nouveau dossier", () => { });
        var volet = new Flyout();

        void Creer()
        {
            volet.Hide();

            Shell.Run(async () =>
            {
                await S.Server.NewShareFolderAsync(id, chemin, nom.Text ?? "");
                Recharger();
            });
        }

        nom.KeyDown += (_, evenement) =>
        {
            if (evenement.Key == Avalonia.Input.Key.Enter)
            {
                Creer();
            }
        };

        volet.Content = Ui.Row(10, nom, Ui.Button("Créer", Creer, true));
        volet.Opened += (_, _) => nom.Focus();
        bouton.Flyout = volet;
        return bouton;
    }

    Control Menu(Button bouton, ElementRepertoire element)
    {
        MenuItem EntreeDeMenu(string texte, Action action)
        {
            var entree = new MenuItem { Header = texte };
            entree.Click += (_, _) => action();
            return entree;
        }

        var estDossier = element.Type == TypesElement.Folder;
        var droits = Droits(_dossier!.Share);
        var peutRenommer = droits.EditFiles;
        var peutSupprimer = droits.DeleteFiles;
        var telecharger = "Télécharger";

        if (estDossier)
        {
            peutRenommer = droits.EditFolders;
            peutSupprimer = droits.DeleteFolders;
            telecharger = "Télécharger en .zip";
        }

        var entrees = new List<MenuItem>
        {
            EntreeDeMenu("Ouvrir", () => Ouvrir(element)),
            EntreeDeMenu(telecharger, () => Copier(element, false)),
        };

        if (peutRenommer)
        {
            entrees.Add(EntreeDeMenu("Renommer…", () => Renommer(bouton, element)));
        }

        if (peutSupprimer)
        {
            entrees.Add(EntreeDeMenu("Supprimer…", () => Supprimer(bouton, element)));
        }

        bouton.ContextMenu = new ContextMenu { ItemsSource = entrees };

        return bouton;
    }

    void Renommer(Button bouton, ElementRepertoire element)
    {
        var nom = ChampNom(element.Name, "Nouveau nom");
        var volet = new Flyout();

        void Valider()
        {
            volet.Hide();

            Shell.Run(async () =>
            {
                await S.Server.RenameShareItemAsync(id, element.Path, nom.Text ?? "");
                Recharger();
            });
        }

        nom.KeyDown += (_, evenement) =>
        {
            if (evenement.Key == Avalonia.Input.Key.Enter)
            {
                Valider();
            }
        };

        volet.Content = Ui.Row(10, nom, Ui.Button("Renommer", Valider, true));
        volet.Opened += (_, _) => nom.Focus();
        volet.ShowAt(bouton);
    }

    /// <summary>La suppression est définitive : elle demande toujours une confirmation.</summary>
    void Supprimer(Button bouton, ElementRepertoire element)
    {
        var volet = new Flyout();

        void Valider()
        {
            volet.Hide();

            Shell.Run(async () =>
            {
                await S.Server.DeleteShareItemAsync(id, element.Path);
                Shell.Notify($"{element.Name} a été supprimé.");
                Recharger();
            });
        }

        volet.Content = Ui.Column(
            14,
            Ui.Text($"Supprimer « {element.Name} » du serveur ? Ce sera définitif.", 16),
            Ui.Row(10, Ui.Button("Supprimer", Valider, true), Ui.Button("Annuler", volet.Hide))
        );

        volet.ShowAt(bouton);
    }

    void Ouvrir(ElementRepertoire element)
    {
        if (
            !simple
            && chemin == ""
            && _dossier!.Share.Player != ""
            && element.Type != TypesElement.Image
        )
        {
            Shell.Go(new PageJeuRepertoire(Shell, _dossier.Share, element));
            return;
        }

        if (element.Type == TypesElement.Folder)
        {
            Shell.Go(new PageRepertoire(Shell, id, element.Path, simple));
            return;
        }

        if (element is { Type: TypesElement.Image, HasThumb: true })
        {
            var tous = _dossier!
                .Items.Where(elementCourant => elementCourant is { Type: TypesElement.Image, HasThumb: true })
                .ToList();

            Shell.ShowImages(
                [
                    .. tous.Select(elementCourant =>
                        (Func<Task<Bitmap?>>)(() => S.ShareThumb(id, elementCourant.Path, elementCourant.Stamp, 1600))
                    ),
                ],
                tous.FindIndex(elementCourant => elementCourant.Path == element.Path)
            );

            return;
        }

        Copier(element, Opens.Contains(Path.GetExtension(element.Name).ToLowerInvariant()));
    }

    /// <summary>Copie un fichier sur ce PC, puis l'ouvre ou le montre dans l'Explorateur.</summary>
    void Copier(ElementRepertoire element, bool ouvrir)
    {
        if (_copie is not null)
        {
            Shell.Notify("Une copie est déjà en cours.");
            return;
        }

        Occuper(async annulation =>
        {
            var affiches = DateTime.MinValue;

            var progression = new Progress<long>(octets =>
            {
                if (_copie is null || DateTime.UtcNow - affiches < TimeSpan.FromMilliseconds(200))
                {
                    return;
                }

                affiches = DateTime.UtcNow;
                _progression.Text =
                    $"{element.Name} : {Ui.Size(octets)}{(element.Size > 0 ? $" sur {Ui.Size(element.Size)}" : "")}";
            });

            var dossier = S.Settings.Paths.ForItem(element.Type);
            var fichier = await S.Server.DownloadShareAsync(id, element, dossier, progression, annulation);

            if (ouvrir)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(fichier) { UseShellExecute = true })?.Dispose();
                    return;
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    // aucun programme pour ce type : on montre le fichier
                }
            }

            Process.Start("explorer.exe", $"/select,\"{fichier}\"").Dispose();
            Shell.Notify($"Fichier copié dans {dossier}.");
        });
    }

    async void ChoisirFichiers()
    {
        if (TopLevel.GetTopLevel(this) is not { } haut)
        {
            return;
        }

        Envoyer(
            await haut.StorageProvider.OpenFilePickerAsync(
                new() { Title = "Ajouter des fichiers", AllowMultiple = true }
            )
        );
    }

    void Envoyer(IEnumerable<IStorageFile>? fichiers)
    {
        var liste = fichiers?.Select(fichier => fichier.TryGetLocalPath()).OfType<string>().ToList() ?? [];

        if (liste.Count == 0 || _copie is not null)
        {
            return;
        }

        Occuper(async annulation =>
        {
            foreach (var (fichier, rang) in liste.Select((valeur, rangCourant) => (x: valeur, rangCourant + 1)))
            {
                _progression.Text = $"Envoi de {Path.GetFileName(fichier)} ({rang} sur {liste.Count})…";
                await S.Server.UploadShareAsync(id, chemin, fichier, annulation);
            }

            Shell.Notify(liste.Count == 1 ? "Fichier ajouté." : $"{liste.Count} fichiers ajoutés.");
        });
    }

    void Occuper(Func<CancellationToken, Task> travail) =>
        Shell.Run(async () =>
        {
            _copie = new();
            Update();

            try
            {
                await travail(_copie.Token);
            }
            catch (OperationCanceledException)
            {
                Shell.Notify("Copie interrompue.");
            }
            finally
            {
                _copie.Dispose();
                _copie = null;
                _progression.Text = "";
                Update();
                Recharger();
            }
        });
}
