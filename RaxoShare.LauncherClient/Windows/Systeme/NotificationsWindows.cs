using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32;
using RaxoShare.Network.Client;
using Windows.UI.Notifications;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Notifications de Windows. Une panne (service arrêté, stratégie d'entreprise…) n'empêche jamais le launcher de
/// fonctionner.
/// </summary>
static class NotificationsWindows
{
    /// <summary>Identifiant connu de Windows ; Package.wxs retire sa clé à la désinstallation.</summary>
    const string Application = "RaxoShare.Launcher";

    const int MaxGardees = 50;

    // Windows ne signale le clic que si l'objet existe encore, même longtemps après l'affichage.
    static readonly Queue<ToastNotification> Gardees = [];

    /// <summary>L'utilisateur a cliqué. Déclenché depuis un autre thread.</summary>
    public static event Action<Nouveaute>? Clicked;

    /// <summary>Déclare le nom et l'icône affichés par Windows, sans droits d'administrateur.</summary>
    public static void Register() =>
        Essayer(() =>
        {
            Directory.CreateDirectory(Program.DataDir);
            var image = Path.Combine(Program.DataDir, "notification.png");

            using (var flux = Avalonia.Platform.AssetLoader.Open(new Uri("avares://RaxoShare/Assets/raxo.ico")))
            using (var icone = new Icon(flux, 128, 128))
            using (var dessin = icone.ToBitmap())
            {
                dessin.Save(image, ImageFormat.Png);
            }

            using var cle = Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\" + Application);
            cle.SetValue("DisplayName", "RaxoShare");
            cle.SetValue("IconUri", image);

            // Celles d'un arrêt brutal ne répondraient plus au clic.
            ToastNotificationManager.History.Clear(Application);
        });

    /// <summary>Renvoie false si Windows ne peut pas l'afficher : panne, ou notifications désactivées.</summary>
    public static bool Show(Nouveaute nouveaute)
    {
        bool autorisee = false;

        bool envoyee = Essayer(() =>
        {
            ToastNotifier afficheur = ToastNotificationManager.CreateToastNotifier(Application);

            var contenu = new XElement(
                "toast",
                new XElement(
                    "visual",
                    new XElement(
                        "binding",
                        new XAttribute("template", "ToastGeneric"),
                        new XElement("text", Nettoyer(nouveaute.Title)),
                        new XElement("text", Nettoyer(nouveaute.Text))
                    )
                )
            );

            var document = new Windows.Data.Xml.Dom.XmlDocument();
            document.LoadXml(contenu.ToString(SaveOptions.DisableFormatting));

            // Même sujet : la nouvelle remplace l'ancienne au lieu de s'empiler.
            var notification = new ToastNotification(document)
            {
                Group = nouveaute.Kind,
                Tag = Convert.ToHexString(
                    SHA256.HashData(Encoding.UTF8.GetBytes(nouveaute.Target ?? nouveaute.Title))
                )[..16],
            };

            notification.Activated += (_, _) => Clicked?.Invoke(nouveaute);
            Gardees.Enqueue(notification);

            if (Gardees.Count > MaxGardees)
            {
                Gardees.Dequeue();
            }

            afficheur.Show(notification);
            autorisee = afficheur.Setting == NotificationSetting.Enabled;
        });

        return envoyee && autorisee;
    }

    /// <summary>Retire tout du centre de notifications : session fermée ou launcher quitté.</summary>
    public static void Clear() =>
        Essayer(() =>
        {
            Gardees.Clear();
            ToastNotificationManager.History.Clear(Application);
        });

    /// <summary>Retire les caractères de contrôle, interdits en XML ; les emojis restent.</summary>
    static string Nettoyer(string texte) =>
        string.Concat(texte.Where(lettre => XmlConvert.IsXmlChar(lettre) || char.IsSurrogate(lettre)));

    static bool Essayer(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception erreur)
        {
            Trace.WriteLine("Notification impossible : " + erreur);
            return false;
        }
    }
}
