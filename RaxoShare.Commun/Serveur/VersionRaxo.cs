using System.Reflection;

namespace RaxoShare.Commun;

/// <summary>Version affichée : majeure sur 1 chiffre, mineure sur 3, build sur 2 (« 1.000.01 »).</summary>
public static class VersionRaxo
{
    public static string Format(Version version) => $"{version.Major}.{version.Minor:000}.{version.Build:00}";

    public static string Of(Assembly programme) => Format(programme.GetName().Version!);

    /// <summary>Version d'un autre programme, inscrite dans celui-ci à la compilation (AssemblyMetadata du .csproj).</summary>
    public static string OfMetadata(Assembly programme, string nom)
    {
        foreach (var information in programme.GetCustomAttributes<AssemblyMetadataAttribute>())
        {
            if (information.Key == nom)
            {
                return Format(Version.Parse(information.Value!));
            }
        }

        throw new InvalidOperationException($"{nom} est absent de {programme.GetName().Name}.");
    }
}
