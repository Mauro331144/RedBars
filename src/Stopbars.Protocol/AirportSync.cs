using System.Text.Json;

namespace Stopbars.Protocol;

/// <summary>
/// Gets airport files from the stopbar server into the local data folder: a file that exists locally is used as is; otherwise the server's
/// copy is downloaded; controllers (with the token) may ask the server to build a missing airport from OpenStreetMap.
/// </summary>
public static class AirportSync
{
    static readonly HttpClient Http = CreateClient();
    static HttpClient CreateClient()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(10), MaxResponseContentBufferSize = 16 * 1024 * 1024 };   // building an airport can take minutes
        h.DefaultRequestHeaders.UserAgent.ParseAdd("redbar-client");
        return h;
    }

    /// <summary>ws://host/ws -> http://host/</summary>
    public static Uri HttpBase(Uri ws) => new UriBuilder(ws) { Scheme = ws.Scheme == "wss" ? "https" : "http", Path = "/", Query = "" }.Uri;

    public static string FilePath(string dataDir, string icao) => Path.Combine(dataDir, icao.ToUpperInvariant() + ".json");

    /// <summary>
    /// Makes sure dataDir has the airport. Returns null on success, otherwise a short reason. callsign: the controller's callsign; if the server does not
    /// have the airport either, it is asked to build it (accepted while that callsign is online on IVAO). testToken is only for the server owner's tests.
    /// </summary>
    public static async Task<string?> EnsureAsync(string icao, string dataDir, Uri server, string? callsign, CancellationToken ct, Action<string>? busy = null, string? testToken = null)
    {
        icao = icao.ToUpperInvariant();
        if (!ValidIcao(icao)) return "Not a valid ICAO code.";
        if (File.Exists(FilePath(dataDir, icao))) return null;
        var url = new Uri(HttpBase(server), $"api/airports/{icao}");
        try
        {
            using var get = await Http.GetAsync(url, ct);
            if (get.IsSuccessStatusCode) return await Save(dataDir, icao, get, ct);
            if (string.IsNullOrEmpty(callsign) && string.IsNullOrEmpty(testToken)) return $"The server has no data for {icao}.";
            busy?.Invoke($"Building the map for {icao} from OpenStreetMap, this can take a few minutes (only the first time anyone controls this airport)…");
            using var post = new HttpRequestMessage(HttpMethod.Post, url);
            if (!string.IsNullOrEmpty(callsign)) post.Headers.Add("X-Callsign", callsign);
            if (!string.IsNullOrEmpty(testToken)) post.Headers.Add("X-Controller-Token", testToken);
            using var res = await Http.SendAsync(post, ct);
            if (res.IsSuccessStatusCode) return await Save(dataDir, icao, res, ct);
            return $"Could not create {icao}: {(await res.Content.ReadAsStringAsync(ct)).Trim()} (HTTP {(int)res.StatusCode})";
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException or JsonException)
        {
            return $"Airport data for {icao} not available: {e.Message}";
        }
    }

    /// <summary>Downloads every airport the server has that is missing locally (pilots). Returns the ICAOs that were added.</summary>
    public static async Task<List<string>> DownloadMissingAsync(string dataDir, Uri server, CancellationToken ct)
    {
        var added = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(new Uri(HttpBase(server), "api/airports"), ct));
            foreach (var icao in doc.RootElement.EnumerateArray().Select(a => a.GetProperty("icao").GetString()).Where(i => ValidIcao(i) && !File.Exists(FilePath(dataDir, i!))).Select(i => i!))   // a server must not choose arbitrary file names
                if (await EnsureAsync(icao, dataDir, server, null, ct) is null) added.Add(icao);
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or JsonException or TaskCanceledException or IOException or UnauthorizedAccessException or InvalidOperationException or KeyNotFoundException) { }
        return added;
    }

    /// <summary>Four letters A-Z: nothing else may become part of a file name or URL.</summary>
    public static bool ValidIcao(string? icao) => icao is { Length: 4 } && icao.All(c => c is >= 'A' and <= 'Z');

    const int MaxFileBytes = 8 * 1024 * 1024;

    /// <summary>Structure check so that a broken or hostile file can never be stored and then crash every client start. Null = fine.</summary>
    public static string? Validate(JsonElement root, string icao)
    {
        const string bad = "The server sent a file that does not match the airport.";
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("icao", out var id) || id.ValueKind != JsonValueKind.String || id.GetString() != icao
            || !root.TryGetProperty("stopbars", out var bars) || bars.ValueKind != JsonValueKind.Array || bars.GetArrayLength() > 2000) return bad;
        var ids = new HashSet<string>();
        foreach (var b in bars.EnumerateArray())
        {
            if (b.ValueKind != JsonValueKind.Object || !b.TryGetProperty("id", out var bid) || bid.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(bid.GetString())
                || !ids.Add(bid.GetString()!) || !b.TryGetProperty("lights", out var ls) || ls.ValueKind != JsonValueKind.Array || ls.GetArrayLength() is 0 or > 200) return bad;
            foreach (var l in ls.EnumerateArray())
                if (l.ValueKind != JsonValueKind.Object || !l.TryGetProperty("lat", out var la) || !l.TryGetProperty("lon", out var lo)
                    || la.ValueKind != JsonValueKind.Number || lo.ValueKind != JsonValueKind.Number || !la.TryGetDouble(out var lat) || !lo.TryGetDouble(out var lon) || Math.Abs(lat) > 90 || Math.Abs(lon) > 180) return bad;
        }
        return null;
    }

    static async Task<string?> Save(string dataDir, string icao, HttpResponseMessage res, CancellationToken ct)
    {
        if (res.Content.Headers.ContentLength > MaxFileBytes) return "Airport file is too large.";
        var json = await res.Content.ReadAsStringAsync(ct);
        if (json.Length > MaxFileBytes) return "Airport file is too large.";
        using (var doc = JsonDocument.Parse(json))   // never store something that is not the airport asked for
            if (Validate(doc.RootElement, icao) is { } why) return why;
        Directory.CreateDirectory(dataDir);
        var tmp = FilePath(dataDir, icao) + ".tmp";
        await File.WriteAllTextAsync(tmp, json, ct);
        File.Move(tmp, FilePath(dataDir, icao), overwrite: true);
        return null;
    }
}
