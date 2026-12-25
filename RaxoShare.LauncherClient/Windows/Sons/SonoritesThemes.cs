namespace RaxoShare.LauncherClient;

/// <summary>
/// Les sons de chaque thème, tous originaux. Une note : timbre, départ et durée en millisecondes, hauteur, puis au besoin
/// son gain et la hauteur vers laquelle elle glisse.
/// </summary>
static class SonoritesThemes
{
    /// <summary>Clochettes rondes, dans la tonalité de la mélodie de démarrage.</summary>
    public static readonly SonoriteTheme Raxo = new()
    {
        Survol =
        [
            new(TimbreSon.Cloche, 0, 70, 1318.51),
        ],
        Validation =
        [
            new(TimbreSon.Cloche, 0, 130, 987.77),
        ],
        Ouverture =
        [
            new(TimbreSon.Cloche, 0, 160, 659.26),
            new(TimbreSon.Cloche, 60, 220, 987.77, 0.9),
        ],
        Rubrique =
        [
            new(TimbreSon.Cloche, 0, 140, 554.37),
            new(TimbreSon.Cloche, 55, 150, 659.26),
            new(TimbreSon.Cloche, 110, 240, 830.61),
        ],
        Retour =
        [
            new(TimbreSon.Cloche, 0, 150, 987.77),
            new(TimbreSon.Cloche, 65, 210, 659.26),
        ],
    };

    /// <summary>Bulles électroniques et souffle léger.</summary>
    public static readonly SonoriteTheme Aurora = new()
    {
        Niveau = 0.9,
        Survol =
        [
            new(TimbreSon.Sinus, 0, 55, 880, 1, 1175),
        ],
        Validation =
        [
            new(TimbreSon.Sinus, 0, 110, 587.33, 1, 1174.66),
        ],
        Ouverture =
        [
            new(TimbreSon.Sinus, 0, 160, 440, 1, 1320),
            new(TimbreSon.Souffle, 0, 220, 900, 0.5, 3200),
        ],
        Rubrique =
        [
            new(TimbreSon.Souffle, 0, 240, 700, 0.8, 2600),
            new(TimbreSon.Sinus, 40, 170, 659.26, 0.8, 987.77),
        ],
        Retour =
        [
            new(TimbreSon.Sinus, 0, 160, 1174.66, 1, 440),
            new(TimbreSon.Souffle, 0, 180, 2400, 0.4, 700),
        ],
    };

    /// <summary>Un panneau qui glisse, puis se cale.</summary>
    public static readonly SonoriteTheme Lames = new()
    {
        Niveau = 0.95,
        Survol =
        [
            new(TimbreSon.Bois, 0, 45, 950),
        ],
        Validation =
        [
            new(TimbreSon.Bois, 0, 80, 620),
            new(TimbreSon.Sinus, 10, 110, 783.99, 0.5),
        ],
        Ouverture =
        [
            new(TimbreSon.Souffle, 0, 150, 1200, 0.8, 3600),
            new(TimbreSon.Bois, 110, 90, 520),
        ],
        Rubrique =
        [
            new(TimbreSon.Souffle, 0, 190, 600, 1, 3800),
            new(TimbreSon.Bois, 150, 100, 420),
        ],
        Retour =
        [
            new(TimbreSon.Souffle, 0, 170, 3600, 1, 600),
            new(TimbreSon.Bois, 130, 90, 340),
        ],
    };

    /// <summary>Clic très bref et notes cristallines.</summary>
    public static readonly SonoriteTheme Croix = new()
    {
        Niveau = 0.85,
        Survol =
        [
            new(TimbreSon.Bois, 0, 30, 1900),
        ],
        Validation =
        [
            new(TimbreSon.Sinus, 0, 120, 880),
            new(TimbreSon.Sinus, 0, 120, 1318.51, 0.4),
        ],
        Ouverture =
        [
            new(TimbreSon.Sinus, 0, 260, 587.33),
            new(TimbreSon.Sinus, 40, 280, 880, 0.8),
            new(TimbreSon.Sinus, 80, 300, 1318.51, 0.5),
        ],
        Rubrique =
        [
            new(TimbreSon.Bois, 0, 40, 1500),
            new(TimbreSon.Sinus, 5, 140, 880, 0.35),
        ],
        Retour =
        [
            new(TimbreSon.Sinus, 0, 180, 1318.51, 0.6),
            new(TimbreSon.Sinus, 50, 240, 880),
        ],
    };

