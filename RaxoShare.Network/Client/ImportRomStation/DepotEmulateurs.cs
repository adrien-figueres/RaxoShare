using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RaxoShare.Network.Client.ImportRomStation;

/// <summary>Lit et enregistre Emulateurs.json, partagé avec les scripts.</summary>
public sealed class DepotEmulateurs(DossiersImport dossiers)
{
    static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public List<Emulateur> Lire()
    {
        if (!File.Exists(dossiers.FichierEmulateurs))
        {
            throw new ProblemeException($"La liste des émulateurs est introuvable : {dossiers.FichierEmulateurs}");
        }

        var texte = File.ReadAllText(dossiers.FichierEmulateurs);

        return JsonSerializer.Deserialize<FichierEmulateurs>(texte)?.Emulateurs ?? [];
    }

    public void Enregistrer(List<Emulateur> emulateurs)
    {
        var fichier = new FichierEmulateurs { Emulateurs = emulateurs };
        var provisoire = dossiers.FichierEmulateurs + ".tmp";
        File.WriteAllText(provisoire, JsonSerializer.Serialize(fichier, Format));

        // Remplacement en une fois : la surveillance peut lire la liste au même moment.
        File.Replace(provisoire, dossiers.FichierEmulateurs, dossiers.FichierEmulateurs + ".bak");
    }
}
