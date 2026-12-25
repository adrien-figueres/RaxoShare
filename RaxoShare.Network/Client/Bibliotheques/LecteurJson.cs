using System.Text.Json;

namespace RaxoShare.Network.Client;

/// <summary>Lecture tolérante des réponses des boutiques : un champ absent ou d'un autre type n'est pas une panne.</summary>
static class LecteurJson
{
    public static JsonElement? Field(JsonElement element, string nom)
    {
        JsonElement valeur;

        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (!element.TryGetProperty(nom, out valeur))
        {
            return null;
        }

        return valeur;
    }

    /// <summary>Objet du champ ; un élément vide s'il est absent, pour enchaîner les lectures.</summary>
    public static JsonElement Child(JsonElement element, string nom) => Field(element, nom) ?? default;

    /// <summary>Texte du champ ; un nombre est rendu sous forme de texte.</summary>
    public static string? Text(JsonElement element, string nom)
    {
        var champ = Child(element, nom);

        if (champ.ValueKind == JsonValueKind.String)
        {
            return champ.GetString();
        }

        if (champ.ValueKind == JsonValueKind.Number)
        {
            return champ.GetRawText();
        }

        return null;
    }

    public static long Number(JsonElement element, string nom)
    {
        long nombre;

        if (long.TryParse(Text(element, nom), out nombre))
        {
            return nombre;
        }

        return 0;
    }

    public static List<JsonElement> List(JsonElement element, string nom)
    {
        var champ = Child(element, nom);

        if (champ.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return [.. champ.EnumerateArray()];
    }
}
