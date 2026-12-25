using RaxoShare.Commun;

namespace RaxoShare.Network.Serveur;

/// <summary>Dossier partagé, enregistré avec les réglages. Linked : dossier déjà présent, que RaxoShare n'a pas créé.
/// Un dossier de la bibliothèque porte le nom de son emplacement (voir Places) ; son chemin vient alors de cet emplacement.
/// Rights : règles détaillées, ou null. Celles du partage entier remplacent Read et Write, qui en gardent un résumé
/// pour le reste du serveur et pour une version plus ancienne.</summary>
public sealed record RepertoirePartage(
    string Id,
    string Name,
    string Description,
    string Kind,
    string Look,
    string Path,
    bool Linked,
    string Read,
    string Write,
    string Player = "",
    List<ReglesDossier>? Rights = null,
    LimitesDossier? Limits = null
);
