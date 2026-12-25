using System.Runtime.InteropServices;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Une sortie audio de Windows, qui joue un son à la fois. Sans carte son, elle reste muette. À n'utiliser que depuis le
/// fil de LecteurSons.
/// </summary>
sealed class VoixSon
{
    const uint SortieParDefaut = 0xFFFFFFFF;
    const ushort FormatPcm = 1;
    const ushort OctetsParEchantillon = 2;
    const uint LectureTerminee = 1;

    static readonly uint TailleEntete = (uint)Marshal.SizeOf<EnteteSon>();

    IntPtr _sortie;
    IntPtr _entete;
    IntPtr _donnees;

    [DllImport("winmm.dll")]
    static extern uint waveOutOpen(
        out IntPtr sortie,
        uint appareil,
        ref FormatSon format,
        IntPtr rappel,
        IntPtr contexte,
        uint options
    );

    [DllImport("winmm.dll")]
    static extern uint waveOutPrepareHeader(IntPtr sortie, IntPtr entete, uint taille);

    [DllImport("winmm.dll")]
    static extern uint waveOutUnprepareHeader(IntPtr sortie, IntPtr entete, uint taille);

    [DllImport("winmm.dll")]
    static extern uint waveOutWrite(IntPtr sortie, IntPtr entete, uint taille);

    [DllImport("winmm.dll")]
    static extern uint waveOutReset(IntPtr sortie);

    [DllImport("winmm.dll")]
    static extern uint waveOutClose(IntPtr sortie);

    /// <summary>Structure WAVEFORMATEX de Windows.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct FormatSon
    {
        public ushort Format;
        public ushort Voies;
        public uint Cadence;
        public uint OctetsParSeconde;
        public ushort Alignement;
        public ushort Bits;
        public ushort Supplement;
    }

    /// <summary>Structure WAVEHDR de Windows.</summary>
    [StructLayout(LayoutKind.Sequential)]
    struct EnteteSon
    {
        public IntPtr Donnees;
        public uint Longueur;
        public uint Enregistres;
        public IntPtr Contexte;
        public uint Options;
        public uint Boucles;
        public IntPtr Suivant;
        public IntPtr Reserve;
    }

    public bool EstOuverte => _sortie != IntPtr.Zero;

    /// <summary>Vrai si aucun son n'est en cours sur cette voix.</summary>
    public bool EstLibre
    {
        get
        {
            if (_entete == IntPtr.Zero)
            {
                return true;
            }

            EnteteSon entete = Marshal.PtrToStructure<EnteteSon>(_entete);
            return (entete.Options & LectureTerminee) != 0;
        }
    }

    public void Jouer(short[] echantillons)
    {
        Liberer();

        if (!Ouvrir())
        {
            return;
        }

        int longueur = echantillons.Length * OctetsParEchantillon;

        // Windows lit cette mémoire pendant le son : elle n'est rendue qu'au son suivant ou à la fermeture.
        _donnees = Marshal.AllocHGlobal(longueur);
        Marshal.Copy(echantillons, 0, _donnees, echantillons.Length);

        var entete = new EnteteSon { Donnees = _donnees, Longueur = (uint)longueur };
        _entete = Marshal.AllocHGlobal((int)TailleEntete);
        Marshal.StructureToPtr(entete, _entete, false);

        uint erreur = waveOutPrepareHeader(_sortie, _entete, TailleEntete);

        if (erreur == 0)
        {
            erreur = waveOutWrite(_sortie, _entete, TailleEntete);
        }

        if (erreur != 0)
        {
            // Casque débranché, par exemple : la sortie sera rouverte au prochain son.
            Fermer();
        }
    }

    public void Fermer()
    {
        Liberer();

        if (_sortie != IntPtr.Zero)
        {
            waveOutClose(_sortie);
            _sortie = IntPtr.Zero;
        }
    }

    bool Ouvrir()
    {
        if (_sortie != IntPtr.Zero)
        {
            return true;
        }

        var format = new FormatSon
        {
            Format = FormatPcm,
            Voies = 1,
            Cadence = SynthetiseurSons.Cadence,
            OctetsParSeconde = SynthetiseurSons.Cadence * OctetsParEchantillon,
            Alignement = OctetsParEchantillon,
            Bits = 8 * OctetsParEchantillon,
        };

        uint erreur = waveOutOpen(out _sortie, SortieParDefaut, ref format, IntPtr.Zero, IntPtr.Zero, 0);

        if (erreur != 0)
        {
            _sortie = IntPtr.Zero;
            return false;
        }

        return true;
    }

    /// <summary>Arrête le son en cours et rend sa mémoire.</summary>
    void Liberer()
    {
        if (_entete == IntPtr.Zero)
        {
            return;
        }

        if (!EstLibre)
        {
            waveOutReset(_sortie);
        }

        waveOutUnprepareHeader(_sortie, _entete, TailleEntete);
        Marshal.FreeHGlobal(_entete);
        Marshal.FreeHGlobal(_donnees);
        _entete = IntPtr.Zero;
        _donnees = IntPtr.Zero;
    }
}
