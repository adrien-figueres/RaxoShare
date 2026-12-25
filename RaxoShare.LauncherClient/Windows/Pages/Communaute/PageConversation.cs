using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Conversation avec un membre. La page est construite une fois ; seules les bulles changent, pour ne pas déranger la
/// saisie.
/// </summary>
sealed class PageConversation(Bureau bureau, string idInterlocuteur) : Page(bureau)
{
    readonly TextBox _texte = new()
    {
        PlaceholderText = "Votre message",
        MaxLength = 2000,
        MinHeight = 54,
        MaxHeight = 160,
        AcceptsReturn = false,
        TextWrapping = TextWrapping.Wrap,
        VerticalContentAlignment = VerticalAlignment.Center,
    };

    readonly StackPanel _bulles = new() { Spacing = 8, Margin = new(26, 24) };

    readonly ScrollViewer _vue = new()
    {
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
    };

    readonly ContentControl _entete = new();

    readonly Border _cadre = new()
    {
        CornerRadius = Ui.R(32),
        Background = Ui.Shade,
        ClipToBounds = true,
    };

    Button? _envoyer;
    string _horodatage = "";
    DateTime _suivant;
    public override string Section => "messages";

    protected override string Key() => "";

    protected override Control Build()
    {
        Ambiance.Rest();
        _vue.Content = _bulles;
        _cadre.Child = _vue;
        _envoyer = Ui.Button("Envoyer", Envoyer, true);
        _envoyer.MinHeight = 54;
        Avalonia.Automation.AutomationProperties.SetName(_texte, "Votre message");

        _texte.KeyDown += (_, evenement) =>
        {
            if (evenement.Key == Avalonia.Input.Key.Enter)
            {
                evenement.Handled = true;
                Envoyer();
            }
        };

        AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => _texte.Focus(), DispatcherPriority.Background);
        SizeChanged += (_, _) => _cadre.Height = Math.Max(240, Bounds.Height - 390);
        DockPanel.SetDock(_envoyer, Dock.Right);
        _envoyer.Margin = new(14, 0, 0, 0);
        var corps = Ui.Column(18, _entete, _cadre, new DockPanel { Children = { _envoyer, _texte } });
        corps.MaxWidth = 1000;
        return corps;
    }

    protected override void Tick()
    {
        // Lire la conversation marque ses messages comme lus : en arrière-plan, c'est une notification qui les annonce.
        if (DateTime.UtcNow < _suivant || (_horodatage != "" && !Shell.Watched))
        {
            return;
        }

        _suivant = DateTime.UtcNow.AddSeconds(3);
        Charger();
    }

    async void Charger()
    {
        try
        {
            var conversation = await S.Server.ConversationAsync(idInterlocuteur);
            var horodatage = System.Text.Json.JsonSerializer.Serialize(conversation);

            if (horodatage == _horodatage)
            {
                return;
            }

            _horodatage = horodatage;
            Afficher(conversation);
        }
        catch (Exception erreur)
        {
            if (_horodatage == "")
            {
                _entete.Content = Ui.Column(
                    20,
                    Ui.Row(0, Ui.Button("Retour", Shell.Back)),
                    Ui.Text(Bureau.Explain(erreur), 16, Ui.Mut)
                );
            }
        }
    }

    void Afficher(Conversation conversation)
    {
        var nom = Ui.Title(conversation.With.Name, 34);
        nom.VerticalAlignment = VerticalAlignment.Center;
        var face = Ui.Avatar(S, conversation.With.Name, conversation.With.Color, conversation.With.Avatar, 58);
        var retour = ElementsForum.Small("Retour", Shell.Back);

        Control portrait;

        if (conversation.With.Id is { } id)
        {
            portrait = VisuelsJeu.Bare(
                face,
                () => Shell.Go(new PageProfil(Shell, id)),
                "Profil de " + conversation.With.Name
            );
        }
        else
        {
            portrait = face;
        }

        _entete.Content = Ui.Row(20, retour, portrait, nom);

        _texte.IsEnabled = _envoyer!.IsEnabled = conversation.CanSend;
        _bulles.Children.Clear();
        DateTime? jour = null;

        foreach (var message in conversation.Messages)
        {
            if (jour != message.Date.LocalDateTime.Date)
            {
                jour = message.Date.LocalDateTime.Date;
                var libelle = Ui.Text(Ui.Day(message.Date), 14, Ui.Mut, true);
                libelle.HorizontalAlignment = HorizontalAlignment.Center;
                libelle.Margin = new(0, 14, 0, 6);
                _bulles.Children.Add(libelle);
            }

            var encre = message.Mine ? Ui.AccInk : Ui.Ink;

            string lecture;

            if (
                message.Mine
                && message == conversation.Messages[^1]
                && message.Read
            )
            {
                lecture = ", lu";
            }
            else
            {
                lecture = "";
            }

            var temps = Ui.Text(message.Date.LocalDateTime.ToString("HH:mm") + lecture, 12, encre);

            temps.HorizontalAlignment = HorizontalAlignment.Right;
            temps.Opacity = .75;

            var bulle = new Border
            {
                Background = message.Mine ? Ui.Acc : Ui.Solid,
                CornerRadius = message.Mine ? new(24, 24, 7, 24) : new(24, 24, 24, 7),
                Padding = new(20, 12, 18, 9),
                MaxWidth = 640,
                Child = Ui.Column(
                    3,
                    new SelectableTextBlock
                    {
                        Text = message.Text,
                        FontSize = 16,
                        LineHeight = 24,
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = encre,
                    },
                    temps
                ),
            };

            Control ligne = bulle;

            if (!message.Mine)
            {
                // Le signalement n'apparaît qu'au survol ou au clavier.
                var signaler = ElementsForum.Report(Shell, TypesSignalement.Message, message.Id);
                signaler.Opacity = 0;
                ligne = Ui.Row(10, bulle, signaler);
                ((Panel)ligne).Background = Brushes.Transparent;
                ligne.PointerEntered += (_, _) => signaler.Opacity = 1;
                ligne.PointerExited += (_, _) => signaler.Opacity = 0;
                signaler.GotFocus += (_, _) => signaler.Opacity = 1;
                signaler.LostFocus += (_, _) => signaler.Opacity = 0;
            }

            ligne.HorizontalAlignment = message.Mine ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            _bulles.Children.Add(ligne);
        }

        if (conversation.Messages.Count == 0)
        {
            _bulles.Children.Add(Ui.Text($"Écrivez votre premier message à {conversation.With.Name}.", 16, Ui.Mut));
        }

        Dispatcher.UIThread.Post(() => _vue.ScrollToEnd(), DispatcherPriority.Background);
    }

    void Envoyer()
    {
        var texte = _texte.Text ?? "";

        if (texte.Trim() == "")
        {
            return;
        }

        Shell.Run(async () =>
        {
            await S.Server.SendMessageAsync(idInterlocuteur, texte);
            _texte.Text = "";
            Charger();
        });
    }
}
