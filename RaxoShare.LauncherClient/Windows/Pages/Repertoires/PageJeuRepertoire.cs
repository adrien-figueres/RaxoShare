using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Jeu DOS ou d'arcade d'un répertoire : copie sur ce PC, puis lancement avec l'émulateur du serveur.
/// </summary>
sealed class PageJeuRepertoire(Bureau bureau, InfosRepertoire partage, ElementRepertoire element) : Page(bureau)
{
    readonly string _id = LanceurEmulateurs.Key(partage.Id, element.Path);
    readonly TextBlock _progression = Ui.Text("", 15, Ui.Mut, true);

    readonly ProgressBar _barre = new()
    {
        Maximum = 1,
        Width = 460,
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    CancellationTokenSource? _copie;
    Boite3D? _boite;
    int _version;
    public override string Section => "shares";

    protected override string Key() => $"{_version}|{_copie is not null}|{S.Games.Tracker.PlayingId}|{S.Online}";

    protected override Control Build()
    {
        Ambiance.Rest();

        foreach (Control controle in new Control[] { _progression, _barre })
        {
            (controle.Parent as Panel)?.Children.Remove(controle);
        }

        var local = S.Tools.Local(_id);
        var partieEnCours = S.Games.Tracker.PlayingId == _id;
        var emulateur = partage.Player == IdentifiantsEmulateurs.Mame ? "MAME" : "DOSBox";
        var actions = Ui.Row(14);

        if (_copie is not null)
        {
            actions.Children.Add(Ui.Button("Annuler", () => _copie?.Cancel()));
        }
        else if (partieEnCours)
        {
            actions.Children.Add(Ui.Text("Partie en cours. Ctrl+F12 prend une capture du jeu.", 15, Ui.Ok, true));
        }
        else if (local is not null)
        {
            actions.Children.Add(Ui.Button("Jouer", Jouer, true));

            actions.Children.Add(
                ElementsForum.Confirm("Retirer de ce PC", "Les sauvegardes du jeu seront effacées", () =>
                {
                    Shell.Run(async () =>
                    {
                        await Task.Run(() => S.Tools.Remove(_id));
                        _version++;
                        Update();
                    });
                })
            );
        }
        else
        {
            var copie = Ui.Button("Copier et jouer", () => Copier(true), true);
            copie.IsEnabled = S.Online;
            actions.Children.Add(copie);
        }

        if (_copie is null)
        {
            actions.Children.Add(
                Ui.Button("Voir les fichiers", () =>
                    Shell.Go(
                        new PageRepertoire(
                            Shell,
                            partage.Id,
                            element.Type == TypesElement.Folder ? element.Path : "",
                            true
                        )
                    )
                )
            );
        }

        Control? choix = null;

        if (
            local is { Plan.Tool.Id: IdentifiantsEmulateurs.DosBox }
            && _copie is null
            && S.Tools.Programs(local) is { } programmes
        )
        {
            if (programmes.Count == 0)
            {
                choix = Ui.Text(
                    "Aucun programme DOS n'a été trouvé dans ce jeu. S'il est prévu pour Windows, DOSBox ne peut pas le lancer.",
                    15,
                    Ui.Mut
                );
            }
            else if (programmes.Count > 1)
            {
                var liste = new ComboBox
                {
                    ItemsSource = programmes,
                    SelectedItem = local.Program,
                    MinWidth = 260,
                    MinHeight = 48,
                    MaxDropDownHeight = 420,
                };

                Avalonia.Automation.AutomationProperties.SetName(liste, "Programme à lancer");

                liste.SelectionChanged += (_, _) =>
                {
                    if (liste.SelectedItem is string programme)
                    {
                        S.Tools.Choose(_id, programme);
                    }
                };

                choix = Ui.Column(
                    8,
                    Ui.Text("Programme à lancer", 15, Ui.Mut),
                    liste,
                    Ui.Text(
                        "Si le jeu ne démarre pas, essayez-en un autre. SETUP ou INSTALL règle souvent le son.",
                        14,
                        Ui.Mut
                    )
                );
            }
        }

        TextBlock? manquants;

        if (local?.Plan.Missing is { Count: > 0 } manquantsCourants)
        {
            manquants = Ui.Text(
                $"Fichiers absents du dossier : {string.Join(", ", manquantsCourants.Take(8))}. Le jeu peut fonctionner sans, si son archive est complète.",
                14,
                Ui.Mut
            );
        }
        else
        {
            manquants = null;
        }

        var faits = Ui.Column(
            22,
            Ui.Title(ObjetsRepertoires.Title(element), 54),
            Ui.Text(
                string.Join(
                    ", ",
                    new[] { emulateur, element.Year, element.Size > 0 ? Ui.Size(element.Size) : null }.Where(valeur =>
                        valeur is not null
                    )
                ),
                17,
                null,
                true
            ),
            actions,
            _copie is null ? null : _progression,
            _copie is null ? null : _barre,
            choix,
            manquants
        );

        faits.VerticalAlignment = VerticalAlignment.Center;
        faits.MaxWidth = 780;
        var boite = _boite ??= ObjetsRepertoires.For(S, partage, element, 2.05).Turntable();
        (boite.Parent as Panel)?.Children.Remove(boite);

        var entete = new Grid
        {
            ColumnDefinitions = new("Auto,*"),
            ColumnSpacing = 84,
            Margin = new(24, 40, 0, 0),
            MinHeight = 450,
            Children = { boite, faits },
        };

        Grid.SetColumn(faits, 1);

        Control? presentation;

        if (string.IsNullOrEmpty(element.Notes))
        {
            presentation = null;
        }
        else
        {
            presentation = Part(
                "Présentation",
                new TextBlock
                {
                    Text = element.Notes,
                    FontSize = 17,
                    LineHeight = 29,
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 760,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Foreground = Ui.Ink,
                }
            );
        }

        return Ui.Column(Between, Ui.Column(0, Ui.Row(0, Ui.Button("Retour", Shell.Back)), entete), presentation);
    }

    void Copier(bool lecture) =>
        Shell.Run(async () =>
        {
            var arret = _copie = new();
            _progression.Text = "Préparation…";
            _barre.Value = 0;
            Update();
            var affiches = DateTime.MinValue;

            var progression = new Progress<EtapeCopie>(etape =>
            {
                if (
                    _copie != arret
                    || etape.Total > 0 && DateTime.UtcNow - affiches < TimeSpan.FromMilliseconds(150)
                )
                {
                    return;
                }

                affiches = DateTime.UtcNow;
                _progression.Text =
                    etape.Text + (etape.Total > 0 ? $", {Ui.Size(etape.Done)} sur {Ui.Size(etape.Total)}" : "…");
                _barre.Value = etape.Total > 0 ? (double)etape.Done / etape.Total : 0;
            });

            try
            {
                var jeu = await Task.Run(() =>
                    S.Tools.InstallAsync(partage.Id, element.Path, progression, arret.Token)
                );

                // Plusieurs programmes possibles : la personne choisit avant le premier lancement.
                if (
                    lecture
                    && (jeu.Plan.Tool.Id == IdentifiantsEmulateurs.Mame || S.Tools.Programs(jeu).Count == 1)
                )
                {
                    Jouer();
                }
            }
            catch (OperationCanceledException)
            {
                Shell.Notify("Copie interrompue.");
            }
            finally
            {
                _copie = null;
                arret.Dispose();
                _version++;
                Update();
            }
        });

    void Jouer()
    {
        if (S.Games.Tracker.PlayingTitle is { } titre)
        {
            Shell.Notify($"{titre} est déjà en cours. Quittez-le d'abord.");
            return;
        }

        var titreCourant = ObjetsRepertoires.Title(element);
        Shell.Notify($"Lancement de {titreCourant}…");

        Shell.Run(() =>
            Task.Run(() =>
            {
                try
                {
                    S.Games.Tracker.Start(S.Tools.Prepare(_id), _id, titreCourant);
                }
                catch (System.ComponentModel.Win32Exception erreur)
                {
                    throw new InvalidOperationException(erreur.Message);
                }
            })
        );
    }
}
