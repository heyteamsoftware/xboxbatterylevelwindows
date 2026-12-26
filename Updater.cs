// Mira en GitHub si hay una versión nueva. No descarga ni instala nada: solo avisa.

using System.Text.Json;

static class Updater
{
    public const string DownloadPage = "https://github.com/heyteamsoftware/xboxbatterylevelwindows/releases/latest";
    const string Api = "https://api.github.com/repos/heyteamsoftware/xboxbatterylevelwindows/releases/latest";

    public static Version Current => ParseVersion(Application.ProductVersion) ?? new Version(0, 0, 0);

    /// La versión publicada si es más nueva que esta; null si no la hay. Lanza una excepción si no se puede consultar.
    public static async Task<Version?> FindNewerAsync()
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("XboxBatteryTray");
        var latest = ParseRelease(await http.GetStringAsync(Api));
        return latest > Current ? latest : null;
    }

    /// Versión de la release; null si no lleva todavía el .exe (nada que descargar).
    public static Version? ParseRelease(string json)
    {
        using var doc = JsonDocument.Parse(json);
        bool hasExe = doc.RootElement.GetProperty("assets").EnumerateArray().Any(a =>
            string.Equals(a.GetProperty("name").GetString(), Installer.ExeName, StringComparison.OrdinalIgnoreCase));
        return hasExe ? ParseVersion(doc.RootElement.GetProperty("tag_name").GetString()) : null;
    }

    static Version? ParseVersion(string? s) =>
        Version.TryParse(s?.TrimStart('v').Split('+', '-')[0], out var v) ? new Version(v.Major, v.Minor, Math.Max(v.Build, 0)) : null;
}
