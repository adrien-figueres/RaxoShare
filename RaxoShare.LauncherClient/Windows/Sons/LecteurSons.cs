using System.Collections.Concurrent;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Joue les sons d'interface sur son propre fil : l'écran n'attend jamais la carte son. Plusieurs voix se superposent,
/// et ni la mélodie de démarrage ni le son des captures ne sont coupés.
/// </summary>
static class LecteurSons
{
    const int NombreDeVoix = 4;

    /// <summary>Au-delà, un son arriverait trop tard pour correspondre au geste.</summary>
    const int AttenteMaximale = 3;

    /// <summary>Sans son pendant ce temps, la sortie audio est rendue à Windows, qui peut se mettre en veille.</summary>
    static readonly TimeSpan Repos = TimeSpan.FromMinutes(1);

    static readonly BlockingCollection<short[]> Demandes = new(AttenteMaximale);
    static readonly VoixSon[] Voix = new VoixSon[NombreDeVoix];

    static LecteurSons()
    {
        for (int rang = 0; rang < NombreDeVoix; rang++)
        {
            Voix[rang] = new VoixSon();
        }

        var filLecture = new Thread(Lire)
        {
            IsBackground = true,
            Name = "Sons d'interface",
        };

        filLecture.Start();
    }

    public static void Jouer(short[] echantillons)
    {
        Demandes.TryAdd(echantillons);
    }

    static void Lire()
    {
        while (true)
        {
            short[]? echantillons;
            bool recu = Demandes.TryTake(out echantillons, Repos);

            if (!recu || echantillons is null)
            {
                foreach (VoixSon voix in Voix)
                {
                    voix.Fermer();
                }

                // Plus rien à jouer : attendre le prochain son sans se réveiller.
                echantillons = Demandes.Take();
            }

            VoixSon? libre = ChercherVoixLibre();

            // Toutes occupées : mieux vaut sauter un son que d'en couper un, car Windows met alors du temps à répondre.
            if (libre is not null)
            {
                libre.Jouer(echantillons);
            }
        }
    }

    /// <summary>De préférence une voix déjà ouverte, qui répond aussitôt.</summary>
    static VoixSon? ChercherVoixLibre()
    {
        VoixSon? fermee = null;

        foreach (VoixSon voix in Voix)
        {
            if (!voix.EstOuverte)
            {
                fermee = voix;
            }
            else if (voix.EstLibre)
            {
                return voix;
            }
        }

        return fermee;
    }
}
