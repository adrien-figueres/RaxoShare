using RaxoShare.Commun;
using RaxoShare.Network.Serveur;

namespace RaxoShare.Network.Tests;

/// <summary>Chemins montrés dans le backoffice quand le serveur tourne dans Docker.</summary>
public class TestsCheminsHote
{
    /// <summary>Lignes relevées dans un conteneur de Docker Desktop, sous Windows.</summary>
    static readonly string[] MontagesWindows =
    [
        "1254 736 0:138 / / ro,relatime - overlay overlay rw,lowerdir=/var/lib/a",
        @"1264 1254 0:74 /Mes\040projets/Raxoshare/jeux /jeux rw,noatime - 9p D:\134 rw,aname=drvfs;path=D:\;uid=0;gid=0",
        @"1265 1254 0:74 /Mes\040projets/Raxoshare/releases /releases ro,noatime - 9p D:\134 rw,aname=drvfs;path=D:\;uid=0",
        "1267 1254 0:164 / /tmp rw,nosuid - tmpfs tmpfs rw",
        "1268 1254 8:48 /docker/volumes/raxo-data/_data /data rw,relatime - ext4 /dev/sdd rw",
        "1269 1254 8:48 /docker/containers/a/hosts /etc/hosts rw,relatime - ext4 /dev/sdd rw",
        @"1271 1254 0:75 /Emulateurs /library/Emulateurs rw,noatime - 9p E:\134 rw,aname=drvfs;path=E:\;uid=0;gid=0",
        @"1272 1254 0:75 /Launchbox/Data /library/Launchbox/Data ro,noatime - 9p E:\134 rw,aname=drvfs;path=E:\;uid=0",
        @"1273 1254 0:75 /Launchbox/Images /library/Launchbox/Images rw,noatime - 9p E:\134 rw,aname=drvfs;path=E:\;uid=0",
    ];

    static readonly string[] MontagesLinux =
    [
        "10 1 8:1 /srv/jeux/Emulateurs /library/Emulateurs rw,relatime - ext4 /dev/sda1 rw",
        "11 1 8:1 /srv/films /films rw,relatime - ext4 /dev/sda1 rw",
    ];

    [Theory]
    [InlineData("/library/Emulateurs", @"E:\Emulateurs")]
    [InlineData("/library/Emulateurs/PC/Mon jeu", @"E:\Emulateurs\PC\Mon jeu")]
    [InlineData("/library/Launchbox", @"E:\Launchbox")]
    [InlineData("/library/Launchbox/Images", @"E:\Launchbox\Images")]
    [InlineData("/library", @"E:\")]
    [InlineData("/jeux", @"D:\Mes projets\Raxoshare\jeux")]
    public void CheminWindows_AllerEtRetour(string cheminServeur, string cheminReel)
    {
        var chemins = new CheminsHote(MontagesWindows, null);

        Assert.Equal(cheminReel, chemins.VersHote(cheminServeur));
        Assert.Equal(cheminServeur, chemins.VersServeur(cheminReel));
    }

    [Fact]
    public void Windows_SaisiesTolereesEtDossiersInternes()
    {
        var chemins = new CheminsHote(MontagesWindows, "/library=Z:|/jeux=./jeux");

        Assert.Equal("/library/Emulateurs/PC", chemins.VersServeur("e:/emulateurs/PC/"));
        Assert.Equal("/library/Emulateurs", chemins.VersServeur("/library/Emulateurs"));
        Assert.Equal("/data/media", chemins.VersHote("/data/media"));
        Assert.Equal("/libraryAutre", chemins.VersHote("/libraryAutre"));
        Assert.Equal(@"E:\", chemins.Disque("/library/Emulateurs"));
        Assert.True(chemins.EstIntermediaire("/library/Launchbox"));
        Assert.False(chemins.EstIntermediaire("/library/Launchbox/Images"));
        Assert.False(chemins.EstIntermediaire("/data"));
        Assert.Equal(["/jeux", "/library"], chemins.Racines);
    }

    [Theory]
    [InlineData(@"C:\Jeux")]
    [InlineData(@"E:\Films")]
    [InlineData(@"E:\EmulateursAnciens")]
    public void Windows_DossierNonDonneADocker_EstExplique(string chemin)
    {
        var chemins = new CheminsHote(MontagesWindows, null);
        var refus = Assert.Throws<RefusException>(() => chemins.VersServeur(chemin));

        Assert.Contains("compose.yaml", refus.Message);
    }

    [Fact]
    public void Linux_CheminsDeclaresParCompose()
    {
        var chemins = new CheminsHote(MontagesLinux, "/library=/srv/jeux/|/jeux=./jeux");

        Assert.Equal("/srv/jeux/Emulateurs/PC", chemins.VersHote("/library/Emulateurs/PC"));
        Assert.Equal("/library/Emulateurs/PC", chemins.VersServeur("/srv/jeux/Emulateurs/PC"));
        Assert.Equal("/films", chemins.VersHote("/films"));
        Assert.Equal(["/library", "/films"], chemins.Racines);
    }

    [Fact]
    public void ParentsContradictoires_NeSontPasDeduits()
    {
        string[] montages =
        [
            @"1 1 0:1 /Emulateurs /library/Emulateurs rw - 9p E:\134 rw,aname=drvfs;path=E:\;uid=0",
            @"2 1 0:2 /Images /library/Images rw - 9p F:\134 rw,aname=drvfs;path=F:\;uid=0",
        ];

        var chemins = new CheminsHote(montages, null);

        Assert.Equal("/library", chemins.VersHote("/library"));
        Assert.Equal(@"F:\Images", chemins.VersHote("/library/Images"));
    }

    [Fact]
    public void SansDocker_RienNeChange()
    {
        Assert.Equal(@"C:\Jeux", CheminsHote.Aucun.VersServeur(@"C:\Jeux"));
        Assert.Equal(@"C:\Jeux", CheminsHote.Aucun.VersHote(@"C:\Jeux"));
    }
}