    /// <summary>Petites gouttes rondes et joyeuses.</summary>
    public static readonly SonoriteTheme Chaines = new()
    {
        Survol =
        [
            new(TimbreSon.Sinus, 0, 60, 783.99, 1, 880),
        ],
        Validation =
        [
            new(TimbreSon.Sinus, 0, 90, 523.25, 1, 783.99),
            new(TimbreSon.Cloche, 50, 130, 1046.5, 0.5),
        ],
        Ouverture =
        [
            new(TimbreSon.Cloche, 0, 120, 783.99),
            new(TimbreSon.Cloche, 70, 120, 1046.5),
            new(TimbreSon.Cloche, 140, 260, 1318.51, 0.9),
        ],
        Rubrique =
        [
            new(TimbreSon.Sinus, 0, 100, 659.26, 1, 783.99),
            new(TimbreSon.Sinus, 80, 170, 1046.5, 0.9),
        ],
        Retour =
        [
            new(TimbreSon.Sinus, 0, 100, 1046.5, 1, 783.99),
            new(TimbreSon.Sinus, 80, 170, 659.26, 0.9, 523.25),
        ],
    };

    /// <summary>Bips de console 8 bits.</summary>
    public static readonly SonoriteTheme Blocs = new()
    {
        Niveau = 0.55,
        Survol =
        [
            new(TimbreSon.Carre, 0, 40, 987.77),
        ],
        Validation =
        [
            new(TimbreSon.Carre, 0, 120, 330, 1, 880),
        ],
        Ouverture =
        [
            new(TimbreSon.Carre, 0, 70, 659.26),
            new(TimbreSon.Carre, 60, 70, 783.99),
            new(TimbreSon.Carre, 120, 70, 1046.5),
            new(TimbreSon.Carre, 180, 170, 1318.51),
        ],
        Rubrique =
        [
            new(TimbreSon.Carre, 0, 70, 783.99),
            new(TimbreSon.Carre, 65, 200, 1174.66),
        ],
        Retour =
        [
            new(TimbreSon.Carre, 0, 80, 783.99),
            new(TimbreSon.Carre, 70, 80, 587.33),
            new(TimbreSon.Carre, 140, 150, 392),
        ],
    };

    /// <summary>Tintements vifs et passages d'air.</summary>
    public static readonly SonoriteTheme Vitesse = new()
    {
        Niveau = 0.9,
        Survol =
        [
            new(TimbreSon.Triangle, 0, 45, 1318.51),
        ],
        Validation =
        [
            new(TimbreSon.Cloche, 0, 80, 987.77),
            new(TimbreSon.Cloche, 45, 150, 1318.51),
        ],
        Ouverture =
        [
            new(TimbreSon.Souffle, 0, 200, 700, 0.7, 4500),
            new(TimbreSon.Cloche, 60, 90, 1318.51),
            new(TimbreSon.Cloche, 110, 240, 1975.53, 0.8),
        ],
        Rubrique =
        [
            new(TimbreSon.Souffle, 0, 220, 500, 1, 5000),
            new(TimbreSon.Triangle, 60, 150, 440, 0.7, 1320),
        ],
        Retour =
        [
            new(TimbreSon.Souffle, 0, 200, 4500, 1, 600),
            new(TimbreSon.Triangle, 0, 150, 1320, 0.7, 440),
        ],
    };

