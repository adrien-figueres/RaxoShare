namespace RaxoShare.Network.Client;

/// <summary>Capture prise sur cette machine. Media est renseigné une fois publiée sur le profil.</summary>
public sealed record CaptureLocale(string File, string GameId, string GameTitle, DateTimeOffset Date, string? Media);
