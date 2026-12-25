namespace RaxoShare.Network.Serveur;

/// <summary>
/// Personne qui ouvre un dossier partagé. Role : rôle d'origine, dont elle a les droits. RoleId : rôle créé dans le
/// backoffice, ou le même que Role. Compte est null pour un invité.
/// </summary>
public sealed record IdentiteDossiers(string? Compte, string Role, string RoleId)
{
    /// <summary>N'importe qui ayant ce rôle, sans compte précis.</summary>
    public static IdentiteDossiers DuRole(string role)
    {
        return new IdentiteDossiers(null, role, role);
    }
}
