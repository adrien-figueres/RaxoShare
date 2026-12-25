using System.Security.Cryptography;
using System.Text;
using SkiaSharp;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Images réduites, gardées dans « miniatures ». Tout est redessiné : une image piégée ou ses métadonnées ne ressortent
/// pas.
/// </summary>
public sealed class Miniatures
{
    public static readonly int[] Widths = [320, 640, 1600];

    const long MaxPixels = 120_000_000;
    const long MaxOctets = 80L << 20;

    static readonly TimeSpan Garder = TimeSpan.FromDays(60);
    readonly string _dossier;

    // Décoder une photo prend beaucoup de mémoire : deux à la fois.
    readonly SemaphoreSlim _acces = new(2);

    public Miniatures(string donnees)
    {
        _dossier = Path.Combine(Path.GetFullPath(donnees), "miniatures");
        Directory.CreateDirectory(_dossier);

        _ = Task.Run(() =>
        {
            foreach (var fichier in new DirectoryInfo(_dossier).EnumerateFiles())
            {
                try
                {
                    if (fichier.LastWriteTimeUtc < DateTime.UtcNow - Garder)
                    {
                        fichier.Delete();
                    }
                }
                catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException) { }
            }
        });
    }

    /// <summary>
    /// Chemin de l'image réduite, ou null si le fichier n'est pas une image lisible. transparent garde la transparence
    /// d'un logo.
    /// </summary>
    public async Task<string?> GetAsync(
        string fichier,
        int largeurCourante,
        CancellationToken annulation,
        bool transparent = false
    )
    {
        largeurCourante = Widths.FirstOrDefault(largeur => largeur >= largeurCourante, Widths[^1]);
        var source = new FileInfo(fichier);

        if (!source.Exists || source.Length > MaxOctets)
        {
            return null;
        }

        string miniature = CheminPour(source, largeurCourante, transparent);

        if (File.Exists(miniature))
        {
            return miniature;
        }

        await _acces.WaitAsync(annulation);

        try
        {
            // Une autre demande a pu la créer pendant l'attente.
            if (File.Exists(miniature))
            {
                return miniature;
            }

            byte[]? image = await Task.Run(() => RedessinerFichier(source, largeurCourante, transparent), annulation);

            if (image is null)
            {
                return null;
            }

            string provisoire = $"{miniature}.{Guid.NewGuid():n}";
            await File.WriteAllBytesAsync(provisoire, image, CancellationToken.None);
            File.Move(provisoire, miniature, true);

            return miniature;
        }
        catch (IOException)
        {
            return null;
        }
        finally
        {
            _acces.Release();
        }
    }

    /// <summary>Le nom dépend du contenu et du format : un fichier modifié reçoit une nouvelle miniature.</summary>
    string CheminPour(FileInfo source, int largeur, bool transparent)
    {
        string signature = $"{source.FullName}|{source.Length}|{source.LastWriteTimeUtc.Ticks}|{largeur}";

        if (transparent)
        {
            signature += "|png";
        }

        string nom = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(signature)))[..40];

        return Path.Combine(_dossier, nom + (transparent ? ".png" : ".jpg"));
    }

    static byte[]? RedessinerFichier(FileInfo source, int largeur, bool transparent)
    {
        using var flux = source.OpenRead();

        return Redraw(flux, largeur, transparent);
    }

    /// <summary>
    /// Redessine une image à la largeur voulue, dans le bon sens. Null si elle est illisible ou démesurée.
    /// </summary>
    public static byte[]? Redraw(Stream source, int largeur, bool transparent)
    {
        using var codec = SKCodec.Create(source);

        if (
            codec is null
            || codec.Info.Width <= 0
            || codec.Info.Height <= 0
            || (long)codec.Info.Width * codec.Info.Height > MaxPixels
        )
        {
            return null;
        }

        var pivotee =
            codec.EncodedOrigin
            is SKEncodedOrigin.LeftTop
                or SKEncodedOrigin.RightTop
                or SKEncodedOrigin.RightBottom
                or SKEncodedOrigin.LeftBottom;

        var affiches = pivotee ? codec.Info.Height : codec.Info.Width;
        // Un JPEG se décode directement plus petit, ce qui va beaucoup plus vite.
        var taille = codec.GetScaledDimensions(Math.Min(1f, (float)largeur / affiches));

        using var entier = new SKBitmap(
            new SKImageInfo(taille.Width, taille.Height, SKColorType.Rgba8888, SKAlphaType.Premul)
        );

        if (
            codec.GetPixels(entier.Info, entier.GetPixels())
            is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)
        )
        {
            return null;
        }

        int largeurCourante = taille.Width;
        int hauteur = taille.Height;
        int largeurOrigine = pivotee ? hauteur : largeurCourante;
        int hauteurOrigine = pivotee ? largeurCourante : hauteur;
        var echelle = Math.Min(1f, (float)largeur / largeurOrigine);

        using var surface = SKSurface.Create(
            new SKImageInfo(
                Math.Max(1, (int)(largeurOrigine * echelle)),
                Math.Max(1, (int)(hauteurOrigine * echelle)),
                SKColorType.Rgba8888,
                SKAlphaType.Premul
            )
        );

        if (surface is null)
        {
            return null;
        }

        var toile = surface.Canvas;
        toile.Clear(transparent ? SKColors.Transparent : new SKColor(0x1d, 0x15, 0x1a));
        toile.Scale(echelle);

        toile.Concat(
            codec.EncodedOrigin switch
            {
                SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, largeurCourante, 0, 1, 0, 0, 0, 1),
                SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, largeurCourante, 0, -1, hauteur, 0, 0, 1),
                SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, hauteur, 0, 0, 1),
                SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightTop => new SKMatrix(0, -1, hauteur, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, hauteur, -1, 0, largeurCourante, 0, 0, 1),
                SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, largeurCourante, 0, 0, 1),
                _ => SKMatrix.Identity,
            }
        );

        using (var image = SKImage.FromBitmap(entier))
        {
            toile.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), null);
        }

        using var resultat = surface.Snapshot();
        using var donnees = resultat.Encode(transparent ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, 86);
        return donnees?.ToArray();
    }
}
