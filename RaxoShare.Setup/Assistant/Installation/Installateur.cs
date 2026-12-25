using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RaxoShare.Commun;
using RaxoShare.Network.Client;

namespace RaxoShare.Setup;

/// <summary>
/// Ce que fait l'installation, étape par étape. Le .msi pose les fichiers, le service et le pare-feu ; le reste est
/// fait ici.
/// </summary>
public sealed partial class Installateur(ChoixInstallation choix)
{
    const string Service = "RaxoShareServer";

    static readonly string DossierRaxo = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "RaxoShare"
    );

    static string FichierDonnees => Path.Combine(DossierRaxo, "data", "raxoshare.json");
    static string FichierPage => Path.Combine(DossierRaxo, "Connexion.html");
    static string FichierReglages => Path.Combine(DossierRaxo, "data", "reglages.json");
    static string FichierEtat => Path.Combine(DossierRaxo, "data", "domaine.json");
    public static string DefaultBackups => Path.Combine(DossierRaxo, "data", "sauvegardes");

    public string[] Stages
    {
        get
        {
            List<string> etapes =
            [
                "Préparation des dossiers",
                "Installation du service Windows",
                "Démarrage du serveur",
                "Création de l'administrateur",
                "Réglages et chiffrement",
            ];

            if (choix.UseDomain)
            {
                etapes.Add(choix.Certificate ? "Nom de domaine et certificat" : "Nom de domaine");
            }

            return [.. etapes];
        }
    }

    public string Fingerprint { get; private set; } = "";

    /// <summary>Problème à signaler à la fin, sans que l'installation ait échoué.</summary>
    public string? Warning { get; private set; }

    [GeneratedRegex("<p class=code>([^<]+)<")]
    private static partial Regex CodeLine();

    [GeneratedRegex("<p class=fp>([^<]+)<")]
    private static partial Regex FingerprintLine();

    [GeneratedRegex("<section class=bad>.*?<p>(.*?)</p>", RegexOptions.Singleline)]
    private static partial Regex ProblemLine();

    /// <summary>Réglages déjà présents ; vide pour une première installation.</summary>
    public static JsonObject ReadSettings()
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(FichierReglages)) as JsonObject ?? [];
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    public static Dictionary<string, string> ReadSecrets()
    {
        try
        {
            return new FichierSecrets(Path.Combine(DossierRaxo, "data")).Read();
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public static bool AccountsExist()
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(FichierDonnees));
            return json.RootElement.TryGetProperty("Users", out var utilisateurs) && utilisateurs.GetArrayLength() > 0;
        }
        catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    // ---------- vérifications avant installation ----------
    public static string? WindowsProblem
    {
        get
        {
            if (Environment.OSVersion.Version.Build >= 20348)
            {
                return null;
            }

            return "Le serveur demande Windows 11 ou Windows Server 2022, pour le chiffrement TLS 1.3.";
        }
    }

    static bool DansLeProfil(string chemin) =>
        EstSous(chemin, Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))!);

    static bool EstSous(string chemin, string dossier) =>
        (Path.GetFullPath(chemin) + "\\").StartsWith(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(dossier)) + "\\",
            StringComparison.OrdinalIgnoreCase
        );

    static string? ProblemeDuDossier(string chemin)
    {
        if (chemin == "")
        {
            return "Choisissez un dossier.";
        }

        if (!Path.IsPathFullyQualified(chemin))
        {
            return "Indiquez un chemin complet, par exemple D:\\Emulateurs.";
        }

        if (chemin.StartsWith(@"\\"))
        {
            return "Un dossier du réseau n'est pas accessible au service. Choisissez un disque de ce PC.";
        }

        if (DansLeProfil(chemin))
        {
            return "Choisissez un dossier hors de votre dossier utilisateur : le service n'y a pas accès.";
        }

        return null;
    }

    public static string? LaunchBoxProblem(string chemin)
    {
        if (ProblemeDuDossier(chemin) is { } probleme)
        {
            return probleme;
        }

        if (!Directory.Exists(Path.Combine(chemin, "Data", "Platforms")))
        {
            return "Ce n'est pas un dossier LaunchBox : « Data\\Platforms » est absent.";
        }

        return null;
    }

    public static string? EmulatorsProblem(string chemin) =>
        ProblemeDuDossier(chemin) ?? (Directory.Exists(chemin) ? null : "Ce dossier n'existe pas.");

    public static string? BackupsProblem(ChoixInstallation choixCourant)
    {
        if (ProblemeDuDossier(choixCourant.Backups) is { } probleme)
        {
            return probleme;
        }

        if (!Directory.Exists(Path.GetPathRoot(choixCourant.Backups)))
        {
            return "Ce disque n'existe pas.";
        }

        if (
            EstSous(choixCourant.Backups, choixCourant.LaunchBox)
            || EstSous(choixCourant.Backups, choixCourant.Emulators)
        )
        {
            return "Choisissez un dossier hors de la bibliothèque.";
        }

        return null;
    }

    /// <summary>Le port est libre, ou déjà tenu par notre propre service.</summary>
    public static bool PortFree(int port)
    {
        using var cle = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\RaxoShare\Serveur");

        if (cle?.GetValue("Port")?.ToString() == port.ToString())
        {
            return true;
        }

        try
        {
            using var ecouteur = new TcpListener(IPAddress.IPv6Any, port);
            ecouteur.Server.DualMode = true;
            ecouteur.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    // ---------- installation ----------
    public async Task RunAsync(IProgress<int> etape)
    {
        etape.Report(0);

        if (!choix.Installed)
        {
            PreparerSauvegardes();
        }

        etape.Report(1);
        await Task.Run(InstallerPaquet);
        etape.Report(2);
        await AttendreServeurAsync();
        etape.Report(3);

        if (!AccountsExist())
        {
            await CreerAdministrateurAsync();
        }

        etape.Report(4);
        Executer("sc.exe", "stop", Service);
        await AttendreArretAsync();
        EcrireReglages();

        if (Executer("sc.exe", "start", Service) is not (0 or 1056))
        {
            throw new InvalidOperationException(
                "Le service ne redémarre pas. Consultez l'Observateur d'événements de Windows."
            );
        }

        await AttendreServeurAsync();

        if (choix.UseDomain)
        {
            etape.Report(5);
        }

        var incident = choix.UseDomain ? await AttendreDomaineAsync() : null;

        Warning = incident;

        if (incident is null && ProblemLine().Match(LirePage()) is { Success: true } correspondance)
        {
            Warning = WebUtility.HtmlDecode(correspondance.Groups[1].Value);
        }

        etape.Report(Stages.Length);
    }

    void PreparerSauvegardes()
    {
        if (EstSous(choix.Backups, DossierRaxo))
        {
            return; // créé par le serveur, déjà protégé
        }

        var recent = !Directory.Exists(choix.Backups);
        Directory.CreateDirectory(choix.Backups);

        // S-1-5-19 : SERVICE LOCAL, le compte du serveur. Un dossier créé ici n'est lisible que par lui et les
        // administrateurs : il contient les comptes.
        // Un disque exFAT ne gère pas ces droits : l'échec est alors sans conséquence.
        if (recent)
        {
            Executer(
                "icacls.exe",
                choix.Backups,
                "/inheritance:r",
                "/grant",
                "*S-1-5-18:(OI)(CI)F",
                "*S-1-5-32-544:(OI)(CI)F",
                "*S-1-5-19:(OI)(CI)M"
            );
        }
        else
        {
            Executer("icacls.exe", choix.Backups, "/grant", "*S-1-5-19:(OI)(CI)M");
        }
    }

    static int Executer(string executable, params string[] args)
    {
        using var processus = Process.Start(
            new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, executable), args)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            }
        )!;

        processus.WaitForExit();
        return processus.ExitCode;
    }

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    static extern uint MsiOpenPackageExW(string chemin, uint options, out uint produit);

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    static extern uint MsiGetProductPropertyW(uint produit, string nom, StringBuilder valeur, ref uint longueur);

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    static extern int MsiQueryProductStateW(string code);

    [DllImport("msi.dll")]
    static extern uint MsiCloseHandle(uint poignee);

    /// <summary>Vrai si cette version exacte est déjà installée : il faut alors demander une réinstallation.</summary>
    static bool MemePaquet(string paquetMsi)
    {
        if (MsiOpenPackageExW(paquetMsi, 1, out var paquet) != 0)
        {
            return false;
        }

        try
        {
            var code = new StringBuilder(64);
            uint numero = 64;
            return MsiGetProductPropertyW(paquet, "ProductCode", code, ref numero) == 0
                && MsiQueryProductStateW(code.ToString()) == 5;
        }
        finally
        {
            MsiCloseHandle(paquet);
        }
    }

    void InstallerPaquet()
    {
        // Dossier réservé aux administrateurs : personne ne peut remplacer le .msi avant son lancement.
        var securite = new DirectorySecurity();
        securite.SetSecurityDescriptorSddlForm("O:BAG:BAD:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)");

        var temporaire = new DirectoryInfo(
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "Temp",
                "RaxoShare-" + Guid.NewGuid().ToString("n")
            )
        );

        temporaire.Create(securite);
        var journal = Path.Combine(Path.GetDirectoryName(temporaire.FullName)!, "RaxoShare-Serveur.log");

        try
        {
            var paquetMsi = Path.Combine(temporaire.FullName, "serveur.msi");

            using (
                var entree = Assembly.GetExecutingAssembly().GetManifestResourceStream("serveur.msi")
                    ?? throw new InvalidOperationException(
                        "Cet installateur est incomplet. Reconstruisez-le avec Construire.ps1."
                    )
            )
            {
                using (var sortie = File.Create(paquetMsi))
                {
                    entree.CopyTo(sortie);
                }
            }

            // Chaîne unique : msiexec attend NOM="valeur", que la mise entre guillemets automatique casserait.
            var args =
                $"/i \"{paquetMsi}\" /qn /norestart PORT={choix.Port} TLS12={(choix.Tls12 ? 1 : 0)} /l*v \"{journal}\"";

            if (!choix.Installed)
            {
                args += $" LIBRARY=\"{RacineBibliotheque.TrimEnd('\\')}\\\\\"";
            }

            if (MemePaquet(paquetMsi))
            {
                args += " REINSTALL=ALL REINSTALLMODE=amus";
            }

            using var processus = Process.Start(
                new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), args)
                {
                    UseShellExecute = false,
                }
            )!;

            processus.WaitForExit();

            if (processus.ExitCode is not (0 or 3010))
            {
                throw new InvalidOperationException(
                    processus.ExitCode switch
                    {
                        1618 => "Une autre installation est en cours sur ce PC. Attendez sa fin, puis réessayez.",
                        1638 =>
                            "Une autre version du serveur est déjà installée. Désinstallez-la depuis les paramètres de Windows : vos données sont conservées.",
                        _ =>
                            $"Windows a refusé l'installation (code {processus.ExitCode}). Le détail est dans {journal}",
                    }
                );
            }
        }
        finally
        {
            try
            {
                temporaire.Delete(true);
            }
            catch (IOException)
            {
                // antivirus en cours d'analyse
            }
        }
    }

    /// <summary>Dossier parent de LaunchBox ; WriteSettings précise le reste s'il est ailleurs.</summary>
    string RacineBibliotheque =>
        Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(choix.LaunchBox)) ?? choix.LaunchBox;

    static string LirePage()
    {
        try
        {
            return File.ReadAllText(FichierPage);
        }
        catch (IOException)
        {
            return "";
        }
    }

    static async Task AttendreArretAsync()
    {
        for (var i = 0; i < 60; i++)
        {
            using var processus = Process.Start(
                new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), ["query", Service])
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                }
            )!;

            // Le chiffre ne dépend pas de la langue de Windows : 1 = arrêté.
            if (Regex.IsMatch(await processus.StandardOutput.ReadToEndAsync(), @":\s+1\s"))
            {
                return;
            }

            await Task.Delay(500);
        }

        throw new InvalidOperationException(
            "Le service ne s'arrête pas. Redémarrez Windows, puis relancez l'installation."
        );
    }

    /// <summary>
    /// Attend la réponse du serveur, et vérifie que c'est bien lui grâce à l'empreinte écrite dans sa page protégée.
    /// </summary>
    async Task AttendreServeurAsync()
    {
        for (var i = 0; i < 90; i++)
        {
            if (FingerprintLine().Match(LirePage()) is { Success: true } correspondance)
            {
                Fingerprint = correspondance.Groups[1].Value;

                try
                {
                    using var serveur = Connecter();
                    await serveur.InfoAsync();
                    return;
                }
                catch (Exception erreur) when (erreur is HttpRequestException or ErreurServeurException)
                {
                    // il démarre encore
                }
            }

            await Task.Delay(1000);
        }

        throw new InvalidOperationException(
            $"Le service est installé, mais il ne répond pas sur le port {choix.Port}. Essayez un autre port."
        );
    }

    ConnexionServeur Connecter() => new(new Uri($"https://localhost:{choix.Port}/"), Fingerprint, null);

    async Task CreerAdministrateurAsync()
    {
        var code = CodeLine().Match(LirePage());

        if (!code.Success)
        {
            throw new InvalidOperationException("Le code d'installation est introuvable. Relancez l'installation.");
        }

        using var serveur = Connecter();
        await serveur.SetupAsync(new(WebUtility.HtmlDecode(code.Groups[1].Value), choix.User.Trim(), choix.Password));
    }

    /// <summary>Emplacements et sauvegarde choisis ici ; le backoffice permet ensuite de tout changer.</summary>
    void EcrireReglages()
    {
        var json = ReadSettings();

        if (!choix.Installed)
        {
            DefinirDossiers(json);
        }

        ReglagesDomaine reglagesDomaine;

        if (choix.UseDomain)
        {
            reglagesDomaine = new ReglagesDomaine(
                choix.CleanDomain!,
                choix.Provider,
                choix.Certificate,
                choix.Certificate && choix.Terms,
                choix.Certificate && choix.Hsts
            );
        }
        else
        {
            reglagesDomaine = new ReglagesDomaine();
        }

        json["Domain"] = JsonSerializer.SerializeToNode(reglagesDomaine);

        if (choix.UseDomain)
        {
            json["Access"] = JsonSerializer.SerializeToNode(new ReglagesAcces(choix.AdminLocal, choix.GuestsLocal));
        }
        else
        {
            json["Access"] = null;
        }

        File.WriteAllText(FichierReglages, json.ToJsonString());

        // Les clés vont dans un fichier à part, chiffré pour ce PC. Celles d'un ancien fournisseur sont effacées.
        var secrets = new FichierSecrets(Path.Combine(DossierRaxo, "data"));
        HashSet<string> utilises;

        if (choix.UseDomain)
        {
            utilises = FournisseurDns
                .Info(choix.Provider)!
                .Keys
                .Select(cle => cle.Id)
                .ToHashSet();
        }
        else
        {
            utilises = [];
        }

        secrets.Write([
            .. FournisseurDns
                .All
                .SelectMany(fournisseur => fournisseur.Keys)
                .Where(cle => !utilises.Contains(cle.Id))
                .Select(cle => (cle.Id, (string?)null)),
            .. choix
                .Keys.Where(paire => paire.Value != "" && utilises.Contains(paire.Key))
                .Select(paire => (paire.Key, (string?)paire.Value)),
        ]);

        if (!choix.EncryptBackups)
        {
            secrets.SetBackupPassword(null);
        }
        else if (choix.BackupPassword != "")
        {
            secrets.SetBackupPassword(choix.BackupPassword);
        }

        // Un ancien compte rendu ferait croire que c'est déjà fini.
        File.Delete(FichierEtat);
    }

    /// <summary>
    /// Attend que le serveur ait réglé l'adresse et obtenu le certificat. Un échec n'annule pas l'installation : le
    /// serveur réessaiera.
    /// </summary>
    static async Task<string?> AttendreDomaineAsync()
    {
        for (var i = 0; i < 420; i++)
        {
            try
            {
                var etat = JsonSerializer.Deserialize<EtatDomaine>(File.ReadAllText(FichierEtat));

                if (etat?.State == EtatsDomaine.Ready)
                {
                    return null;
                }

                if (etat?.State == EtatsDomaine.Failed)
                {
                    return $"Le serveur marche sur le réseau local, mais le nom de domaine n'est pas prêt. {etat.Error} Il réessaiera tout seul ; le backoffice permet de corriger, rubrique « Domaine et sécurité ».";
                }
            }
            catch (Exception erreur) when (erreur is IOException or UnauthorizedAccessException or JsonException)
            {
                // en cours d'écriture
            }

            await Task.Delay(1000);
        }

        return "Le nom de domaine prend plus de temps que prévu. Suivez son état dans le backoffice, rubrique « Domaine et sécurité ».";
    }

    void DefinirDossiers(JsonObject json)
    {
        var places = new JsonObject();

        void Definir(string id, string chemin, string normal)
        {
            chemin = Path.TrimEndingDirectorySeparator(Path.GetFullPath(chemin));

            if (!chemin.Equals(normal, StringComparison.OrdinalIgnoreCase))
            {
                places[id] = chemin;
            }
        }

        Definir(Emplacements.LaunchBox, choix.LaunchBox, Path.Combine(RacineBibliotheque, "Launchbox"));
        Definir(Emplacements.Emulators, choix.Emulators, Path.Combine(RacineBibliotheque, "Emulateurs"));
        Definir(Emplacements.Backups, choix.Backups, DefaultBackups);
        json["Places"] = places;
        json["Backup"] = JsonSerializer.SerializeToNode(new PlanSauvegarde(choix.AutoBackup, 4, 1, 7, []));
    }
}
