using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace RaxoShare.Network.Client;

/// <summary>Bibliothèque Steam, lue par l'API officielle avec la clé personnelle du joueur.</summary>
[SupportedOSPlatform("windows")]
public sealed partial class BoutiqueSteam(ClientBoutiques client) : BoutiqueExterne
{
    const string Api = "https://api.steampowered.com/";
    const string Images = "https://shared.steamstatic.com/store_item_assets/";
    const int JeuxParDemande = 100;

    [GeneratedRegex("^[0-9A-Fa-f]{32}$")]
    private static partial Regex FormeCle();

    [GeneratedRegex("^7656\\d{13}$")]
    private static partial Regex FormeSteamId();

    [GeneratedRegex("steamcommunity\\.com/(?:id|profiles)/([^/?#]+)", RegexOptions.IgnoreCase)]
    private static partial Regex AdresseProfil();

    [GeneratedRegex("^[0-9]{1,10}$")]
    private static partial Regex FormeJeu();

    public override string Id => IdentifiantsBoutiques.Steam;
    public override string Name => "Steam";
    public override string ClientName => "Steam";
    public override string Protocol => "steam";

    public override string Instructions =>
        "Steam demande une clé personnelle, gratuite. Ouvrez la page de la clé, indiquez « localhost » comme nom de domaine, puis copiez la clé ici. Ne la donnez à personne.";

    public override string LinkAddress => "https://steamcommunity.com/dev/apikey";
    public override string LinkAddressLabel => "Obtenir ma clé Steam";
    public override string CodeLabel => "Clé Steam (32 caractères)";
    public override string AccountLabel => "SteamID ou adresse de votre profil";

    public override string RefusedText =>
        "Steam refuse cette clé. Vérifiez qu'elle est copiée en entier et toujours active.";

    public override string DetectAccount()
    {
        var installation = Installation();

        if (installation is null)
        {
            return "";
        }

        return installation.RecentAccount();
    }

    static InstallationSteam? Installation()
    {
        var dossier = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;

        if (string.IsNullOrEmpty(dossier) || !Directory.Exists(dossier))
        {
            return null;
        }

        return new InstallationSteam(dossier);
    }

    public override async Task<SessionBoutique> LinkAsync(string compte, string code)
    {
        var cle = code.Trim();
        string identifiant;
        string nom;

        if (!FormeCle().IsMatch(cle))
        {
            throw new ArgumentException("Une clé Steam compte 32 caractères : des chiffres et des lettres de A à F.");
        }

        identifiant = await TrouverSteamIdAsync(compte.Trim(), cle);
        nom = await LirePseudoAsync(identifiant, cle);
        return new SessionBoutique(new CompteExterne(Id, identifiant, nom, cle), cle);
    }

    /// <summary>La clé reste valable tant que le joueur ne la révoque pas : rien à renouveler.</summary>
    public override Task<SessionBoutique> RenewAsync(CompteExterne compte) =>
        Task.FromResult(new SessionBoutique(compte, compte.Secret));

    async Task<string> TrouverSteamIdAsync(string compte, string cle)
    {
        var adresse = AdresseProfil().Match(compte);
        var nom = compte;
        JsonElement reponse;
        string? identifiant;

        if (adresse.Success)
        {
            nom = Uri.UnescapeDataString(adresse.Groups[1].Value);
        }

        if (nom == "")
        {
            throw new ArgumentException("Indiquez votre SteamID ou l'adresse de votre profil Steam.");
        }

        if (FormeSteamId().IsMatch(nom))
        {
            return nom;
        }

        reponse = await DemanderAsync($"ISteamUser/ResolveVanityURL/v1/?key={cle}&vanityurl={Uri.EscapeDataString(nom)}");
        identifiant = LecteurJson.Text(reponse, "steamid");

        if (identifiant is null || !FormeSteamId().IsMatch(identifiant))
        {
            throw new ArgumentException("Aucun profil Steam ne porte ce nom.");
        }

        return identifiant;
    }

    async Task<string> LirePseudoAsync(string identifiant, string cle)
    {
        var reponse = await DemanderAsync($"ISteamUser/GetPlayerSummaries/v2/?key={cle}&steamids={identifiant}");
        var joueurs = LecteurJson.List(reponse, "players");

        if (joueurs.Count == 0)
        {
            throw new ArgumentException("Ce compte Steam n'existe pas.");
        }

        return LecteurJson.Text(joueurs[0], "personaname") ?? identifiant;
    }

