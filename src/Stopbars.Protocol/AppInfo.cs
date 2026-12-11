using System.Text.Json;

namespace Stopbars.Protocol;

/// <summary>Product name and version, plus a simple log file and update check shared by the programs.</summary>
public static class AppInfo
{
    public const string Name = "RedBars";
    public const string Version = "0.2.0";
}

/// <summary>Writes lines to "<name>.log" next to the program (for bug reports); at 1 MB the old file is kept as ".old". Never throws.</summary>
public static class FileLog
{
    static readonly object Gate = new();

    public static void Write(string name, string line)
    {
        try
        {
            lock (Gate)
            {
                var path = Path.Combine(AppContext.BaseDirectory, name + ".log");
                if (File.Exists(path) && new FileInfo(path).Length > 1_000_000) File.Move(path, path + ".old", overwrite: true);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* read-only folder: no log file */ }
    }
}

public static class UpdateCheck
{
    /// <summary>Asks the server for the newest client version; returns a one-line hint if this program is older, otherwise null.</summary>
    public static async Task<string?> CheckAsync(Uri server, CancellationToken ct)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            using var doc = JsonDocument.Parse(await http.GetStringAsync(new Uri(AirportSync.HttpBase(server), "api/version"), ct));
            var latest = doc.RootElement.GetProperty("latest").GetString() ?? "";
            var url = doc.RootElement.TryGetProperty("download", out var d) ? d.GetString() : null;
            if (Version.TryParse(latest, out var l) && Version.TryParse(AppInfo.Version, out var mine) && l > mine)
                return $"A newer version ({latest}) is available{(string.IsNullOrEmpty(url) ? "." : ": " + url)}";
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or JsonException or KeyNotFoundException or TaskCanceledException) { }
        return null;
    }
}
