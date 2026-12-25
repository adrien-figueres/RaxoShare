using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>Actualité ou événement, en entier.</summary>
sealed class PageArticle(Bureau bureau, string id, ElementAffiche? element = null) : PageBlocs(bureau)
{
    bool _demandes;
    bool _manquants;

    ElementAffiche? _element = element;
    public override string Section => "";
    protected override List<BlocAffiche>? Blocks => null;

    protected override string Key() => $"{_element is null}{_manquants}";

    protected override void Tick()
    {
        base.Tick();

        if (_demandes || _element is not null)
        {
            return;
        }

        _demandes = true;
        Charger();
    }

    async void Charger()
    {
        try
        {
            _element = await S.Server.ArticleAsync(id);
        }
        catch (Exception)
        {
            _manquants = true;
        }

        Update();
    }

    protected override Control Build()
    {
        Reset();
        Ambiance.Rest();
        var retour = Ui.Row(0, Glass("Retour", Shell.Back));

        if (_element is not { } annonce)
        {
            return Ui.Column(
                30,
                retour,
                Ui.Text(_manquants ? "Cette annonce n'est plus disponible." : "Chargement…", 16, Ui.Mut)
            );
        }

        if (annonce.Image is not null)
        {
            Scenery = VisuelsJeu.Scenery(S.Picture(annonce.Image, 1600));
        }

        var evenement = annonce.Kind == TypesElementBloc.Event;
        string quand;

        if (evenement)
        {
            quand =
                $"{Countdown(annonce)}. {Moment(annonce.Date ?? default)}{(annonce.End is { } fin ? $", jusqu'au {Moment(fin)}" : "")}";
        }
        else
        {
            quand = $"Publié le {Moment(annonce.Date ?? default)}";
        }

        Control? texte;

        if (annonce.Text == "")
        {
            texte = null;
        }
        else
        {
            texte = new SelectableTextBlock
            {
                Text = annonce.Text,
                FontSize = 19,
                LineHeight = 32,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Ui.Ink,
            };
        }

        Control? boutonOuvrir;

        if (annonce.Link == "")
        {
            boutonOuvrir = null;
        }
        else
        {
            boutonOuvrir = Ui.Row(
                0,
                Ui.Button(annonce.Button == "" ? "Ouvrir" : annonce.Button, () => Follow(annonce.Link), true)
            );
        }

        var corps = Ui.Column(
            24,
            retour,
            new Border { Height = annonce.Image is null ? 0 : 190 },
            Ui.Text(quand, 18, Ui.Sun, true),
            Ui.Title(annonce.Title, 56),
            texte,
            boutonOuvrir
        );

        corps.MaxWidth = 900;
        corps.HorizontalAlignment = HorizontalAlignment.Left;
        return corps;
    }
}
