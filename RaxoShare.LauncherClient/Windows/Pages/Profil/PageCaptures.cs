using Avalonia.Controls;
using Avalonia.Media;
using RaxoShare.Network.Client;

namespace RaxoShare.LauncherClient;

sealed class PageCaptures(Bureau bureau) : Page(bureau)
{
    public override string Section => "captures";

    protected override string Key() => string.Join('|', S.Games.Tracker.Captures()) + S.Me?.Guest + S.Online;

    protected override Control Build()
    {
        var liste = S.Games.Tracker.Captures();
        Ambiance.Rest();

        var corps = Ui.Column(
            34,
            Ui.Column(
                12,
                Ui.Title("Captures", 50),
                Ui.Text(
                    "Pendant une partie, appuyez sur Ctrl+F12. Seule la fenêtre du jeu est capturée, et rien n'est partagé tant que vous ne publiez pas.",
                    16,
                    Ui.Mut
                )
            )
        );

        corps.Children.Add(
            Ui.Wrap(
                24,
                liste.Select(capture =>
                {
                    Task<Avalonia.Media.Imaging.Bitmap?> LireImageAsync() =>
                        Task.Run(() =>
                        {
                            try
                            {
                                using var flux = File.OpenRead(capture.File);
                                return (Avalonia.Media.Imaging.Bitmap?)
                                    Avalonia.Media.Imaging.Bitmap.DecodeToWidth(flux, 640);
                            }
                            catch (Exception)
                            {
                                return null;
                            }
                        });

                    Button? partage;

                    if (S.Me?.Guest == true)
                    {
                        partage = null;
                    }
                    else if (capture.Media is null)
                    {
                        partage = Ui.Button("Publier", () => Publier(capture), true);
                    }
                    else
                    {
                        partage = Ui.Button("Retirer du profil", () => Depublier(capture));
                    }

                    if (partage is not null)
                    {
                        partage.IsEnabled = S.Online && S.Me is not null;
                    }

                    Control? boutonSupprimer;

                    if (capture.Media is null)
                    {
                        boutonSupprimer = Ui.Button("Supprimer", () => S.Games.Tracker.DeleteCapture(capture.File));
                    }
                    else
                    {
                        boutonSupprimer = null;
                    }

                    return (Control)
                        Ui.Card(
                            Ui.Column(
                                12,
                                new Border
                                {
                                    Width = 340,
                                    Height = 191,
                                    CornerRadius = Ui.R(18),
                                    ClipToBounds = true,
                                    Background = Ui.Shade,
                                    Child = Ui.Picture(LireImageAsync(), Stretch.Uniform),
                                },
                                new TextBlock
                                {
                                    Text = capture.GameTitle,
                                    Width = 340,
                                    FontSize = 17,
                                    FontWeight = FontWeight.Bold,
                                    Foreground = Ui.Ink,
                                    TextTrimming = TextTrimming.CharacterEllipsis,
                                },
                                Ui.Text(Ui.When(capture.Date), 14, Ui.Mut),
                                Ui.Row(12, partage, boutonSupprimer)
                            ),
                            20
                        );
                })
            )
        );

        if (liste.Count == 0)
        {
            corps.Children.Add(Ui.Text("Aucune capture pour l'instant.", 16));
        }

        return corps;
    }

    void Publier(CaptureLocale capture) =>
        Shell.Run(async () =>
        {
            var media = await S.Server.PublishCaptureAsync(
                await File.ReadAllBytesAsync(capture.File),
                capture.GameId,
                ""
            );

            S.Games.Tracker.SetPublished(capture.File, media.Media);
            S.ProfileChanged();
            S.Notify("Capture publiée sur votre profil.");
        });

    void Depublier(CaptureLocale capture) =>
        Shell.Run(async () =>
        {
            try
            {
                await S.Server.DeleteCaptureAsync(capture.Media!);
            }
            catch (ErreurServeurException erreur) when (erreur.Status == System.Net.HttpStatusCode.NotFound)
            {
                // déjà retirée depuis le site
            }

            S.Games.Tracker.SetPublished(capture.File, null);
            S.ProfileChanged();
        });
}
