using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace RaxoShare.Network.Serveur;

/// <summary>Page locale ouverte par le menu Démarrer du PC serveur : adresse, code d'installation, empreinte.
/// Elle remplace les journaux du conteneur quand le serveur tourne comme service Windows.</summary>
public static class PageConnexion
{
    /// <summary>Adresses IPv4 des cartes reliées à un réseau.</summary>
    public static IEnumerable<string> Addresses() =>
        NetworkInterface
            .GetAllNetworkInterfaces()
            .Where(carte =>
                carte.OperationalStatus == OperationalStatus.Up
                && carte.NetworkInterfaceType != NetworkInterfaceType.Loopback
            )
            .Select(carte => carte.GetIPProperties())
            .Where(proprietes =>
                proprietes.GatewayAddresses.Any(passerelle =>
                    passerelle.Address.AddressFamily == AddressFamily.InterNetwork
                    && !passerelle.Address.Equals(IPAddress.Any)
                )
            )
            .SelectMany(proprietes => proprietes.UnicastAddresses)
            .Where(adresse => adresse.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(adresse => adresse.Address.ToString())
            .Distinct();

    public static IEnumerable<string> Names() => Addresses().Append(Environment.MachineName);

    static string E(string texte) => WebUtility.HtmlEncode(texte);

    static string? ProblemeDeBibliotheque(string launchBox, string emulateurs)
    {
        if (!Directory.Exists(Path.Combine(launchBox, "Data", "Platforms")))
        {
            return $"Aucune bibliothèque LaunchBox lisible dans {launchBox}. Choisissez son emplacement dans le backoffice, rubrique « Dossiers et fichiers partagés ».";
        }

        if (Directory.Exists(emulateurs))
        {
            return null;
        }

        return $"Le dossier des émulateurs est introuvable ({emulateurs}) : aucun jeu ne sera proposé.";
    }

    public static void Write(
        string fichier,
        int port,
        string launchBox,
        string emulateurs,
        string empreinte,
        string? codeInstallation,
        string domaine = ""
    )
    {
        var suffixe = ":" + port;

        var liens = string.Concat(
            (domaine == "" ? [] : new[] { domaine })
                .Concat(Addresses())
                .Append(Environment.MachineName)
                .Select(adresse => $"<li><code>https://{E(adresse)}{suffixe}</code></li>")
        );

        string probleme;

        if (ProblemeDeBibliotheque(launchBox, emulateurs) is { } problemeCourant)
        {
            probleme = $"<section class=bad><h2>Bibliothèque à vérifier</h2><p>{E(problemeCourant)}</p></section>";
        }
        else
        {
            probleme = "";
        }

        string installation;

        if (codeInstallation is null)
        {
            installation = "";
        }
        else
        {
            installation =
                $"<section class=hot><h2>1. Créez le compte administrateur</h2><p>Ouvrez le backoffice et entrez ce code d'installation :</p><p class=code>{E(codeInstallation)}</p></section>";
        }

        Enregistrer(
            fichier,
            $"""
            <h1>Votre serveur est installé.</h1>
            <p class=lead>Il démarre avec Windows, même sans session ouverte.</p>
            <a class=btn href="https://localhost{suffixe}/admin.html">Ouvrir le backoffice</a>
            <p class=note>Le navigateur signale un certificat inconnu : c'est normal, il a été créé par votre serveur. Choisissez « Avancé » puis « Continuer ».</p>
            {probleme}{installation}
            <section><h2>{(
                codeInstallation is null ? "" : "2. "
            )}Connectez vos appareils</h2><p>Dans le launcher ou l'app Android, sur le même réseau, entrez une de ces adresses :</p><ul>{liens}</ul>
            <p class=note>Adresse injoignable ? Le réseau de ce PC doit être réglé sur « Privé » dans les paramètres réseau de Windows.</p></section>
            <section><h2>{(
                codeInstallation is null ? "" : "3. "
            )}Vérifiez l'empreinte</h2><p>Le launcher et l'app Android l'affichent à la première connexion. Elle doit être identique :</p><p class=fp>{E(
                empreinte
            )}</p></section>
            """
        );
    }

    public static void WriteError(string fichier, string message) =>
        Enregistrer(fichier, $"<h1>Le serveur est arrêté.</h1><section class=bad><p>{E(message)}</p></section>");

    static void Enregistrer(string fichier, string corps)
    {
        File.WriteAllText(
            fichier + ".tmp",
            """
            <!DOCTYPE html><html lang="fr"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>Serveur RaxoShare</title><style>
            body{margin:0;min-height:100vh;background:radial-gradient(circle at 100% 0,#6b2c45 0,#2a1a26 60%) fixed;color:#fff8f1;font:17px/1.55 "Segoe UI",system-ui,sans-serif}
            main{max-width:760px;margin:0 auto;padding:56px 24px 72px}
            .logo,h1,h2{font-family:"Trebuchet MS","Segoe UI",sans-serif;line-height:1.1}.logo{font-size:24px;font-weight:700}.logo b{color:#ff7d55}
            h1{font-size:clamp(38px,7vw,62px);margin:44px 0 12px}h2{font-size:24px;margin:0 0 8px}.lead{font-size:20px;color:#d9c6d0;margin:0 0 28px}
            .btn{display:inline-block;padding:14px 26px;border-radius:27px;background:#ff7d55;color:#2b0d04;font-weight:600;text-decoration:none}.btn:hover{background:#ff946f}
            section{background:#4a2c40;border-radius:26px;padding:28px 34px;margin-top:20px}section p{margin:0 0 10px}
            .hot{outline:2px solid #ff7d55}.bad{outline:2px solid #ffb02e}.note{color:#d9c6d0;font-size:15px}
            code,.fp,.code{font-family:Consolas,monospace}.code{font-size:34px;letter-spacing:.08em;color:#ff7d55;user-select:all}.fp{overflow-wrap:anywhere;user-select:all}
            ul{list-style:none;padding:0;margin:0 0 10px;font-size:20px}
            </style></head><body><main><div class="logo">Raxo<b>Share</b></div>
            """
                + corps
                + "</main></body></html>"
        );

        File.Move(fichier + ".tmp", fichier, true);
    }
}
