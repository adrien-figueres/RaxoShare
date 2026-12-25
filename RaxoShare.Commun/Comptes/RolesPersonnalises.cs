namespace RaxoShare.Commun;

/// <summary>Insigne affiché à côté d'un nom. Icon : tracé SVG de 24 sur 24, choisi dans IconesRole.</summary>
public record InsigneRole(string Id, string Name, string Color, string Icon);

/// <summary>
/// Rôle d'origine ou créé dans le backoffice. Level : rôle d'origine dont il a les droits. System : ne peut pas être
/// supprimé, ni changer de droits.
/// </summary>
public record InfosRole(
    string Id,
    string Name,
    string Color,
    string Icon,
    string Level,
    bool System,
    int Members
);

public record IconeRole(string Id, string Name, string Path);

public record AdministrationRoles(List<InfosRole> Roles, List<IconeRole> Icons, string[] Colors);

/// <summary>Icon : identifiant d'une icône de IconesRole. Level est ignoré pour un rôle d'origine.</summary>
public record ModificationRole(string Name, string Color, string Icon, string Level);

/// <summary>Icônes proposées pour les rôles : tracés sans remplissage, sur 24 points.</summary>
public static class IconesRole
{
    public static readonly IconeRole[] All =
    [
        new("couronne", "Couronne", "M4 18.6h16M4.4 15.4 3 6.6l5 3.8 4-6 4 6 5-3.8-1.4 8.8z"),
        new("bouclier", "Bouclier", "M12 3.2 19.4 6v5.6c0 4.4-3 7.6-7.4 9.2-4.4-1.6-7.4-4.8-7.4-9.2V6z"),
        new("etoile", "Étoile", "M12 3.6 14.6 9l5.9.8-4.3 4.1 1 5.9L12 17l-5.2 2.8 1-5.9L3.5 9.8 9.4 9z"),
        new("coeur", "Cœur", "M12 20 4.6 12.6a4.7 4.7 0 0 1 6.6-6.6l.8.8.8-.8a4.7 4.7 0 0 1 6.6 6.6z"),
        new("eclair", "Éclair", "M13 3 5 13.6h6L10 21l8-10.6h-6z"),
        new("diamant", "Diamant", "M7 4.4h10l4 5.2L12 20.6 3 9.6zM3 9.6h18M9 9.6l3 11 3-11"),
        new("drapeau", "Drapeau", "M5.4 20.6V4h11.2l-1.8 4 1.8 4H5.4"),
        new(
            "manette",
            "Manette",
            "M7.4 8.4h9.2a4.4 4.4 0 0 1 4.3 5.3l-.6 2.7a2.2 2.2 0 0 1-3.8.9l-1.7-2H9.2l-1.7 2a2.2 2.2 0 0 1-3.8-.9l-.6-2.7a4.4 4.4 0 0 1 4.3-5.3zM8 10.6v3M6.5 12.1h3M15.6 12.1h.1"
        ),
        new(
            "trophee",
            "Trophée",
            "M7.4 4h9.2v5.4a4.6 4.6 0 0 1-9.2 0zM7.4 5.6H4.2v1.6a3.4 3.4 0 0 0 3.4 3.4M16.6 5.6h3.2v1.6a3.4 3.4 0 0 1-3.4 3.4M12 14v6M8.4 20h7.2"
        ),
        new(
            "camera",
            "Appareil photo",
            "M4.6 7.4h2.8l1.7-2.6h5.8l1.7 2.6h2.8A1.6 1.6 0 0 1 21 9v9a1.6 1.6 0 0 1-1.6 1.6H4.6A1.6 1.6 0 0 1 3 18V9a1.6 1.6 0 0 1 1.6-1.6zM12 16.6a3.4 3.4 0 1 0 0-6.8 3.4 3.4 0 0 0 0 6.8z"
        ),
        new(
            "musique",
            "Musique",
            "M9 17.4V5.4l10.6-2v12M9 17.4a2.8 2.8 0 1 1-5.6 0 2.8 2.8 0 0 1 5.6 0zM19.6 15.4a2.8 2.8 0 1 1-5.6 0 2.8 2.8 0 0 1 5.6 0z"
        ),
        new("lune", "Lune", "M19.6 14.4A8 8 0 0 1 9.6 4.4a8 8 0 1 0 10 10z"),
        new(
            "soleil",
            "Soleil",
            "M12 16.4a4.4 4.4 0 1 0 0-8.8 4.4 4.4 0 0 0 0 8.8zM12 2.6v2M12 19.4v2M2.6 12h2M19.4 12h2M5.4 5.4l1.4 1.4M17.2 17.2l1.4 1.4M5.4 18.6l1.4-1.4M17.2 6.8l1.4-1.4"
        ),
        new("cle", "Clé", "M8.4 15.6a4.4 4.4 0 1 0-4.4-4.4 4.4 4.4 0 0 0 4.4 4.4zM12.8 11.2h7.6v3.4M16.8 11.2v2.6"),
        new("bulle", "Bulle", "M4 5h16v11.4H11L6.6 20v-3.6H4zM8 9.2h8M8 12.4h5"),
        new("personne", "Personne", "M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM4.4 20.4a7.6 7.6 0 0 1 15.2 0"),
    ];

    public static string Path(string id) => (All.FirstOrDefault(icone => icone.Id == id) ?? All[^1]).Path;
}
