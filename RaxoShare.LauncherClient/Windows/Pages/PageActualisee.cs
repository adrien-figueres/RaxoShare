using Avalonia.Controls;
using Avalonia.Threading;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Page dont le contenu vient du serveur et se met à jour tout seul. Les champs de saisie sont gardés par la page.
/// </summary>
abstract class PageActualisee<T>(Bureau bureau, double secondes) : Page(bureau)
    where T : class
{
    protected T? Data;

    string _horodatage = "";
    string _erreur = "";

    DateTime _suivant;
    bool _chargement;

    protected abstract Task<T> Fetch();

    protected abstract Control Show(T donnees);

    protected override string Key() => _horodatage + _erreur;

    protected override void Tick()
    {
        if (_chargement || DateTime.UtcNow < _suivant)
        {
            return;
        }

        Reload();
    }

    protected async void Reload()
    {
        _chargement = true;
        _suivant = DateTime.UtcNow.AddSeconds(secondes);

        try
        {
            var donnees = await Fetch();
            var horodatage = System.Text.Json.JsonSerializer.Serialize(donnees);

            if (horodatage != _horodatage)
            {
                Data = donnees;
                _horodatage = horodatage;
            }

            _erreur = "";
        }
        catch (Exception erreur)
        {
            _erreur = Data is null ? Bureau.Explain(erreur) : "";
        }

        _chargement = false;
        Update();
    }

    protected override Control Build()
    {
        Ambiance.Rest();

        if (Data is { } donnees)
        {
            return Show(donnees);
        }

        return Ui.Column(24, Back(), Ui.Text(_erreur == "" ? "Chargement…" : _erreur, 16, Ui.Mut));
    }

    protected Control Back() => Ui.Row(0, Ui.Button("Retour", Shell.Back));

    /// <summary>Remet un champ dans la page reconstruite, avec le curseur s'il l'avait.</summary>
    protected static TextBox Keep(TextBox saisie)
    {
        var actif = saisie.IsFocused;
        (saisie.Parent as Panel)?.Children.Remove(saisie);

        if (actif)
        {
            Dispatcher.UIThread.Post(() => saisie.Focus(), DispatcherPriority.Loaded);
        }

        return saisie;
    }
}