    /// <summary>Synthétiseur des années 80, en accords mineurs.</summary>
    public static readonly SonoriteTheme Vice = new()
    {
        Niveau = 0.7,
        Survol =
        [
            new(TimbreSon.Triangle, 0, 60, 880),
        ],
        Validation =
        [
            new(TimbreSon.Carre, 0, 120, 440, 0.6),
            new(TimbreSon.Triangle, 0, 150, 659.26),
        ],
        Ouverture =
        [
            new(TimbreSon.Carre, 0, 240, 220, 0.6),
            new(TimbreSon.Triangle, 20, 260, 523.25),
            new(TimbreSon.Triangle, 40, 280, 659.26),
            new(TimbreSon.Triangle, 60, 300, 987.77, 0.7),
        ],
        Rubrique =
        [
            new(TimbreSon.Carre, 0, 200, 174.61, 0.6),
            new(TimbreSon.Triangle, 20, 230, 440),
            new(TimbreSon.Triangle, 50, 240, 659.26),
        ],
        Retour =
        [
            new(TimbreSon.Triangle, 0, 200, 659.26),
            new(TimbreSon.Triangle, 60, 220, 523.25),
            new(TimbreSon.Carre, 60, 220, 220, 0.5),
        ],
    };

    /// <summary>Luth pincé et page que l'on tourne.</summary>
    public static readonly SonoriteTheme Legende = new()
    {
        Niveau = 0.95,
        Survol =
        [
            new(TimbreSon.Bois, 0, 50, 720),
        ],
        Validation =
        [
            new(TimbreSon.Corde, 0, 190, 587.33),
        ],
        Ouverture =
        [
            new(TimbreSon.Corde, 0, 220, 293.66),
            new(TimbreSon.Corde, 70, 220, 440),
            new(TimbreSon.Corde, 140, 320, 587.33),
        ],
        Rubrique =
        [
            new(TimbreSon.Souffle, 0, 200, 1600, 0.8, 3400),
            new(TimbreSon.Corde, 90, 260, 392),
        ],
        Retour =
        [
            new(TimbreSon.Corde, 0, 200, 440),
            new(TimbreSon.Corde, 80, 300, 293.66),
            new(TimbreSon.Souffle, 0, 150, 2800, 0.4, 1500),
        ],
    };

    /// <summary>Touches feutrées, presque imperceptibles.</summary>
    public static readonly SonoriteTheme Clair = new()
    {
        Niveau = 0.75,
        Survol =
        [
            new(TimbreSon.Sinus, 0, 35, 1100),
        ],
        Validation =
        [
            new(TimbreSon.Sinus, 0, 70, 784),
        ],
        Ouverture =
        [
            new(TimbreSon.Sinus, 0, 90, 660),
            new(TimbreSon.Sinus, 55, 130, 880, 0.8),
        ],
        Rubrique =
        [
            new(TimbreSon.Sinus, 0, 110, 740),
        ],
        Retour =
        [
            new(TimbreSon.Sinus, 0, 90, 880, 0.8),
            new(TimbreSon.Sinus, 55, 130, 660),
        ],
    };

    /// <summary>Graves étouffés, pour un écran noir.</summary>
    public static readonly SonoriteTheme Nuit = new()
    {
        Niveau = 0.95,
        Survol =
        [
            new(TimbreSon.Bois, 0, 45, 420),
        ],
        Validation =
        [
            new(TimbreSon.Sinus, 0, 110, 330),
        ],
        Ouverture =
        [
            new(TimbreSon.Sinus, 0, 240, 220),
            new(TimbreSon.Sinus, 60, 260, 330, 0.7),
        ],
        Rubrique =
        [
            new(TimbreSon.Sinus, 0, 200, 262, 1, 294),
            new(TimbreSon.Bois, 0, 60, 520, 0.4),
        ],
        Retour =
        [
            new(TimbreSon.Sinus, 0, 240, 330, 0.8, 220),
        ],
    };

    /// <summary>Touches de clavier et bips d'ordinateur ancien.</summary>
    public static readonly SonoriteTheme Terminal = new()
    {
        Niveau = 0.5,
        Survol =
        [
            new(TimbreSon.Bois, 0, 25, 2300),
        ],
        Validation =
        [
            new(TimbreSon.Bois, 0, 30, 1700),
            new(TimbreSon.Carre, 10, 70, 880, 0.6),
        ],
        Ouverture =
        [
            new(TimbreSon.Carre, 0, 60, 988),
            new(TimbreSon.Carre, 75, 110, 1319),
        ],
        Rubrique =
        [
            new(TimbreSon.Carre, 0, 90, 1175),
        ],
        Retour =
        [
            new(TimbreSon.Carre, 0, 60, 988),
            new(TimbreSon.Carre, 75, 110, 659),
        ],
    };
}
