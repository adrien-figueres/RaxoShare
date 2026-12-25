using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace RaxoShare.Network.Client;

/// <summary>
/// Bibliothèque GOG. GOG ne propose pas d'accès officiel aux autres logiciels : celui-ci passe par l'identifiant public
/// de GOG Galaxy, comme les autres launchers libres (documentation : gogapidocs.readthedocs.io).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class BoutiqueGog(ClientBoutiques client) : BoutiqueExterne
{
    const string IdentifiantClient = "46899977096215655";

    /// <summary>Valeur publique, la même dans tous les exemplaires de GOG Galaxy : ce n'est pas un secret.</summary>
    const string CodeClient = "9d85c43b1482497dbbce61f6e4aa173a433796eeae2ca8c5f6129f2dc4de46d9";

    const string Retour = "https://embed.gog.com/on_login_success?origin=client";
    const string CleRegistre = @"SOFTWARE\GOG.com\Games";
    const int PagesMaximum = 200;

    [GeneratedRegex("[?&]code=([^&#\\s]+)")]
    private static partial Regex CodeDansAdresse();

    [GeneratedRegex("^[A-Za-z0-9_-]{20,}$")]
    private static partial Regex FormeCode();

    [GeneratedRegex("^[0-9]{1,20}$")]
    private static partial Regex FormeJeu();

    public override string Id => IdentifiantsBoutiques.Gog;
    public override string Name => "GOG";
    public override string ClientName => "GOG Galaxy";
    public override string Protocol => "goggalaxy";

    public override string Instructions =>
        "Connectez-vous à GOG dans le navigateur. Une page blanche s'affiche ensuite : copiez son adresse complète ici.";

    public override string LinkAddress =>
        $"https://auth.gog.com/auth?client_id={IdentifiantClient}&redirect_uri={Uri.EscapeDataString(Retour)}&response_type=code&layout=client2";

    public override string LinkAddressLabel => "Se connecter à GOG";
    public override string CodeLabel => "Adresse de la page blanche";

    public override string RefusedText =>
        "GOG refuse cette adresse. Elle ne sert qu'une fois et expire vite : connectez-vous de nouveau pour en obtenir une autre.";

    /// <summary>Accepte l'adresse complète ou le code seul.</summary>
    public static string ReadCode(string saisie)
    {
        var texte = saisie.Trim();
        var adresse = CodeDansAdresse().Match(texte);

        if (adresse.Success)
        {
            return Uri.UnescapeDataString(adresse.Groups[1].Value);
        }

        if (FormeCode().IsMatch(texte))
        {
            return texte;
        }

        throw new ArgumentException("Copiez l'adresse complète de la page blanche : elle contient « code= ».");
    }

    public override async Task<SessionBoutique> LinkAsync(string compte, string code)
    {
        var reponse = await DemanderJetonAsync(
            $"grant_type=authorization_code&code={Uri.EscapeDataString(ReadCode(code))}&redirect_uri={Uri.EscapeDataString(Retour)}"
        );

        var jeton = Required(reponse, "access_token");
        var identifiant = Required(reponse, "user_id");
        var profil = await client.GetAsync(Name, "https://embed.gog.com/userData.json", jeton);
        var nom = LecteurJson.Text(profil, "username") ?? identifiant;

        return new SessionBoutique(new CompteExterne(Id, identifiant, nom, Required(reponse, "refresh_token")), jeton);
    }

    public override async Task<SessionBoutique> RenewAsync(CompteExterne compte)
    {
        var reponse = await DemanderJetonAsync(
            "grant_type=refresh_token&refresh_token=" + Uri.EscapeDataString(compte.Secret)
        );

        var renouvele = compte with { Secret = Required(reponse, "refresh_token") };
        return new SessionBoutique(renouvele, Required(reponse, "access_token"));
    }

    Task<JsonElement> DemanderJetonAsync(string parametres) =>
        client.GetAsync(
            Name,
            $"https://auth.gog.com/token?client_id={IdentifiantClient}&client_secret={CodeClient}&{parametres}"
        );

    public override async Task<List<JeuExterne>> GamesAsync(SessionBoutique session)
    {
        var jeux = new Dictionary<string, JeuExterne>();
        var page = 1;
        long pages = 1;

        while (page <= pages && page <= PagesMaximum)
        {
            var reponse = await client.GetAsync(
                Name,
                $"https://embed.gog.com/account/getFilteredProducts?mediaType=1&page={page}",
                session.AccessToken
            );

            foreach (var element in LecteurJson.List(reponse, "products"))
            {
                var identifiant = LecteurJson.Text(element, "id");
                var titre = LecteurJson.Text(element, "title");

                if (identifiant is null || !FormeJeu().IsMatch(identifiant) || string.IsNullOrWhiteSpace(titre))
                {
                    continue;
                }

                jeux[identifiant] = new JeuExterne(Id, identifiant, titre, identifiant, null, 0);
            }

            pages = LecteurJson.Number(reponse, "totalPages");
            page++;
        }

        return [.. jeux.Values];
    }

    /// <summary>La liste ne donne que des bandeaux : la jaquette vient de la base publique de GOG, jeu par jeu.</summary>
    public override async Task<string?> CoverAddressAsync(JeuExterne jeu)
    {
        var reponse = await client.GetAsync(
            Name,
            "https://gamesdb.gog.com/platforms/gog/external_releases/" + Uri.EscapeDataString(jeu.Id)
        );

        var jaquette = LecteurJson.Child(LecteurJson.Child(reponse, "game"), "vertical_cover");
        var modele = LecteurJson.Text(jaquette, "url_format");

        if (modele is null)
        {
            return null;
        }

        return modele.Replace("{formatter}", "_glx_vertical_cover").Replace("{ext}", "jpg");
    }

    public override HashSet<string> InstalledIds()
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var jeux = machine.OpenSubKey(CleRegistre);

        if (jeux is null)
        {
            return [];
        }

        return [.. jeux.GetSubKeyNames()];
    }

    /// <summary>Les jeux GOG sont sans DRM : ils se lancent sans GOG Galaxy.</summary>
    public override ProgrammeJeu? DirectProgram(JeuExterne jeu)
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var cle = machine.OpenSubKey($@"{CleRegistre}\{jeu.Id}");
        var programme = cle?.GetValue("exe") as string;
        var dossier = cle?.GetValue("workingDir") as string;
        var arguments = cle?.GetValue("launchParam") as string;

        if (string.IsNullOrEmpty(programme) || !File.Exists(programme))
        {
            return null;
        }

        if (string.IsNullOrEmpty(dossier) || !Directory.Exists(dossier))
        {
            dossier = Path.GetDirectoryName(programme) ?? "";
        }

        return new ProgrammeJeu(programme, arguments ?? "", dossier);
    }

    public override string OpenAddress(JeuExterne jeu, bool installe) =>
        "goggalaxy://openGameView/" + Uri.EscapeDataString(jeu.LaunchId);
}
