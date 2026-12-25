using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using RaxoShare.Network.Client.ImportRomStation;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Rubrique « Import RomStation » : jeux téléchargés par RomStation, ajout de jeux et émulateurs de ce PC.
/// </summary>
sealed class PageImport : Page
{
    readonly AtelierImport _atelier;
    readonly TextBlock _etat = Ui.Text("", 16);
    readonly ProgressBar _barre = new() { Maximum = 100 };

    public PageImport(Bureau bureau, AtelierImport atelier)
        : base(bureau)
    {
        _atelier = atelier;
        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragOverHandler(this, SurSurvol);
        DragDrop.AddDropHandler(this, SurDepot);
    }

    public override string Section => "romstation";

    protected override string Key()
    {
        return _atelier.Empreinte() + ThemeLauncher.Current.Id;
    }

    protected override void Tick()
    {
        _etat.Text = _atelier.Etat;
        _barre.IsIndeterminate = _atelier.Avancement is null;
        _barre.Value = _atelier.Avancement ?? 0;
    }

    // ---------- contenu ----------
    protected override Control Build()
    {
        Ambiance.Rest();
        Detacher(_etat);
        Detacher(_barre);

        List<Emulateur> emulateurs;
        List<JeuEnAttente> attente;

        try
        {
            emulateurs = _atelier.Emulateurs();
            attente = _atelier.JeuxEnAttente();
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return Ui.Column(24, Ui.Title("Import RomStation", 50), Ui.Text(erreur.Message, 16, Ui.Bad));
        }

        var entete = Ui.Column(
            12,
            Ui.Title("Import RomStation", 50),
            Ui.Text(
                "Range les jeux dans le bon émulateur, puis les ajoute à LaunchBox et à la bibliothèque RaxoShare. "
                    + "Les émulateurs installés dans RomStation sont importés automatiquement.",
                16,
                Ui.Mut
            )
        );

        return Ui.Column(
            Between,
            entete,
            CarteEtat(),
            new CarteImportAutomatique(Shell, _atelier),
            Attente(attente),
            ZoneDepot(),
            Emulateurs(emulateurs)
        );
    }

    static void Detacher(Control controle)
    {
        (controle.Parent as Panel)?.Children.Remove(controle);
    }

    /// <summary>Travail en cours ou dernier résultat ; rien au premier affichage.</summary>
    Control? CarteEtat()
    {
        if (_atelier.Etat == "")
        {
            return null;
        }

        _barre.IsVisible = _atelier.Occupe;

        return Ui.Card(Ui.Column(14, _etat, _barre), 24);
    }

    Control Attente(List<JeuEnAttente> jeux)
    {
        if (jeux.Count == 0)
        {
            var texte = Ui.Text(
                "Aucun jeu en attente. Ceux que vous téléchargez dans RomStation apparaissent ici.",
                16,
                Ui.Mut
            );

            return Part("Téléchargés par RomStation", Ui.Column(18, texte, Ui.Row(0, BoutonImport())));
        }

        var vignettes = jeux.Select(Vignette);

        return Ui.Column(24, Shelf("Téléchargés par RomStation", vignettes), Ui.Row(0, BoutonImport()));
    }

    Control Vignette(JeuEnAttente jeu)
    {
        var boite = new Boite3D(
            Boitier.For(null),
            LauncherClient.VignetteJeu.U,
            jeu.Titre,
            LireImage(jeu.Jaquette),
            null,
            null
        );

        return new VignetteJeu(boite, jeu.Titre, Ui.Size(jeu.Taille), Ui.Mut, () => Reconnaitre(jeu.Fichiers, null, jeu));
    }

    static Task<Bitmap?> LireImage(string? fichier)
    {
        return Task.Run(() =>
        {
            if (fichier is null)
            {
                return null;
            }

            try
            {
                return new Bitmap(fichier);
            }
            catch (Exception)
            {
                return null; // image abîmée ou déjà supprimée : la boîte affiche le titre
            }
        });
    }

    Button BoutonImport()
    {
        const string Texte = "Tout importer maintenant";
        Button bouton;

        if (FichesLaunchBox.EstOuvert())
        {
            bouton = ElementsForum.Confirm(Texte, "LaunchBox sera fermé pendant l'import, puis rouvert.", Importer);
        }
        else
        {
            bouton = Ui.Button(Texte, Importer, _atelier.ImportNecessaire);
        }

        bouton.IsEnabled = !_atelier.Occupe;

        return bouton;
    }

    Control ZoneDepot()
    {
        var titre = Ui.Title("Déposez vos jeux ici");
        titre.HorizontalAlignment = HorizontalAlignment.Center;

        var explication = Ui.Text(
            "La console est reconnue automatiquement. Vous pouvez aussi les déposer sur un émulateur.",
            16,
            Ui.Mut
        );

        explication.HorizontalAlignment = HorizontalAlignment.Center;

        var boutons = Ui.Row(
            12,
            Ui.Button("Choisir des fichiers", ChoisirFichiers, true),
            Ui.Button("Choisir un dossier", ChoisirDossier)
        );

        boutons.HorizontalAlignment = HorizontalAlignment.Center;
        boutons.IsEnabled = !_atelier.Occupe;

        var contour = new Avalonia.Controls.Shapes.Rectangle
        {
            Stroke = Ui.Acc,
            StrokeThickness = 2,
            StrokeDashArray = [5, 4],
            RadiusX = Ui.R(26).TopLeft,
            RadiusY = Ui.R(26).TopLeft,
            Fill = Ui.Panel,
        };

        var contenu = Ui.Column(16, titre, explication, boutons);
        contenu.Margin = new(30, 40);

        return new Panel { Children = { contour, contenu } };
    }

