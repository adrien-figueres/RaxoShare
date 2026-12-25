using RaxoShare.Commun;

namespace RaxoShare.Network.Tests;

public class TestsVersion
{
    [Theory]
    [InlineData("0.17.1", "00.017.001")]
    [InlineData("12.255.999", "12.255.999")]
    public void LaVersionAfficheeRemplitSesChiffresEtResteComparable(string numero, string attendu)
    {
        var version = Version.Parse(numero);

        Assert.Equal(attendu, VersionRaxo.Format(version));
        // Les launchers déjà installés relisent ce texte pour savoir si une mise à jour existe.
        Assert.Equal(version, Version.Parse(attendu));
    }
}
