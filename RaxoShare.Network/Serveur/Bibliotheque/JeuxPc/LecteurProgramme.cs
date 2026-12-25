using System.Buffers.Binary;
using System.Text;

namespace RaxoShare.Network.Serveur;

/// <summary>Ce qu'un programme Windows dit de lui-même. Lu octet par octet, sans jamais l'exécuter, et aussi sous Linux.
/// Icon : la plus grande icône, au format .ico.</summary>
public sealed record InfosProgramme(
    bool Gui,
    bool X64,
    string? Product,
    string? Company,
    string? Description,
    byte[]? Icon
);

public static class LecteurProgramme
{
    const int MaxRessource = 8 << 20;
    const int MaxEntrees = 4096;

    /// <summary>
    /// Null si le fichier n'est pas un programme Windows lisible. Un fichier abîmé ne provoque jamais d'erreur.
    /// </summary>
    public static InfosProgramme? Read(string chemin)
    {
        try
        {
            using var flux = new FileStream(
                chemin,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete
            );

            return new Reader(flux).Info();
        }
        catch (Exception erreur)
            when (erreur
                    is IOException
                        or UnauthorizedAccessException
                        or InvalidDataException
                        or ArgumentException
                        or OverflowException
                        or IndexOutOfRangeException
            )
        {
            return null;
        }
    }

    sealed class Reader(FileStream flux)
    {
        (uint Rva, uint Size, uint Raw, uint RawSize)[] _rubriques = [];
        uint _racine;

        byte[] LireOctets(long decalage, int compte)
        {
            if (
                decalage < 0
                || compte < 0
                || compte > MaxRessource
                || decalage + compte > flux.Length
            )
            {
                throw new InvalidDataException();
            }

            var octets = new byte[compte];
            flux.Position = decalage;
            flux.ReadExactly(octets);
            return octets;
        }

        static ushort U16(byte[] octets, int position) =>
            BinaryPrimitives.ReadUInt16LittleEndian(octets.AsSpan(position));

        static uint U32(byte[] octets, int position) =>
            BinaryPrimitives.ReadUInt32LittleEndian(octets.AsSpan(position));

        long Decalage(uint adresseVirtuelle)
        {
            foreach (var section in _rubriques)
            {
                if (
                    adresseVirtuelle >= section.Rva
                    && adresseVirtuelle - section.Rva < Math.Max(section.Size, section.RawSize)
                )
                {
                    return (long)section.Raw + (adresseVirtuelle - section.Rva);
                }
            }

            throw new InvalidDataException();
        }

        public InfosProgramme? Info()
        {
            var enteteDos = LireOctets(0, 64);

            if (U16(enteteDos, 0) != 0x5A4D)
            {
                return null;
            }

            long debutPe = U32(enteteDos, 60);
            var entete = LireOctets(debutPe, 24);

            if (U32(entete, 0) != 0x4550)
            {
                return null;
            }

            int compte = U16(entete, 6);
            int tailleOptionnelle = U16(entete, 20);
            var estDll = (U16(entete, 22) & 0x2000) != 0;

            if (
                estDll
                || compte is 0 or > 96
                || tailleOptionnelle < 96
            )
            {
                return null;
            }

            var enteteOptionnel = LireOctets(debutPe + 24, tailleOptionnelle);
            var plus64 = U16(enteteOptionnel, 0) == 0x20B;
            var fenetre = U16(enteteOptionnel, 68) == 2;
            int annuaires = plus64 ? 112 : 96;
            var table = LireOctets(debutPe + 24 + tailleOptionnelle, compte * 40);

            _rubriques =
            [
                .. Enumerable
                    .Range(0, compte)
                    .Select(i =>
                        (
                            U32(table, i * 40 + 12),
                            U32(table, i * 40 + 8),
                            U32(table, i * 40 + 20),
                            U32(table, i * 40 + 16)
                        )
                    ),
            ];

            string? produit = null;
            string? editeur = null;
            string? description = null;
            byte[]? icone = null;

            if (tailleOptionnelle >= annuaires + 24 && U32(enteteOptionnel, annuaires + 16) is var ressources and not 0)
            {
                _racine = ressources;

                // Une ressource illisible n'empêche pas de lire l'autre.
                try
                {
                    if (Premier(16) is { } version)
                    {
                        (produit, editeur, description) = Version(Data(version));
                    }
                }
                catch (Exception erreur) when (erreur is InvalidDataException or IOException or ArgumentException) { }

                try
                {
                    icone = Icone();
                }
                catch (Exception erreur) when (erreur is InvalidDataException or IOException or ArgumentException) { }
            }

            return new(fenetre, plus64, produit, editeur, description, icone);
        }

        // ---------- arbre des ressources : type, nom, langue ----------
        List<(uint Id, bool Named, uint To)> Enfants(uint position)
        {
            var entete = LireOctets(Decalage(_racine + position), 16);
            int nomme = U16(entete, 12);
            int identifiants = U16(entete, 14);
            int nombre = Math.Min(nomme + identifiants, MaxEntrees);
            var octets = LireOctets(Decalage(_racine + position + 16), nombre * 8);

            return
            [
                .. Enumerable.Range(0, nombre).Select(i => (U32(octets, i * 8), i < nomme, U32(octets, i * 8 + 4))),
            ];
        }

