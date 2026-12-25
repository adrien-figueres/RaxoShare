using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Obtient un certificat d'une autorité ACME (RFC 8555), Let's Encrypt par défaut.</summary>
public sealed class ClientAcme(HttpClient http, string annuaire, ECDsa compte)
{
    public const string LetsEncrypt = "https://acme-v02.api.letsencrypt.org/directory";
    JsonNode? _dossier;

    string? _nonce;
    string? _compte;

    static string EnBase64(byte[] donnees) =>
        Convert.ToBase64String(donnees).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    static string EnBase64(string texte) => EnBase64(Encoding.UTF8.GetBytes(texte));

    /// <summary>
    /// Clé publique du compte, champs dans l'ordre alphabétique : son empreinte entre dans les réponses aux épreuves.
    /// </summary>
    string Jwk()
    {
        var parametres = compte.ExportParameters(false);
        return $$"""{"crv":"P-256","kty":"EC","x":"{{EnBase64(parametres.Q.X!)}}","y":"{{EnBase64(parametres.Q.Y!)}}"}""";
    }

    async Task<JsonNode> LireAnnuaireAsync(CancellationToken annulation) =>
        _dossier ??= JsonNode.Parse(await http.GetStringAsync(annuaire, annulation))!;

    async Task<(HttpResponseMessage Response, string Body)> EnvoyerAsync(
        string adresse,
        object? contenu,
        CancellationToken annulation
    )
    {
        for (var essai = 0; ; essai++)
        {
            if (_nonce is null)
            {
                using var entete = await http.SendAsync(
                    new(HttpMethod.Head, (string)(await LireAnnuaireAsync(annulation))["newNonce"]!),
                    annulation
                );

                _nonce = entete.Headers.GetValues("Replay-Nonce").First();
            }

            var identite = _compte is null ? "\"jwk\":" + Jwk() : "\"kid\":" + JsonSerializer.Serialize(_compte);

            var entete64 = EnBase64(
                $$"""{"alg":"ES256",{{identite}},"nonce":"{{_nonce}}","url":{{JsonSerializer.Serialize(adresse)}}}"""
            );

            var corps64 = contenu is null ? "" : EnBase64(JsonSerializer.Serialize(contenu));

            var signatureCourante = EnBase64(
                compte.SignData(Encoding.ASCII.GetBytes(entete64 + "." + corps64), HashAlgorithmName.SHA256)
            );

            var contenuCourant = new StringContent(
                JsonSerializer.Serialize(
                    new
                    {
                        @protected = entete64,
                        payload = corps64,
                        signature = signatureCourante,
                    }
                )
            );

            contenuCourant.Headers.ContentType = new MediaTypeHeaderValue("application/jose+json");
            using var reponse = await http.PostAsync(adresse, contenuCourant, annulation);
            _nonce = reponse.Headers.TryGetValues("Replay-Nonce", out var suivant) ? suivant.First() : null;
            var texte = await reponse.Content.ReadAsStringAsync(annulation);

            if (reponse.IsSuccessStatusCode)
            {
                return (reponse, texte);
            }

            JsonNode? probleme = null;

            try
            {
                probleme = JsonNode.Parse(texte);
            }
            catch (JsonException) { }

            var type = (string?)probleme?["type"] ?? "";

            if (type.EndsWith(":badNonce") && essai < 4)
            {
                continue;
            }

            string message;

            if (type.EndsWith(":rateLimited"))
            {
                message = "L'autorité de certification demande d'attendre : trop de demandes pour ce domaine.";
            }
            else if (type.EndsWith(":caa"))
            {
                message =
                    "Le domaine interdit cette autorité (enregistrement CAA). Autorisez « letsencrypt.org » chez votre fournisseur.";
            }
            else
            {
                message = $"L'autorité de certification a refusé : {probleme?["detail"] ?? (int)reponse.StatusCode}";
            }

            throw new DomaineException(message);
        }
    }

    /// <summary>Attend la fin d'une vérification de l'autorité.</summary>
    async Task<JsonNode> AttendreAsync(string adresse, string[] occupe, CancellationToken annulation)
    {
        for (var i = 0; i < 60; i++)
        {
            var json = JsonNode.Parse((await EnvoyerAsync(adresse, null, annulation)).Body)!;

            if (!occupe.Contains((string?)json["status"]))
            {
                return json;
            }

            await Task.Delay(TimeSpan.FromSeconds(Math.Min(1 + i / 3, 5)), annulation);
        }

        throw new DomaineException("L'autorité de certification n'a pas répondu à temps.");
    }

