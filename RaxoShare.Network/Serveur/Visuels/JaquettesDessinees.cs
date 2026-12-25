using System.Security.Cryptography;
using System.Text;
using SkiaSharp;

namespace RaxoShare.Network.Serveur;

/// <summary>
/// Jaquettes dessinées pour les jeux PC sans image : le titre, l'icône du programme, et un fond de la couleur de cette
/// icône.
/// </summary>
public sealed class JaquettesDessinees
{
    const int Largeur = 600;
    const int Hauteur = 844; // proportions d'un boîtier de DVD

    const string Style = "1"; // à changer si le dessin change
    readonly string _dossier;

    static readonly Lazy<SKTypeface> Police = new(() =>
    {
        using var flux = typeof(JaquettesDessinees).Assembly.GetManifestResourceStream("Fredoka-SemiBold.ttf")!;
        return SKTypeface.FromStream(flux) ?? SKTypeface.Default;
    });

    public JaquettesDessinees(string donnees)
    {
        _dossier = Path.Combine(Path.GetFullPath(donnees), "jaquettes");
        Directory.CreateDirectory(_dossier);
    }

    /// <summary>Chemin de la jaquette, dessinée une seule fois par titre et par icône.</summary>
    public string? Draw(string titre, byte[]? icone)
    {
        var cle = Convert.ToHexStringLower(
            SHA256.HashData([.. Encoding.UTF8.GetBytes(Style + titre + "\n"), .. icone ?? []])
        )[..40];

        var fichier = Path.Combine(_dossier, cle + ".jpg");

        if (File.Exists(fichier))
        {
            return fichier;
        }

        try
        {
            using var image = DecoderImage(icone);
            var temporaire = $"{fichier}.{Guid.NewGuid():n}";
            File.WriteAllBytes(temporaire, Peindre(titre, image));
            File.Move(temporaire, fichier, true);
            return fichier;
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    static SKBitmap? DecoderImage(byte[]? icone)
    {
        if (icone is null)
        {
            return null;
        }

        using var donnees = SKData.CreateCopy(icone);
        using var codec = SKCodec.Create(donnees);

        if (
            codec is null
            || codec.Info.Width is < 16 or > 1024
            || codec.Info.Height is < 16 or > 1024
        )
        {
            return null;
        }

        var image = new SKBitmap(
            new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul)
        );

        if (codec.GetPixels(image.Info, image.GetPixels()) is SKCodecResult.Success or SKCodecResult.IncompleteInput)
        {
            return image;
        }

        image.Dispose();
        return null;
    }

    /// <summary>
    /// Teinte la plus présente de l'icône ; sans couleur franche, une teinte tirée du titre, toujours la même.
    /// </summary>
    static float Teinte(SKBitmap? icone, string titre)
    {
        var bins = new float[24];

        if (icone is not null)
        {
            for (var y = 0; y < icone.Height; y += Math.Max(1, icone.Height / 48))
            {
                for (var x = 0; x < icone.Width; x += Math.Max(1, icone.Width / 48))
                {
                    var couleur = icone.GetPixel(x, y);

                    if (couleur.Alpha < 128)
                    {
                        continue;
                    }

                    couleur.ToHsv(out var teinte, out var saturation, out var valeur);

                    if (saturation > 25 && valeur > 20)
                    {
                        bins[(int)(teinte / 15) % 24] += saturation * valeur / 10000;
                    }
                }
            }
        }

        var haut = Array.IndexOf(bins, bins.Max());
        return bins[haut] > 1 ? haut * 15 + 7 : SHA256.HashData(Encoding.UTF8.GetBytes(titre))[0] / 256f * 360;
    }

    static byte[] Peindre(string titre, SKBitmap? icone)
    {
        var teinte = Teinte(icone, titre);

        using var surface = SKSurface.Create(
            new SKImageInfo(Largeur, Hauteur, SKColorType.Rgba8888, SKAlphaType.Premul)
        );

        var toile = surface.Canvas;

        using (
            var pinceauFond = new SKPaint
            {
                Shader = SKShader.CreateLinearGradient(
                    new(0, 0),
                    new(Largeur * .55f, Hauteur),
                    [SKColor.FromHsv(teinte, 62, 74), SKColor.FromHsv((teinte + 24) % 360, 78, 30)],
                    null,
                    SKShaderTileMode.Clamp
                ),
            }
        )
        {
            toile.DrawRect(0, 0, Largeur, Hauteur, pinceauFond);
        }

        // Grande icône estompée en fond : chaque jaquette garde un décor à elle.
        var lissage = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);

        if (icone is not null)
        {
            using var image = SKImage.FromBitmap(icone);

            using var fantome = new SKPaint
            {
                ImageFilter = SKImageFilter.CreateBlur(26, 26),
                Color = SKColors.White.WithAlpha(80),
            };

            toile.DrawImage(image, SKRect.Create(-150, 150, 900, 900), lissage, fantome);

            using var halo = new SKPaint
            {
                Shader = SKShader.CreateRadialGradient(
                    new(Largeur / 2f, 530),
                    330,
                    [SKColors.White.WithAlpha(70), SKColors.Transparent],
                    null,
                    SKShaderTileMode.Clamp
                ),
            };

            toile.DrawRect(0, 0, Largeur, Hauteur, halo);
            // Une petite icône n'est pas agrandie à l'excès : elle deviendrait floue.
            float taille = Math.Min(340, Math.Max(150, icone.Width * 1.7f));
            float x = (Largeur - taille) / 2;
            float y = 530 - taille / 2;

            using var ombre = new SKPaint
            {
                ImageFilter = SKImageFilter.CreateDropShadow(0, 16, 18, 18, SKColors.Black.WithAlpha(130)),
            };

            toile.DrawImage(
                image,
                SKRect.Create(x, y, taille, taille),
                icone.Width < 40 ? new SKSamplingOptions(SKFilterMode.Nearest) : lissage,
                ombre
            );
        }
        else
        {
            using var soleil = new SKPaint
            {
                Color = SKColor.FromHsv((teinte + 40) % 360, 50, 100).WithAlpha(170),
                IsAntialias = true,
            };

            toile.DrawCircle(Largeur * .8f, Hauteur * .84f, 210, soleil);
        }

        // Le titre, aussi grand que possible sur quatre lignes.
        List<string> lignes = [];
        float tailleTexte = 92;
        using var police = new SKFont(Police.Value, tailleTexte) { Edging = SKFontEdging.Antialias, Subpixel = true };

        for (; tailleTexte >= 30; tailleTexte -= 4)
        {
            police.Size = tailleTexte;
            lignes = Envelopper(titre, police, Largeur - 108);

            if (
                lignes.Count <= 4
                && lignes.Count * tailleTexte * 1.06f <= 262
                && lignes.All(ligne => police.MeasureText(ligne) <= Largeur - 108)
            )
            {
                break;
            }
        }

        using var encre = new SKPaint
        {
            Color = SKColors.White,
            IsAntialias = true,
            ImageFilter = SKImageFilter.CreateDropShadow(0, 4, 7, 7, SKColors.Black.WithAlpha(110)),
        };

        var ligneCourante = 58 + tailleTexte * .8f;

        foreach (var ligneVoulue in lignes.Take(5))
        {
            toile.DrawText(ligneVoulue, 54, ligneCourante, SKTextAlign.Left, police, encre);
            ligneCourante += tailleTexte * 1.06f;
        }

        using var resultat = surface.Snapshot();
        using var donnees = resultat.Encode(SKEncodedImageFormat.Jpeg, 90);
        return donnees.ToArray();
    }

    static List<string> Envelopper(string texte, SKFont police, float largeur)
    {
        var lignes = new List<string>();
        var ligne = "";

        foreach (var mot in texte.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var suivant = ligne == "" ? mot : ligne + " " + mot;

            if (ligne != "" && police.MeasureText(suivant) > largeur)
            {
                lignes.Add(ligne);
                ligne = mot;
            }
            else
            {
                ligne = suivant;
            }
        }

        if (ligne != "")
        {
            lignes.Add(ligne);
        }

        return lignes;
    }
}
