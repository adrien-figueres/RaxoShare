using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Contrôle des pages reçues de l'éditeur : rien n'est enregistré sans avoir été borné et vérifié.</summary>
public sealed partial class ServiceVitrine
{
    const int MaxParties = 40;
    const int MaxIdentifiant = 40;
    const int MaxCleDiapositive = 140;

    static string VerifierCouleur(string? couleur, params string[] nomsAcceptes)
    {
        if (string.IsNullOrEmpty(couleur))
        {
            return "";
        }

        if (nomsAcceptes.Contains(couleur) || HexColor().IsMatch(couleur))
        {
            return couleur;
        }

        throw new RefusException("Couleur incorrecte.");
    }

    static double EstDans(double valeur, double minimum, double maximum)
    {
        return double.IsFinite(valeur) ? Math.Round(Math.Clamp(valeur, minimum, maximum), 1) : minimum;
    }

    /// <summary>0 garde la taille d'origine ; toute autre valeur est ramenée dans les bornes.</summary>
    static int TailleOuDefaut(int valeur, int minimum, int maximum)
    {
        return valeur <= 0 ? 0 : Math.Clamp(valeur, minimum, maximum);
    }

    static string? RaccourcirOuRien(string? texte, int maximum, string nom)
    {
        return texte is null ? null : Raccourcir(texte, maximum, nom);
    }

    /// <summary>Garde l'identifiant reçu s'il est valable et encore libre, sinon en crée un.</summary>
    static string IdentifiantUnique(string? identifiant, HashSet<string> dejaPris)
    {
        if (identifiant is { Length: > 0 and <= MaxIdentifiant } && dejaPris.Add(identifiant))
        {
            return identifiant;
        }

        string nouveau = NouvelIdentifiant();
        dejaPris.Add(nouveau);

        return nouveau;
    }

    List<Bloc> Nettoyer(List<Bloc>? blocs)
    {
        if (
            blocs is null
            || blocs.Count > MaxBlocs
            || blocs.Any(bloc => bloc is null)
        )
        {
            throw new RefusException($"Une page contient {MaxBlocs} blocs au maximum.");
        }

        var identifiants = new HashSet<string>();

        return [.. blocs.Select(bloc => NettoyerBloc(bloc, identifiants))];
    }

    Bloc NettoyerBloc(Bloc bloc, HashSet<string> identifiants)
    {
        if (!TypesBloc.All.Contains(bloc.Kind))
        {
            throw new RefusException("Bloc inconnu.");
        }

        if (bloc.Items is { Count: > MaxElements })
        {
            throw new RefusException($"Un bloc contient {MaxElements} éléments au maximum.");
        }

        string[] sources = SourcesBloc.For(bloc.Kind);
        string[] styles = StylesBloc.For(bloc.Kind);

        return bloc with
        {
            Id = IdentifiantUnique(bloc.Id, identifiants),
            Title = Raccourcir(bloc.Title, 100, "Titre"),
            Text = Raccourcir(bloc.Text, 4000, "Texte"),
            Param = Raccourcir(bloc.Param, 600, "Source"),
            Button = Raccourcir(bloc.Button, 40, "Bouton"),
            Source = sources.Contains(bloc.Source) ? bloc.Source : sources[0],
            Style = styles.Contains(bloc.Style) ? bloc.Style : styles[0],
            Limit = Math.Clamp(bloc.Limit, 0, MaxElements),
            Image = VerifierImage(bloc.Image),
            Link = VerifierLien(bloc.Link),
            Color = VerifierCouleur(bloc.Color, "none"),
            Parts = NettoyerParties(bloc),
            Height = TailleOuDefaut(bloc.Height, 160, 1000),
            TitleSize = TailleOuDefaut(bloc.TitleSize, 12, 120),
            TextSize = TailleOuDefaut(bloc.TextSize, 10, 80),
            TextColor = VerifierCouleur(bloc.TextColor, "soft", "sun", "accent"),
            Audience = Roles.All.Contains(bloc.Audience) ? bloc.Audience : Roles.Guest,
            Items = NettoyerElements(bloc.Items),
        };
    }

    static List<ElementBloc> NettoyerElements(List<ElementBloc>? elements)
    {
        var propres = new List<ElementBloc>();

        foreach (var element in elements ?? [])
        {
            if (
                element is null
                || !TypesElementBloc.All.Contains(element.Kind)
                || string.IsNullOrEmpty(element.Id)
            )
            {
                continue;
            }

            propres.Add(
                element with
                {
                    Id = Raccourcir(element.Id, 100, "Élément"),
                    Path = RaccourcirOuRien(element.Path, 500, "Chemin"),
                    Title = RaccourcirOuRien(element.Title, 100, "Titre"),
                    Text = RaccourcirOuRien(element.Text, 300, "Texte"),
                }
            );
        }

        return propres;
    }

    /// <summary>Éléments libres d'un bloc, ou null si sa disposition d'origine n'a pas été modifiée.</summary>
    List<ElementLibre>? NettoyerParties(Bloc bloc)
    {
        if (bloc.Parts is null || bloc.Kind is not (TypesBloc.Hero or TypesBloc.Banner))
        {
            return null;
        }

        if (bloc.Parts.Count > MaxParties)
        {
            throw new RefusException($"Un bloc contient {MaxParties} éléments libres au maximum.");
        }

        var identifiants = new HashSet<string>();

        return
        [
            .. bloc
                .Parts.Where(element => element is not null && TypesElementLibre.All.Contains(element.Kind))
                .Select(element => NettoyerPartie(element, identifiants)),
        ];
    }

    ElementLibre NettoyerPartie(ElementLibre element, HashSet<string> identifiants)
    {
        string action = element.Action ?? "";

        if (!ActionsElementLibre.All.Contains(action))
        {
            throw new RefusException("Action inconnue.");
        }

        return element with
        {
            Id = IdentifiantUnique(element.Id, identifiants),
            Text = Raccourcir(element.Text, 2000, "Texte"),
            Texts = NettoyerTextes(element.Texts),
            Anchor = element.Anchor is "center" or "right" ? element.Anchor : "left",
            X = EstDans(element.X, -2000, 2000),
            Y = EstDans(element.Y, -200, 1200),
            W = EstDans(element.W, 0, 1800),
            Size = EstDans(element.Size, 0, 1800),
            Lines = Math.Clamp(element.Lines, 0, 40),
            Font = element.Font == "title" ? "title" : "text",
            Align = element.Align is "center" or "right" ? element.Align : "left",
            Color = VerifierCouleur(element.Color, "soft", "sun", "accent"),
            Style = element.Style is "glass" or "light" or "outline" ? element.Style : "main",
            Action = action,
            Link = VerifierLien(element.Link),
            Image = VerifierImage(element.Image),
            Only = Raccourcir(element.Only, MaxCleDiapositive, "Diapositive"),
        };
    }

    static Dictionary<string, string>? NettoyerTextes(Dictionary<string, string>? textes)
    {
        if (textes is not { Count: > 0 })
        {
            return null;
        }

        if (textes.Count > MaxElements)
        {
            throw new RefusException("Trop de textes différents pour un seul élément.");
        }

        return textes
            .Where(texte => texte.Key.Length <= MaxCleDiapositive)
            .ToDictionary(texte => texte.Key, texte => Raccourcir(texte.Value, 2000, "Texte"));
    }
}