    Control Emulateurs(List<Emulateur> emulateurs)
    {
        var cartes = emulateurs.Select(emulateur => new CarteEmulateurImport(
            _atelier,
            emulateur,
            () => Shell.Go(new PageEmulateurImport(Shell, _atelier, emulateur)),
            () => Retirer(emulateur)
        ));

        var ajouter = Ui.Button("Ajouter un émulateur", ChoisirEmulateur);
        ajouter.IsEnabled = !_atelier.Occupe;

        return Part("Émulateurs de ce PC", Ui.Column(24, Ui.Row(0, ajouter), new GrilleCartes(330, cartes)));
    }

    // ---------- actions ----------
    void Importer()
    {
        Shell.Run(async () =>
        {
            var import = _atelier.ImporterAsync();
            Update();
            await import;
            Annoncer();
        });
    }

    void Retirer(Emulateur emulateur)
    {
        Shell.Run(() =>
        {
            _atelier.Retirer(emulateur);
            Update();

            return Task.CompletedTask;
        });
    }

    /// <summary>origine : le téléchargement RomStation d'où viennent ces fichiers, ou null.</summary>
    void Reconnaitre(IEnumerable<string> fichiers, Emulateur? emulateur, JeuEnAttente? origine)
    {
        Shell.Run(async () =>
        {
            var detection = _atelier.DetecterAsync(fichiers);
            Update();
            var jeux = await detection;
            Update();

            if (jeux.Count > 0)
            {
                Shell.Go(new PageRangerJeux(Shell, _atelier, jeux, emulateur, origine));
            }
        });
    }

    void OuvrirNouvelEmulateur(string programme)
    {
        Shell.Run(async () =>
        {
            var catalogue = await _atelier.CatalogueAsync();
            var nouveau = _atelier.Preparer(programme, catalogue);
            Shell.Go(new PageEmulateurImport(Shell, _atelier, nouveau, catalogue));
        });
    }

    /// <summary>Le résultat complet est en haut de la page ; un message le résume où que l'on soit.</summary>
    void Annoncer()
    {
        Update();
        Shell.Notify(_atelier.Etat.Split('\n')[0]);
    }

    // ---------- choix et dépôt ----------
    async void ChoisirFichiers()
    {
        var choisis = await TopLevel
            .GetTopLevel(this)!
            .StorageProvider.OpenFilePickerAsync(new() { Title = "Choisir des jeux", AllowMultiple = true });

        OuvrirChoix(choisis);
    }

    async void ChoisirDossier()
    {
        var choisis = await TopLevel
            .GetTopLevel(this)!
            .StorageProvider.OpenFolderPickerAsync(new() { Title = "Choisir le dossier du jeu", AllowMultiple = true });

        OuvrirChoix(choisis);
    }

    void OuvrirChoix(IEnumerable<IStorageItem> choisis)
    {
        var chemins = CheminsDe(choisis);

        if (chemins.Count > 0)
        {
            Reconnaitre(chemins, null, null);
        }
    }

    async void ChoisirEmulateur()
    {
        var fournisseur = TopLevel.GetTopLevel(this)!.StorageProvider;

        var choisis = await fournisseur.OpenFilePickerAsync(
            new()
            {
                Title = "Choisir le programme de l'émulateur",
                FileTypeFilter = [new FilePickerFileType("Programmes") { Patterns = ["*.exe"] }],
                SuggestedStartLocation = await fournisseur.TryGetFolderFromPathAsync(_atelier.Dossiers.Emulateurs),
            }
        );

        if (CheminsDe(choisis) is [var programme])
        {
            OuvrirNouvelEmulateur(programme);
        }
    }

    static List<string> CheminsDe(IEnumerable<IStorageItem> elements)
    {
        return elements
            .Select(element => element.TryGetLocalPath())
            .OfType<string>()
            .ToList();
    }

    void SurSurvol(object? source, DragEventArgs evenement)
    {
        evenement.DragEffects = DragDropEffects.None;

        if (!_atelier.Occupe && evenement.DataTransfer.Contains(DataFormat.File))
        {
            evenement.DragEffects = DragDropEffects.Copy;
        }

        evenement.Handled = true;
    }

    void SurDepot(object? source, DragEventArgs evenement)
    {
        var chemins = CheminsDe(evenement.DataTransfer.TryGetFiles() ?? []);

        if (chemins.Count == 0)
        {
            return;
        }

        if (chemins is [var programme] && programme.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            OuvrirNouvelEmulateur(programme);
            return;
        }

        var carte = (evenement.Source as Visual)
            ?.GetSelfAndVisualAncestors()
            .OfType<CarteEmulateurImport>()
            .FirstOrDefault();

        Reconnaitre(chemins, carte?.Emulateur, null);
    }
}
