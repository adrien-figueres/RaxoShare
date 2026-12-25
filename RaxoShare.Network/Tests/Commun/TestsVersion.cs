using RaxoShare.Commun;

namespace RaxoShare.Network.Tests;

public class TestsVersion
{
    [Theory]
    [InlineData("0.17.1", "00.017.01")]
    [InlineData("1.0.1", "01.000.01")]
    [InlineData("1.1.1", "01.001.01")]
    [InlineData("99.255.99", "99.255.99")]
    public void LaVersionAfficheeRemplitSesChiffresEtResteComparable(string numero, string attendu)
    {
        var version = Version.Parse(numero);

        Assert.Equal(attendu, VersionRaxo.Format(version));
        // Les launchers déjà installés relisent ce texte pour savoir si une mise à jour existe.
        Assert.Equal(version, Version.Parse(attendu));
    }
}
