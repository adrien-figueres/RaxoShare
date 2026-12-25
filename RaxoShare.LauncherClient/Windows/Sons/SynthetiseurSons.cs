namespace RaxoShare.LauncherClient;

/// <summary>Calcule les sons d'interface à partir de leurs notes : aucun fichier audio n'est nécessaire.</summary>
static class SynthetiseurSons
{
    /// <summary>Échantillons par seconde, sur une seule voie de 16 bits.</summary>
    public const int Cadence = 44100;

    const double DureeAttaque = 0.002;
    const double DureeExtinction = 0.006;

    /// <summary>Son complet d'un geste, à son volume définitif.</summary>
    public static short[] Generer(SonoriteTheme sonorite, GesteInterface geste)
    {
        NoteSon[] notes = sonorite.Notes(geste);
        double fin = notes.Max(note => note.Depart + note.Duree);
        double[] melange = new double[(int)Math.Ceiling(fin / 1000 * Cadence)];

        foreach (NoteSon note in notes)
        {
            Ajouter(melange, note);
        }

        return Convertir(melange, Volume(geste) * sonorite.Niveau);
    }

    /// <summary>Le survol revient sans cesse : il doit rester à peine audible.</summary>
    static double Volume(GesteInterface geste)
    {
        if (geste == GesteInterface.Survol)
        {
            return 0.07;
        }

        if (geste == GesteInterface.Validation)
        {
            return 0.14;
        }

        return 0.18;
    }

    static void Ajouter(double[] melange, NoteSon note)
    {
        int debut = (int)(note.Depart / 1000 * Cadence);
        int nombre = Math.Min((int)(note.Duree / 1000 * Cadence), melange.Length - debut);
        double duree = note.Duree / 1000;
        double glissement = 1;
        double phase = 0;
        var souffle = new FiltreSouffle();

        if (note.FrequenceFinale is not null)
        {
            glissement = note.FrequenceFinale.Value / note.Frequence;
        }

        for (int rang = 0; rang < nombre; rang++)
        {
            double temps = (double)rang / Cadence;
            double avancement = temps / duree;
            double frequence = note.Frequence * Math.Pow(glissement, avancement);
            double valeur;

            if (note.Timbre == TimbreSon.Souffle)
            {
                valeur = souffle.Suivant(frequence) * Math.Sin(Math.PI * avancement);
            }
            else
            {
                phase += 2 * Math.PI * frequence / Cadence;
                valeur = Onde(note.Timbre, phase, avancement) * Enveloppe(temps, duree);
            }

            melange[debut + rang] += valeur * note.Gain;
        }
    }

    /// <summary>Attaque rapide, puis extinction progressive jusqu'au silence : le son ne claque pas.</summary>
    static double Enveloppe(double temps, double duree)
    {
        double attaque = Math.Min(1, temps / DureeAttaque);
        double extinction = Math.Min(1, (duree - temps) / DureeExtinction);

        return attaque * extinction * Math.Exp(-4.5 * temps / duree);
    }

    static double Onde(TimbreSon timbre, double phase, double avancement)
    {
        switch (timbre)
        {
            case TimbreSon.Triangle:
                return Math.Sin(phase) - Math.Sin(3 * phase) / 9 + Math.Sin(5 * phase) / 25;

            case TimbreSon.Carre:
                // Peu d'harmoniques : le son reste rétro sans devenir strident.
                return Math.Sin(phase) + Math.Sin(3 * phase) / 3 + Math.Sin(5 * phase) / 5 + Math.Sin(7 * phase) / 7;

            case TimbreSon.Cloche:
                return Math.Sin(phase)
                    + 0.45 * Math.Exp(-3 * avancement) * Math.Sin(2.004 * phase)
                    + 0.2 * Math.Exp(-9 * avancement) * Math.Sin(5.02 * phase);

            case TimbreSon.Bois:
                return Math.Sin(phase)
                    + 0.6 * Math.Exp(-14 * avancement) * Math.Sin(2.76 * phase)
                    + 0.3 * Math.Exp(-25 * avancement) * Math.Sin(5.4 * phase);

            case TimbreSon.Corde:
                return Math.Sin(phase)
                    + 0.6 * Math.Exp(-3 * avancement) * Math.Sin(2 * phase)
                    + 0.4 * Math.Exp(-6 * avancement) * Math.Sin(3 * phase)
                    + 0.25 * Math.Exp(-9 * avancement) * Math.Sin(4 * phase);

            default:
                return Math.Sin(phase);
        }
    }

    /// <summary>Ramène le son à la crête voulue, puis en entiers de 16 bits.</summary>
    static short[] Convertir(double[] melange, double crete)
    {
        short[] echantillons = new short[melange.Length];
        double maximum = 0;

        foreach (double valeur in melange)
        {
            maximum = Math.Max(maximum, Math.Abs(valeur));
        }

        if (maximum == 0)
        {
            return echantillons;
        }

        for (int rang = 0; rang < melange.Length; rang++)
        {
            echantillons[rang] = (short)(melange[rang] / maximum * crete * short.MaxValue);
        }

        return echantillons;
    }
}
