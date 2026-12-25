using RaxoShare.Network.Serveur;

if (OperatingSystem.IsWindows() && args.Contains(InstallateurMiseAJour.Argument))
{
    InstallateurMiseAJour.Run();
    return;
}

if (OperatingSystem.IsWindows())
{
    args = [.. HoteWindows.InstalledSettings(), .. args];
}
var app = ApplicationServeur.Build(args);
var page = app.Configuration["RAXO_PAGE"];
var port = app.Services.GetRequiredService<ConfigurationServeur>().Network.Port; // illisibles après l'arrêt
try
{
    app.Run();
}
catch (Exception erreur)
    when (!string.IsNullOrEmpty(page) && (erreur is IOException or System.Net.Sockets.SocketException))
{
    // Le port est occupé : un service n'a pas d'écran, la page de connexion l'explique.
    PageConnexion.WriteError(
        page!,
        $"Le port {port} est déjà utilisé par un autre programme, ou réservé par Windows. Relancez l'installateur du serveur et choisissez un autre port."
    );

    Environment.ExitCode = 1;
}
