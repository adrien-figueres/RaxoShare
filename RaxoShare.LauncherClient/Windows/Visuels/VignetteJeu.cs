using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>Un jeu : sa boîte posée sur l'étagère, son titre dessous.</summary>
sealed class VignetteJeu : Button
{
    protected override Type StyleKeyOverride => typeof(Button);

    public const double U = 1.12;
    public const double Wide = 184;

    readonly Panel _socle;
    public double BoxHeight { get; }

    public VignetteJeu(
        SessionLauncher session,
        InfosJeu? jeu,
        string titre,
        string note,
        IBrush couleurNote,
        Action? auClic
    )
        : this(new Boite3D(session, jeu, U, titre), titre, note, couleurNote, auClic) { }

    public VignetteJeu(Boite3D boite, string titre, string note, IBrush couleurNote, Action? auClic)
    {
        boite.HorizontalAlignment = HorizontalAlignment.Center;
        boite.VerticalAlignment = VerticalAlignment.Bottom;
        BoxHeight = boite.Height;
        _socle = new Panel { Children = { boite } };

        var texte = new TextBlock
        {
            Text = titre,
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            LineHeight = 21,
            MaxLines = 2,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center,
            Foreground = Ui.Ink,
            Margin = new(12, 34, 12, 0),
        };

        var petit = new TextBlock
        {
            Text = note,
            FontSize = 14,
            TextAlignment = TextAlignment.Center,
            Foreground = couleurNote,
            FontWeight = FontWeight.SemiBold,
        };

        Width = Wide;
        VerticalAlignment = VerticalAlignment.Top;
        Content = Ui.Column(4, _socle, texte, petit);
        Classes.Add("jeu");
        Avalonia.Automation.AutomationProperties.SetName(this, titre);
        boite.Follow(this);

        if (auClic is not null)
        {
            Click += (_, _) => auClic();
        }
    }

    /// <summary>Toutes les boîtes d'une étagère reposent à la même hauteur.</summary>
    public void Stand(double hauteur) => _socle.Height = hauteur;
}
