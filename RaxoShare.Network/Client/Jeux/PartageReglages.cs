using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RaxoShare.Commun;

namespace RaxoShare.Network.Client;

/// <summary>
/// Envoie au serveur les réglages des émulateurs de ce PC, à la demande ou dès qu'ils changent. Retient l'empreinte du
/// dernier envoi, pour ne rien renvoyer d'inchangé.
/// </summary>
public sealed class PartageReglages
{
    /// <summary>Réglages retirés du serveur : seul un partage demandé à la main les y remet.</summary>
    const string Retire = "";

    readonly ConnexionServeur _serveur;
    readonly GestionnaireJeux _jeux;
    readonly string _fichier;
    readonly SemaphoreSlim _un = new(1);
    readonly Dictionary<string, string> _envoyes;
    readonly Dictionary<string, string> _vus = [];

    public PartageReglages(ConnexionServeur serveur, GestionnaireJeux jeux, string fichier)
    {
        _serveur = serveur;
        _jeux = jeux;
        _fichier = fichier;

        try
        {
            _envoyes = File.Exists(fichier)
                ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(fichier)) ?? []
                : [];
        }
        catch (Exception erreur) when (erreur is JsonException or IOException)
        {
            _envoyes = [];
        }
    }

    string Cle(InfosEmulateur emulateur) => $"{_serveur.Address}|{emulateur.Id}";

    static string Empreinte(List<FichierReglages> fichiers, List<BiosLocal> bios)
    {
        var tries = fichiers.OrderBy(fichier => fichier.Path, StringComparer.Ordinal);
        var texte = JsonSerializer.Serialize(tries);

        // Sans BIOS, l'empreinte reste celle des versions précédentes : rien n'est renvoyé pour rien.
        if (bios.Count > 0)
        {
            texte += JsonSerializer.Serialize(bios.Select(biosLocal => biosLocal.Bios));
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texte)));
    }

    /// <summary>Envoie les BIOS que le serveur n'a pas encore, puis les réglages qui les citent.</summary>
    async Task EnvoyerAsync(
        InfosEmulateur emulateur,
        List<FichierReglages> fichiers,
        List<BiosLocal> bios,
        bool automatique,
        CancellationToken annulation
    )
    {
        var connus = new HashSet<string>();

        if (bios.Count > 0)
        {
            var partages = await _serveur.EmulatorSettingsAsync(emulateur.Id, annulation);
            connus = (partages?.Bios ?? []).Select(partage => partage.Sha256).ToHashSet();
        }

        foreach (var biosLocal in bios)
        {
            if (connus.Add(biosLocal.Bios.Sha256))
            {
                var contenu = await File.ReadAllBytesAsync(biosLocal.LocalPath, annulation);
                await _serveur.SendEmulatorBiosAsync(emulateur.Id, biosLocal.Bios.Sha256, contenu, annulation);
            }
        }

        await _serveur.ShareEmulatorSettingsAsync(
            emulateur.Id,
            fichiers,
            automatique,
            annulation,
            bios.Select(biosLocal => biosLocal.Bios).ToList()
        );
    }

    void Retenir(InfosEmulateur emulateur, string empreinte)
    {
        _envoyes[Cle(emulateur)] = empreinte;
        Directory.CreateDirectory(Path.GetDirectoryName(_fichier)!);
        File.WriteAllText(_fichier + ".tmp", JsonSerializer.Serialize(_envoyes));
        File.Move(_fichier + ".tmp", _fichier, true);
    }

    /// <summary>Partage demandé par l'utilisateur.</summary>
    public async Task ShareAsync(InfosEmulateur emulateur, CancellationToken annulation = default)
    {
        await _un.WaitAsync(annulation);

        try
        {
            var fichiers = await Task.Run(() => _jeux.ReadSettings(emulateur), annulation);
            var bios = await Task.Run(() => _jeux.ReadBios(emulateur), annulation);
            await EnvoyerAsync(emulateur, fichiers, bios, automatique: false, annulation);
            Retenir(emulateur, Empreinte(fichiers, bios));
        }
        finally
        {
            _un.Release();
        }
    }

    public async Task RemoveAsync(InfosEmulateur emulateur, CancellationToken annulation = default)
    {
        await _un.WaitAsync(annulation);

        try
        {
            await _serveur.RemoveEmulatorSettingsAsync(emulateur.Id, annulation);
            Retenir(emulateur, Retire);
        }
        finally
        {
            _un.Release();
        }
    }

    /// <summary>
    /// Envoie ce qui a changé sur ce PC. Un changement n'est envoyé qu'au passage suivant, s'il n'a plus bougé : un
    /// émulateur est peut-être en train d'écrire. Renvoie les émulateurs envoyés.
    /// </summary>
    public async Task<List<InfosEmulateur>> SynchronizeAsync(
        IEnumerable<InfosEmulateur> emulateurs,
        CancellationToken annulation = default
    )
    {
        await _un.WaitAsync(annulation);

        try
        {
            if (_jeux.Tracker.PlayingId is not null)
            {
                return [];
            }

            var partages = (await _serveur.EmulatorSettingsListAsync(annulation))
                .Select(partage => partage.Id)
                .ToHashSet();

            var envoyes = new List<InfosEmulateur>();

            foreach (var emulateur in emulateurs.Where(emulateur => ReglagesEmulateurs.IsKnown(emulateur.Program)))
            {
                if (await EnvoyerSiChangeAsync(emulateur, partages.Contains(emulateur.Id), annulation))
                {
                    envoyes.Add(emulateur);
                }
            }

            return envoyes;
        }
        finally
        {
            _un.Release();
        }
    }

    async Task<bool> EnvoyerSiChangeAsync(InfosEmulateur emulateur, bool partage, CancellationToken annulation)
    {
        var cle = Cle(emulateur);
        var dernier = _envoyes.GetValueOrDefault(cle);

        if (dernier == Retire)
        {
            return false;
        }

        // Déjà envoyés, mais absents du serveur : un administrateur les a retirés depuis un autre PC.
        if (dernier is not null && !partage)
        {
            Retenir(emulateur, Retire);
            return false;
        }

        List<FichierReglages> fichiers;
        List<BiosLocal> bios;

        try
        {
            fichiers = await Task.Run(() => _jeux.ReadSettings(emulateur), annulation);
            bios = await Task.Run(() => _jeux.ReadBios(emulateur), annulation);
        }
        catch (Exception erreur)
            when (erreur is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return false; // émulateur jamais réglé ici, ou fichier occupé
        }

        var empreinte = Empreinte(fichiers, bios);
        var stable = _vus.GetValueOrDefault(cle) == empreinte;
        _vus[cle] = empreinte;

        if (!stable || empreinte == dernier)
        {
            return false;
        }

        try
        {
            await EnvoyerAsync(emulateur, fichiers, bios, automatique: true, annulation);
        }
        catch (ErreurServeurException)
        {
            return false; // refusés par le serveur : les autres émulateurs doivent passer quand même
        }

        Retenir(emulateur, empreinte);
        return true;
    }
}
