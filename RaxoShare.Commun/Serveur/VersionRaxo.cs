using System.Reflection;

namespace RaxoShare.Commun;

/// <summary>Version affichée : majeure sur 2 chiffres, mineure sur 3, build sur 3 (« 00.017.001 »).</summary>
public static class VersionRaxo
{
    public static string Format(Version version) => $"{version.Major:00}.{version.Minor:000}.{version.Build:000}";

    public static string Of(Assembly programme) => Format(programme.GetName().Version!);
}
