namespace RaxoShare.Commun;

// ---------- ce que reçoit le launcher ----------
/// <summary>Look : objet en 3D qui représente un fichier ou un répertoire (ApparencesRepertoire, « photo » ou « doc »).
/// Image et Link sont prêts à l'emploi. Image est une adresse du serveur, à compléter par « &amp;w= » ; elle est null sans image.</summary>
public record ElementAffiche(
    string Kind,
    string Id,
    string Title,
    string Text = "",
    string? Image = null,
    string Link = "",
    string Button = "",
    string? Path = null,
    string? Type = null,
    long Size = 0,
    DateTimeOffset? Date = null,
    DateTimeOffset? End = null,
    bool Pinned = false,
    string Look = ""
);

/// <summary>
/// Bloc prêt à afficher : tout ce que la personne ne peut pas voir en a été retiré. Arranged : ses éléments libres ont
/// été changés dans l'éditeur.
/// </summary>
public record BlocAffiche(
    string Id,
    string Kind,
    string Title,
    string Text,
    string Source,
    string Style,
    int Limit,
    bool Half,
    List<ElementAffiche> Items,
    string? Image,
    string Color,
    string Button,
    string Link,
    string Param = "",
    List<ElementLibre>? Parts = null,
    int Height = 0,
    int TitleSize = 0,
    int TextSize = 0,
    string TextColor = "",
    bool Arranged = false
);

/// <summary>Version change dès que le contenu affiché change.</summary>
public record VitrineAffichee(string Version, List<BlocAffiche> Home, List<BlocAffiche> Store);
