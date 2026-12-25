using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace RaxoShare.Network.Client;

/// <summary>Éclairage des boutons d'une borne avec LEDBlinky, installé par la personne sur ce PC.
/// Commandes officielles (readme de ledblinky.net) : 1 démarrage, 2 arrêt, « rom émulateur » début de partie, 4 fin de partie.</summary>
public sealed class LedBlinky : IDisposable
{
    sealed record Data(bool Enabled, string Path);

    readonly string _fichier;
    readonly Action<string> _echec;
    Data _donnees = new(false, "");

    bool _ouvrir;
    bool _prevenu;

    string? _partieEnCours;

    public LedBlinky(string fichier, Action<string> echec)
    {
        _fichier = fichier;
        _echec = echec;

        try
        {
            if (File.Exists(fichier))
            {
                _donnees = JsonSerializer.Deserialize<Data>(File.ReadAllText(fichier)) ?? _donnees;
            }
        }
        catch (Exception erreur) when (erreur is JsonException or IOException) { }

        Ouvrir();
    }

    public bool Enabled => _donnees.Enabled;
    public string Folder => _donnees.Path == "" ? "" : Path.GetDirectoryName(_donnees.Path) ?? "";

    /// <summary>Accepte le programme ou son dossier, et rien d'autre que LEDBlinky.exe.</summary>
    public static string Check(string chemin)
    {
        chemin = chemin.Trim().Trim('"');

        if (Directory.Exists(chemin))
        {
            chemin = Path.Combine(chemin, "LEDBlinky.exe");
        }

        if (
            !Path.IsPathFullyQualified(chemin)
            || !Path.GetFileName(chemin).Equals("LEDBlinky.exe", StringComparison.OrdinalIgnoreCase)
        )
        {
            throw new ArgumentException("Choisissez le fichier LEDBlinky.exe.");
        }

        if (File.Exists(chemin))
        {
            return Path.GetFullPath(chemin);
        }

        throw new ArgumentException("LEDBlinky.exe est introuvable dans ce dossier.");
    }

    public void Set(bool actif, string? chemin = null)
    {
        var suivant = new Data(actif, chemin is null ? _donnees.Path : Check(chemin));

        if (actif)
        {
            Check(suivant.Path);
        }

        Fermer();
        _donnees = suivant;
        _prevenu = false;
        Directory.CreateDirectory(Path.GetDirectoryName(_fichier)!);
        File.WriteAllText(_fichier, JsonSerializer.Serialize(_donnees));
        Ouvrir();
    }

    void Ouvrir()
    {
        if (_donnees.Enabled && !_ouvrir)
        {
            _ouvrir = true;
            Envoyer("1");
        }
    }

    void Fermer()
    {
        if (_ouvrir)
        {
            _ouvrir = false;
            _partieEnCours = null;
            Envoyer("2");
        }
    }

    /// <summary>Signale la partie en cours, ou null quand elle finit. Un appel répété ne fait rien.</summary>
    public void Playing(string? id, string rom, string emulateur)
    {
        if (!_ouvrir || id == _partieEnCours)
        {
            return;
        }

        var ancienne = _partieEnCours;
        _partieEnCours = id;

        if (id is not null)
        {
            Envoyer(rom, emulateur);
        }
        else if (ancienne is not null)
        {
            Envoyer("4");
        }
    }

    void Envoyer(params string[] args)
    {
        try
        {
            var infos = new ProcessStartInfo(_donnees.Path)
            {
                WorkingDirectory = Path.GetDirectoryName(_donnees.Path),
                UseShellExecute = false,
            };

            foreach (var adresse in args)
            {
                infos.ArgumentList.Add(adresse);
            }

            Process.Start(infos)?.Dispose();
        }
        catch (Exception erreur) when (erreur is Win32Exception or IOException or InvalidOperationException)
        {
            if (!_prevenu)
            {
                _echec("LEDBlinky ne répond pas : " + erreur.Message);
            }

            _prevenu = true;
        }
    }

    public void Dispose() => Fermer();
}
