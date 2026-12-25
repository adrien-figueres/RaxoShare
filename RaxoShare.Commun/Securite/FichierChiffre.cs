using System.Buffers.Binary;
using System.Security.Cryptography;

namespace RaxoShare.Commun;

/// <summary>Fichier chiffré en AES-256-GCM, bloc par bloc. Une modification, un bloc déplacé ou une fin coupée sont refusés à la lecture.
/// En-tête : signature, sel (16), début de nonce (8). Puis des blocs de 1 Mo, chacun suivi de son sceau (16). Le dernier bloc est marqué comme tel.</summary>
public static class FichierChiffre
{
    public const int MinPassword = 10;

    const int Iterations = 600_000;
    const int BlocCourant = 1 << 20;
    const int Etiquette = 16;
    const int TailleSel = 16;
    const int TaillePrefixe = 8;

    static readonly byte[] Signature = "RAXOSAV1"u8.ToArray();
    static readonly int TailleEntete = Signature.Length + TailleSel + TaillePrefixe;

    public static byte[] Derive(string motDePasse, byte[] sel) =>
        Rfc2898DeriveBytes.Pbkdf2(motDePasse, sel, Iterations, HashAlgorithmName.SHA512, 32);

    static byte[] NonceSuivant(byte[] entete, uint numero)
    {
        var nonce = new byte[12];
        entete.AsSpan(TailleEntete - TaillePrefixe, TaillePrefixe).CopyTo(nonce);
        BinaryPrimitives.WriteUInt32BigEndian(nonce.AsSpan(TaillePrefixe), numero);
        return nonce;
    }

    static byte[] Contexte(byte[] entete, bool dernier) => [.. entete, dernier ? (byte)1 : (byte)0];

    /// <summary>Sel d'un fichier chiffré, pour retrouver la clé à partir du mot de passe.</summary>
    public static byte[] ReadSalt(string fichier)
    {
        using var flux = File.OpenRead(fichier);
        var entete = new byte[TailleEntete];

        if (
            flux.ReadAtLeast(entete, TailleEntete, false) < TailleEntete
            || !entete.AsSpan(0, Signature.Length).SequenceEqual(Signature)
        )
        {
            throw new InvalidDataException("Fichier chiffré illisible.");
        }

        return entete[Signature.Length..(Signature.Length + TailleSel)];
    }

    /// <summary>
    /// Flux d'écriture : tout ce qui y est écrit est chiffré vers output. Il faut le fermer pour sceller la fin.
    /// </summary>
    public static Stream Create(Stream sortie, byte[] cle, byte[] sel) => new Writer(sortie, cle, sel);

    sealed class Writer : Stream
    {
        readonly Stream _sortie;
        readonly AesGcm _aes;

        readonly byte[] _entete;
        readonly byte[] _bloc = new byte[BlocCourant];
        readonly byte[] _chiffre = new byte[BlocCourant];
        readonly byte[] _etiquette = new byte[Etiquette];

        int _utilises;
        uint _numero;
        bool _ferme;

        public Writer(Stream sortie, byte[] cle, byte[] sel)
        {
            _sortie = sortie;
            _aes = new(cle, Etiquette);
            _entete = [.. Signature, .. sel, .. RandomNumberGenerator.GetBytes(TaillePrefixe)];
            _sortie.Write(_entete);
        }

        void Vider(bool dernier)
        {
            _aes.Encrypt(
                NonceSuivant(_entete, _numero),
                _bloc.AsSpan(0, _utilises),
                _chiffre.AsSpan(0, _utilises),
                _etiquette,
                Contexte(_entete, dernier)
            );

            _numero = checked(_numero + 1);
            _sortie.Write(_chiffre, 0, _utilises);
            _sortie.Write(_etiquette);
            _utilises = 0;
        }

        public override void Write(ReadOnlySpan<byte> data)
        {
            while (data.Length > 0)
            {
                if (_utilises == BlocCourant)
                {
                    Vider(false);
                }

                var pris = Math.Min(data.Length, BlocCourant - _utilises);
                data[..pris].CopyTo(_bloc.AsSpan(_utilises));
                _utilises += pris;
                data = data[pris..];
            }
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_ferme)
            {
                _ferme = true;
                Vider(true);
                _aes.Dispose();
                _sortie.Dispose();
            }

            base.Dispose(disposing);
        }

        public override void Flush() { }

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }

    /// <summary>
    /// Déchiffre tout le fichier vers output. Lève CryptographicException si la clé est fausse ou le fichier modifié.
    /// </summary>
    public static void Open(string fichier, byte[] cle, Stream sortie)
    {
        using var flux = File.OpenRead(fichier);
        var entete = new byte[TailleEntete];
        flux.ReadExactly(entete);
        using var aes = new AesGcm(cle, Etiquette);
        byte[] chiffre = new byte[BlocCourant + Etiquette];
        byte[] simple = new byte[BlocCourant];

        for (uint numero = 0; ; numero++)
        {
            var lus = flux.ReadAtLeast(chiffre, chiffre.Length, false);

            if (lus < Etiquette)
            {
                throw new CryptographicException("Fichier incomplet.");
            }

            var dernier = flux.Position == flux.Length;
            var taille = lus - Etiquette;

            aes.Decrypt(
                NonceSuivant(entete, numero),
                chiffre.AsSpan(0, taille),
                chiffre.AsSpan(taille, Etiquette),
                simple.AsSpan(0, taille),
                Contexte(entete, dernier)
            );

            sortie.Write(simple, 0, taille);

            if (dernier)
            {
                return;
            }
        }
    }
}
