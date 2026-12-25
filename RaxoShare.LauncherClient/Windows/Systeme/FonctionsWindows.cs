using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace RaxoShare.LauncherClient;

/// <summary>Son, raccourci global et images : ce qui passe directement par Windows.</summary>
static class FonctionsWindows
{
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern bool PlaySoundW(IntPtr son, IntPtr module, uint options);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterHotKey(IntPtr fenetreCible, int id, uint modificateurs, uint cle);

    [DllImport("user32.dll")]
    static extern int GetMessageW(out Msg message, IntPtr fenetreCible, uint minimum, uint maximum);

    [DllImport("user32.dll")]
    static extern bool PostThreadMessageW(uint filExecution, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr fenetreCible, out uint idProcessus);

    [DllImport("user32.dll")]
    static extern bool GetClientRect(IntPtr fenetreCible, out Rect zone);

    [DllImport("user32.dll")]
    static extern bool ClientToScreen(IntPtr fenetreCible, ref Pt point);

    [DllImport("user32.dll")]
    static extern bool SystemParametersInfoW(uint action, uint parametre, out bool valeur, uint options);

    [StructLayout(LayoutKind.Sequential)]
    struct Pt
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Msg
    {
        public IntPtr Wnd;
        public uint Id;

        public IntPtr W;
        public IntPtr L;

        public uint Time;
        public Pt P;
    }

    // Les sons restent épinglés en mémoire : Windows les lit pendant qu'ils sont joués.
    static readonly Dictionary<string, IntPtr> Sons = [];

    public static void Play(string nom)
    {
        if (!Sons.TryGetValue(nom, out var donnees))
        {
            using var flux = Avalonia.Platform.AssetLoader.Open(new Uri($"avares://RaxoShare/Assets/{nom}.wav"));
            var octets = new byte[flux.Length];
            flux.ReadExactly(octets);
            Sons[nom] = donnees = Marshal.AllocHGlobal(octets.Length);
            Marshal.Copy(octets, 0, donnees, octets.Length);
        }

        PlaySoundW(donnees, IntPtr.Zero, 0x0004 | 0x0001 | 0x0002); // mémoire, asynchrone, sans son par défaut
    }

    public static void StopSound() => PlaySoundW(IntPtr.Zero, IntPtr.Zero, 0);

    /// <summary>Faux si l'utilisateur a désactivé les animations dans Windows.</summary>
    public static bool Animations => !SystemParametersInfoW(0x1042, 0, out var actif, 0) || actif;

    /// <summary>Écoute Ctrl+F12 dans tout Windows, seulement pendant qu'un jeu tourne.</summary>
    public sealed class CaptureKey : IDisposable
    {
        readonly ManualResetEventSlim _pret = new();
        uint _filExecution;
        public bool Registered { get; private set; }

        public CaptureKey(Action appui)
        {
            new Thread(() =>
            {
                _filExecution = GetCurrentThreadId();
                Registered = RegisterHotKey(IntPtr.Zero, 1, 0x0002 | 0x4000, 0x7B); // Ctrl, sans répétition, F12
                _pret.Set();

                // Le raccourci est libéré par Windows à la fin du thread.
                while (Registered && GetMessageW(out var message, IntPtr.Zero, 0, 0) > 0)
                {
                    if (message.Id == 0x0312)
                    {
                        appui();
                    }
                }
            })
            {
                IsBackground = true,
            }.Start();

            _pret.Wait();
        }

        public void Dispose() => PostThreadMessageW(_filExecution, 0x0012, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>Capture uniquement la fenêtre du jeu, et seulement si elle est au premier plan :
    /// le reste de l'écran n'apparaît jamais.</summary>
    public static bool CaptureGame(int idProcessus, string fichier)
    {
        var fenetreCible = GetForegroundWindow();
        GetWindowThreadProcessId(fenetreCible, out var idProcessusCourants);

        if (
            idProcessusCourants != idProcessus
            || !GetClientRect(fenetreCible, out var zone)
            || zone.Right < 100
            || zone.Bottom < 100
        )
        {
            return false;
        }

        var origine = new Pt();
        ClientToScreen(fenetreCible, ref origine);
        using var capture = new Bitmap(zone.Right, zone.Bottom, PixelFormat.Format24bppRgb);

        using (var dessin = Graphics.FromImage(capture))
        {
            dessin.CopyFromScreen(origine.X, origine.Y, 0, 0, capture.Size);
        }

        File.WriteAllBytes(fichier, EncoderImage(capture, 2560, 1440, false));
        return true;
    }

    /// <summary>
    /// Prépare une image choisie par l'utilisateur : recadrée, réduite, et sans ses métadonnées (lieu, appareil…).
    /// </summary>
    public static byte[] PrepareImage(string fichier, int largeur, int hauteur)
    {
        using var image = Image.FromFile(fichier);

        if (image.PropertyIdList.Contains(0x0112))
        {
            image.RotateFlip(
                image.GetPropertyItem(0x0112)!.Value![0] switch
                {
                    3 => RotateFlipType.Rotate180FlipNone,
                    6 => RotateFlipType.Rotate90FlipNone,
                    8 => RotateFlipType.Rotate270FlipNone,
                    _ => RotateFlipType.RotateNoneFlipNone,
                }
            );
        }

        return EncoderImage(image, largeur, hauteur, true);
    }

    static byte[] EncoderImage(Image image, int largeur, int hauteur, bool recadrer)
    {
        double echelleX = (double)largeur / image.Width;
        double echelleY = (double)hauteur / image.Height;
        var echelle = recadrer ? Math.Max(echelleX, echelleY) : Math.Min(1, Math.Min(echelleX, echelleY));
        int largeurCourante = (int)Math.Round(image.Width * echelle);
        int hauteurCourante = (int)Math.Round(image.Height * echelle);

        using var sortie = new Bitmap(
            recadrer ? largeur : largeurCourante,
            recadrer ? hauteur : hauteurCourante,
            PixelFormat.Format24bppRgb
        );

        using (var dessin = Graphics.FromImage(sortie))
        {
            dessin.InterpolationMode = InterpolationMode.HighQualityBicubic;
            dessin.PixelOffsetMode = PixelOffsetMode.HighQuality;

            dessin.DrawImage(
                image,
                (sortie.Width - largeurCourante) / 2,
                (sortie.Height - hauteurCourante) / 2,
                largeurCourante,
                hauteurCourante
            );
        }

        using var memoire = new MemoryStream();
        using var parametres = new EncoderParameters(1);
        parametres.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);

        sortie.Save(
            memoire,
            ImageCodecInfo.GetImageEncoders().First(codec => codec.FormatID == ImageFormat.Jpeg.Guid),
            parametres
        );

        return memoire.ToArray();
    }
}
