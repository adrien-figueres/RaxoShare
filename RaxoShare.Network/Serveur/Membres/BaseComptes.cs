using System.Text.Json;
using System.Text.Json.Serialization;
using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Données enregistrées dans un fichier JSON, réécrit de façon atomique.</summary>
public sealed class BaseComptes
{
    public sealed class LegacyAccount
    {
        public string User { get; set; } = "";
        public string Salt { get; set; } = "";
        public string Hash { get; set; } = "";
    }

    /// <summary>Rôle créé dans le backoffice, ou apparence choisie pour un rôle d'origine (même identifiant).</summary>
    public sealed class RoleEnregistre
    {
        public string Id { get; set; } = DepotMembres.NewId();
        public string Name { get; set; } = "";
        public string Color { get; set; } = Palette.Colors[0];
        public string Icon { get; set; } = "";
        public string Level { get; set; } = Commun.Roles.Member;
    }

    public List<RoleEnregistre> CustomRoles { get; set; } = [];

    /// <summary>Compte unique de la version 0.1, converti au chargement.</summary>
    public LegacyAccount? Account { get; set; }
    public List<Compte> Users { get; set; } = [];
    public List<SessionCompte> Sessions { get; set; } = [];
    public List<Appareil> Devices { get; set; } = [];
    public string Invite { get; set; } = "";
    public bool AllowGuests { get; set; } = true;
    public bool GuestsCanInstall { get; set; }

    /// <summary>Actions de modération et d'administration, la plus récente en premier.</summary>
    public List<EntreeJournal> Log { get; set; } = [];

    [JsonIgnore]
    public string File { get; private set; } = "";

    static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static BaseComptes Load(string fichier)
    {
        BaseComptes comptes;

        if (System.IO.File.Exists(fichier))
        {
            comptes = JsonSerializer.Deserialize<BaseComptes>(System.IO.File.ReadAllText(fichier)) ?? new();
        }
        else
        {
            comptes = new();
        }

        comptes.File = fichier;

        if (comptes.Account is { } ancienCompte)
        {
            System.IO.File.Copy(fichier, fichier + ".v0.1.bak", true);

            var proprietaire = new Compte
            {
                Login = ancienCompte.User,
                Name = ancienCompte.User,
                Salt = ancienCompte.Salt,
                Hash = ancienCompte.Hash,
                Role = Roles.Founder,
            };

            comptes.Users.Add(proprietaire);

            foreach (var session in comptes.Sessions)
            {
                session.UserId = proprietaire.Id;
            }

            foreach (var appareil in comptes.Devices)
            {
                appareil.UserId = proprietaire.Id;
            }

            comptes.Account = null;
            comptes.Save();
        }

        if (comptes.Users.Any(membre => membre.Owner is not null))
        {
            System.IO.File.Copy(fichier, fichier + ".v0.2.bak", true);

            foreach (var membre in comptes.Users)
            {
                if (membre.Owner == true)
                {
                    membre.Role = Roles.Founder;
                }

                membre.Owner = null;
            }

            comptes.Save();
        }

        return comptes;
    }

    public void Attach(string fichier) => File = fichier;

    public void Save()
    {
        System.IO.File.WriteAllText(File + ".tmp", JsonSerializer.Serialize(this, Options));
        System.IO.File.Move(File + ".tmp", File, true);
    }
}