    /// <summary>Contenu de « response », présent dans toutes les réponses de l'API.</summary>
    async Task<JsonElement> DemanderAsync(string chemin) =>
        LecteurJson.Child(await client.GetAsync(Name, Api + chemin), "response");

    public override async Task<List<JeuExterne>> GamesAsync(SessionBoutique session)
    {
        var jeux = new List<JeuExterne>();

        var reponse = await DemanderAsync(
            $"IPlayerService/GetOwnedGames/v1/?key={session.AccessToken}&steamid={session.Account.AccountId}&include_appinfo=true&include_played_free_games=true"
        );

        // Un compte sans jeu répond « game_count: 0 » ; une réponse vide signale un profil privé.
        if (LecteurJson.Field(reponse, "game_count") is null)
        {
            throw new InvalidOperationException(
                "Steam cache les jeux de ce compte. Utilisez une clé créée avec ce même compte, ou rendez publics les « Détails des jeux » dans la confidentialité de votre profil."
            );
        }

        foreach (var element in LecteurJson.List(reponse, "games"))
        {
            var identifiant = LecteurJson.Text(element, "appid");
            var titre = LecteurJson.Text(element, "name");

            if (identifiant is null || !FormeJeu().IsMatch(identifiant) || string.IsNullOrWhiteSpace(titre))
            {
                continue;
            }

            jeux.Add(
                new JeuExterne(
                    Id,
                    identifiant,
                    titre,
                    identifiant,
                    $"{Images}steam/apps/{identifiant}/library_600x900.jpg",
                    LecteurJson.Number(element, "playtime_forever") * 60
                )
            );
        }

        return await AjouterJaquettesAsync(jeux);
    }

    /// <summary>L'adresse des jaquettes récentes contient une empreinte, à demander au magasin.</summary>
    async Task<List<JeuExterne>> AjouterJaquettesAsync(List<JeuExterne> jeux)
    {
        var adresses = new Dictionary<string, string>();
        var complets = new List<JeuExterne>();

        try
        {
            foreach (var groupe in jeux.Chunk(JeuxParDemande))
            {
                await LireJaquettesAsync(groupe, adresses);
            }
        }
        catch (InvalidOperationException)
        {
            // La liste des jeux compte plus que ses images : les adresses habituelles restent.
        }

        foreach (var jeu in jeux)
        {
            var adresse = adresses.GetValueOrDefault(jeu.Id) ?? jeu.Cover;
            complets.Add(jeu with { Cover = adresse });
        }

        return complets;
    }

    async Task LireJaquettesAsync(JeuExterne[] jeux, Dictionary<string, string> adresses)
    {
        var demande = JsonSerializer.Serialize(
            new
            {
                ids = jeux.Select(jeu => new { appid = long.Parse(jeu.Id) }),
                context = new { language = "french", country_code = "FR" },
                data_request = new { include_assets = true },
            }
        );

        var reponse = await DemanderAsync(
            "IStoreBrowseService/GetItems/v1/?input_json=" + Uri.EscapeDataString(demande)
        );

        foreach (var element in LecteurJson.List(reponse, "store_items"))
        {
            var images = LecteurJson.Child(element, "assets");
            var identifiant = LecteurJson.Text(element, "appid");
            var modele = LecteurJson.Text(images, "asset_url_format");
            var jaquette = LecteurJson.Text(images, "library_capsule");

            if (identifiant is not null && modele is not null && jaquette is not null)
            {
                adresses[identifiant] = Images + modele.Replace("${FILENAME}", jaquette);
            }
        }
    }

    public override HashSet<string> InstalledIds()
    {
        var installation = Installation();

        if (installation is null)
        {
            return [];
        }

        return installation.InstalledIds();
    }

    public override string OpenAddress(JeuExterne jeu, bool installe)
    {
        if (installe)
        {
            return "steam://rungameid/" + Uri.EscapeDataString(jeu.LaunchId);
        }

        return "steam://install/" + Uri.EscapeDataString(jeu.LaunchId);
    }
}
