namespace RaxoShare.Commun;

public record DemandeConnexion(string User, string Password, string? DeviceName);

public record ReponseConnexion(string? Token, string? DeviceId);

public record DemandeInvite(string? DeviceName);

public record DemandeInscription(string Invite, string User, string Name, string Password, string? DeviceName);

public record DemandeMotDePasse(string Current, string New);

/// <summary>Nouvel identifiant de connexion ; le mot de passe confirme que c'est bien la personne.</summary>
public record DemandeIdentifiant(string Login, string Password);