        uint? Type(uint id) =>
            Enfants(0)
                .Where(enfant =>
                    !enfant.Named
                    && enfant.Id == id
                    && (enfant.To & 0x80000000) != 0
                )
                .Select(enfant => (uint?)(enfant.To & 0x7FFFFFFF))
                .FirstOrDefault();

        /// <summary>Descend jusqu'à la donnée, dans la première langue.</summary>
        uint Feuille(uint adresse)
        {
            for (var profondeur = 0; (adresse & 0x80000000) != 0; profondeur++)
            {
                if (profondeur > 3 || Enfants(adresse & 0x7FFFFFFF) is not { Count: > 0 } suivant)
                {
                    throw new InvalidDataException();
                }

                adresse = suivant[0].To;
            }

            return adresse;
        }

        uint? Premier(uint type)
        {
            if (Type(type) is { } typeTrouve && Enfants(typeTrouve) is { Count: > 0 } enfants)
            {
                return Feuille(enfants[0].To);
            }

            return null;
        }

        byte[] Data(uint feuille)
        {
            var donnees = LireOctets(Decalage(_racine + feuille), 16);
            return LireOctets(Decalage(U32(donnees, 0)), checked((int)U32(donnees, 4)));
        }

        // ---------- icône ----------
        byte[]? Icone()
        {
            if (Premier(14) is not { } groupe || Type(3) is not { } icones)
            {
                return null;
            }

            var groupeCourant = Data(groupe);
            int nombre = Math.Min((int)U16(groupeCourant, 4), 64);
            var meilleur = -1;
            long score = -1;

            for (var i = 0; i < nombre && 6 + i * 14 + 14 <= groupeCourant.Length; i++)
            {
                int largeur = groupeCourant[6 + i * 14] is 0 ? 256 : groupeCourant[6 + i * 14];
                int bits = U16(groupeCourant, 6 + i * 14 + 6);

                if (largeur * 100L + bits > score)
                {
                    meilleur = i;
                    score = largeur * 100L + bits;
                }
            }

            if (meilleur < 0)
            {
                return null;
            }

            var id = U16(groupeCourant, 6 + meilleur * 14 + 12);

            var adresse = Enfants(icones)
                .Where(enfant => !enfant.Named && enfant.Id == id)
                .Select(enfant => (uint?)enfant.To)
                .FirstOrDefault();

            if (adresse is null)
            {
                return null;
            }

            var image = Data(Feuille(adresse.Value));
            // Un fichier .ico d'une seule image : le même en-tête, avec la position au lieu du numéro.
            var icone = new byte[22 + image.Length];
            BinaryPrimitives.WriteUInt16LittleEndian(icone.AsSpan(2), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(icone.AsSpan(4), 1);
            groupeCourant.AsSpan(6 + meilleur * 14, 8).CopyTo(icone.AsSpan(6));
            BinaryPrimitives.WriteUInt32LittleEndian(icone.AsSpan(14), (uint)image.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(icone.AsSpan(18), 22);
            image.CopyTo(icone, 22);
            return icone;
        }

        // ---------- textes de version ----------
        static (string?, string?, string?) Version(byte[] octets)
        {
            var trouve = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            LireBloc(octets, 0, octets.Length, 0, trouve);

            string? Lire(string cle)
            {
                if (
                    trouve.GetValueOrDefault(cle) is { } valeur
                    && string.Concat(valeur.Where(caractere => !char.IsControl(caractere))).Trim()
                        is { Length: > 0 and < 200 } texte
                )
                {
                    return texte;
                }

                return null;
            }

            return (Lire("ProductName"), Lire("CompanyName"), Lire("FileDescription"));
        }

        /// <summary>
        /// Bloc : longueur, longueur de la valeur, type, nom, valeur, puis blocs enfants, alignés sur quatre octets.
        /// </summary>
        static int LireBloc(byte[] octets, int position, int fin, int profondeur, Dictionary<string, string> trouve)
        {
            if (position + 6 > fin || profondeur > 4)
            {
                return fin;
            }

            int taille = U16(octets, position);
            int valeur = U16(octets, position + 2);
            int texte = U16(octets, position + 4);

            if (taille < 6)
            {
                return fin;
            }

            var arret = Math.Min(position + taille, fin);

            string Lire(ref int positionCourante)
            {
                var texteCourant = new StringBuilder();

                for (; positionCourante + 2 <= arret; positionCourante += 2)
                {
                    var caractere = (char)U16(octets, positionCourante);

                    if (caractere == 0)
                    {
                        positionCourante += 2;
                        break;
                    }

                    texteCourant.Append(caractere);
                }

                return texteCourant.ToString();
            }

            static int Aligner(int positionCourante) => (positionCourante + 3) & ~3;

            var positionVoulue = position + 6;
            var cle = Lire(ref positionVoulue);
            positionVoulue = Aligner(positionVoulue);

            if (profondeur == 3)
            {
                // Chaîne : la première langue qui la donne l'emporte.
                if (valeur > 0 && positionVoulue < arret)
                {
                    trouve.TryAdd(cle, Lire(ref positionVoulue));
                }

                return Aligner(arret);
            }

            if (valeur > 0)
            {
                positionVoulue = Aligner(positionVoulue + (texte == 1 ? valeur * 2 : valeur));
            }

            while (positionVoulue < arret)
            {
                var suivant = LireBloc(octets, positionVoulue, arret, profondeur + 1, trouve);

                if (suivant <= positionVoulue)
                {
                    break;
                }

                positionVoulue = suivant;
            }

            return Aligner(arret);
        }
    }
}
