namespace RaxoShare.Commun;

/// <summary>
/// Rôles, du plus élevé au plus bas. On n'agit que sur un compte de rang inférieur, sauf les fondateurs, qui agissent
/// sur tous les autres.
/// </summary>
public static class Roles
{
    public const string Founder = "founder";
    public const string Admin = "admin";
    public const string Moderator = "moderator";
    public const string Member = "member";
    public const string Guest = "guest";

    /// <summary>Rôles qu'un compte peut recevoir.</summary>
    public static readonly string[] All = [Founder, Admin, Moderator, Member];

    public static int Rank(string? role) =>
        role switch
        {
            Founder => 4,
            Admin => 3,
            Moderator => 2,
            Member => 1,
            _ => 0,
        };

    public static bool AtLeast(string? role, string minimum) => Rank(role) >= Rank(minimum);

    public static bool CanActOn(string? acteur, string? cible) => acteur == Founder || Rank(acteur) > Rank(cible);

    public static string Name(string? role) =>
        role switch
        {
            Founder => "Fondateur",
            Admin => "Administrateur",
            Moderator => "Modérateur",
            Member => "Membre",
            _ => "Invité",
        };
}