    public async Task<X509Certificate2Collection> IssueAsync(
        string hote,
        IPreuveAcme preuve,
        Action<string> etape,
        CancellationToken annulation
    )
    {
        try
        {
            etape("Contact de Let's Encrypt");
            var dossier = await LireAnnuaireAsync(annulation);
            _compte = null;

            // Un compte existant pour cette clé est simplement retrouvé.
            var (reponse, _) = await EnvoyerAsync(
                (string)dossier["newAccount"]!,
                new { termsOfServiceAgreed = true },
                annulation
            );

            _compte = reponse.Headers.Location!.ToString();

            var (cree, corps) = await EnvoyerAsync(
                (string)dossier["newOrder"]!,
                new { identifiers = new[] { new { type = "dns", value = hote } } },
                annulation
            );

            var adresseCommande = cree.Headers.Location!.ToString();
            var commande = JsonNode.Parse(corps)!;

            foreach (var adresse in commande["authorizations"]!.AsArray().Select(autorisation => (string)autorisation!))
            {
                var acces = JsonNode.Parse((await EnvoyerAsync(adresse, null, annulation)).Body)!;

                if ((string?)acces["status"] == "valid")
                {
                    continue; // prouvé récemment
                }

                var defi = acces["challenges"]!
                    .AsArray()
                    .FirstOrDefault(preuveCourante => (string?)preuveCourante!["type"] == preuve.Kind)
                    ?? throw new DomaineException("L'autorité ne propose pas cette vérification pour ce domaine.");

                var jeton = (string)defi["token"]!;
                var entier = jeton + "." + EnBase64(SHA256.HashData(Encoding.UTF8.GetBytes(Jwk())));
                etape("Preuve que le domaine est à vous");

                await preuve.PublishAsync(
                    hote,
                    jeton,
                    preuve.Kind == "dns-01" ? EnBase64(SHA256.HashData(Encoding.ASCII.GetBytes(entier))) : entier,
                    annulation
                );

                etape("Vérification par Let's Encrypt");
                await EnvoyerAsync((string)defi["url"]!, new { }, annulation);
                acces = await AttendreAsync(adresse, ["pending", "processing"], annulation);

                if ((string?)acces["status"] == "valid")
                {
                    continue;
                }

                var detail = acces["challenges"]!
                    .AsArray()
                    .Select(preuveCourante => (string?)preuveCourante!["error"]?["detail"])
                    .FirstOrDefault(detailCourant => detailCourant is not null);

                string message;

                if (preuve.Kind == "http-01")
                {
                    message =
                        $"Let's Encrypt n'a pas pu joindre ce PC sur le port 80. Redirigez le port 80 de votre box vers ce PC, et vérifiez l'enregistrement A. Détail : {detail}";
                }
                else
                {
                    message = $"Let's Encrypt n'a pas trouvé la preuve dans le DNS. Détail : {detail}";
                }

                throw new DomaineException(message);
            }

            etape("Création du certificat");
            using var cle = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var demandeCertificat = new CertificateRequest("CN=" + hote, cle, HashAlgorithmName.SHA256);
            var nomsAlternatifs = new SubjectAlternativeNameBuilder();
            nomsAlternatifs.AddDnsName(hote);
            demandeCertificat.CertificateExtensions.Add(nomsAlternatifs.Build());
            commande = await AttendreAsync(adresseCommande, ["pending"], annulation);

            if ((string?)commande["status"] == "ready")
            {
                await EnvoyerAsync(
                    (string)commande["finalize"]!,
                    new { csr = EnBase64(demandeCertificat.CreateSigningRequest()) },
                    annulation
                );
            }

            commande = await AttendreAsync(adresseCommande, ["ready", "processing"], annulation);

            if ((string?)commande["status"] != "valid")
            {
                throw new DomaineException("L'autorité n'a pas délivré le certificat.");
            }

            var pem = (await EnvoyerAsync((string)commande["certificate"]!, null, annulation)).Body;
            var chaine = new X509Certificate2Collection();
            chaine.ImportFromPem(pem);
            // Le premier est le nôtre ; les suivants le relient à l'autorité.
            var propre = chaine[0].CopyWithPrivateKey(cle);
            chaine[0].Dispose();
            chaine[0] = propre;
            return chaine;
        }
        catch (HttpRequestException erreur)
        {
            throw new DomaineException("L'autorité de certification est injoignable : " + erreur.Message);
        }
        catch (TaskCanceledException) when (!annulation.IsCancellationRequested)
        {
            throw new DomaineException("L'autorité de certification ne répond pas.");
        }
    }
}
