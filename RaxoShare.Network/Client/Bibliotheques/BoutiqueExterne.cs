using System.Text.Json;

namespace RaxoShare.Network.Client;

/// <summary>Une boutique : comment lier son compte, lire ses jeux, et les ouvrir sur ce PC.</summary>
public abstract class BoutiqueExterne
{
    public abstract string Id { get; }
    public abstract string Name { get; }

    /// <summary>Logiciel qui installe et lance les jeux.</summary>
    public abstract string ClientName { get; }

    /// <summary>Protocole enregistré dans Windows par ce logiciel.</summary>
    public abstract string Protocol { get; }

    // ---------- textes de la page de liaison ----------
    public abstract string Instructions { get; }

    /// <summary>Page à ouvrir dans le navigateur pour obtenir le code.</summary>
    public abstract string LinkAddress { get; }

    public abstract string LinkAddressLabel { get; }
    public abstract string CodeLabel { get; }

    /// <summary>Nom du champ « compte » ; null si le code suffit à le connaître.</summary>
    public virtual string? AccountLabel => null;

    /// <summary>Explication donnée quand la boutique refuse le code.</summary>
    public abstract string RefusedText { get; }

    /// <summary>Compte déjà utilisé sur ce PC, proposé d'office.</summary>
    public virtual string DetectAccount() => "";

    // ---------- échanges ----------
    /// <param name="compte">Vide si AccountLabel est null.</param>
    /// <param name="code">Ce que la personne a copié depuis LinkAddress.</param>
    public abstract Task<SessionBoutique> LinkAsync(string compte, string code);

    /// <summary>
    /// Rouvre l'accès avec ce qui est enregistré. Le compte rendu est à enregistrer aussitôt : son jeton peut avoir changé.
    /// </summary>
    public abstract Task<SessionBoutique> RenewAsync(CompteExterne compte);

    public abstract Task<List<JeuExterne>> GamesAsync(SessionBoutique session);

    /// <summary>Adresse de la jaquette, ou null si le jeu n'en a pas.</summary>
    public virtual Task<string?> CoverAddressAsync(JeuExterne jeu) => Task.FromResult(jeu.Cover);

    // ---------- ce PC ----------
    /// <summary>Identifiants des jeux de cette boutique installés sur ce PC.</summary>
    public abstract HashSet<string> InstalledIds();

    /// <summary>Adresse qui lance le jeu, ou qui propose de l'installer.</summary>
    public abstract string OpenAddress(JeuExterne jeu, bool installe);

    /// <summary>Programme à lancer directement ; null pour passer par le logiciel de la boutique.</summary>
    public virtual ProgrammeJeu? DirectProgram(JeuExterne jeu) => null;

    /// <summary>Champ sans lequel la réponse ne sert à rien.</summary>
    protected string Required(JsonElement reponse, string champ)
    {
        var texte = LecteurJson.Text(reponse, champ);

        if (string.IsNullOrEmpty(texte))
        {
            throw new InvalidOperationException($"La réponse de {Name} est incomplète. Réessayez plus tard.");
        }

        return texte;
    }
}
