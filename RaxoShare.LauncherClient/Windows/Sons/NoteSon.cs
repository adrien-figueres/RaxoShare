namespace RaxoShare.LauncherClient;

/// <summary>Une note d'un son d'interface. Les temps sont en millisecondes, les hauteurs en hertz.</summary>
/// <param name="FrequenceFinale">Hauteur atteinte à la fin de la note ; null si elle ne glisse pas.</param>
sealed record NoteSon(
    TimbreSon Timbre,
    double Depart,
    double Duree,
    double Frequence,
    double Gain = 1,
    double? FrequenceFinale = null
);
