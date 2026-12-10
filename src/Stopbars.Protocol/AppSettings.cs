using System.Text.Json;

namespace Stopbars.Protocol;

/// <summary>
/// Settings shared by the programs, read from stopbars.json next to the program (created with defaults on first start, so the
/// file can simply be edited in Notepad). Environment variables of the same meaning still override the file.
/// </summary>
public sealed class AppSettings
{
    /// <summary>WebSocket URL of the stopbar server.</summary>
    public string Server { get; set; } = "ws://127.0.0.1:5080/ws";
    /// <summary>Only for the server owner's tests (logs in without the IVAO online check). Normal controllers leave it empty: the server checks the public IVAO list.</summary>
    public string Token { get; set; } = "";
    /// <summary>TCP port of Aurora's 3rd-party interface.</summary>
    public int AuroraPort { get; set; } = 1130;
    /// <summary>Pilot client: stopbars within this distance of the aircraft are shown in the simulator.</summary>
    public double VisibleRadiusM { get; set; } = 400;
    /// <summary>Pilot client (Windows): start with Windows and wait for the simulator. Applied at every start; set false to undo.</summary>
    public bool StartWithWindows { get; set; } = false;
    /// <summary>Pilot client: rotation of the lamps in degrees. 180 = lens towards the approaching aircraft (away from the runway); use 0 if the lamps show the wrong way.</summary>
    public double LampHeadingOffset { get; set; } = 180;
    /// <summary>Pilot client: sideways shift of the stopbar rows per airport (ICAO), in metres, seen from the aircraft looking towards the runway: positive = right, negative = left. Written by the pilot window's arrow buttons; overrides the built-in values.</summary>
    public Dictionary<string, double> AirportOffsetsM { get; set; } = [];

    /// <summary>Measured in the simulator: the painted centreline is off the scenery's path data (EDDM with Simwings: 3 m).</summary>
    static readonly Dictionary<string, double> BuiltInOffsetsM = new() { ["EDDM"] = 3.0 };

    /// <summary>Offset in metres for an airport: the user's own value, else the built-in one, else 0.</summary>
    public double OffsetFor(string icao)
    {
        icao = icao.ToUpperInvariant();
        return AirportOffsetsM.TryGetValue(icao, out var v) ? v : BuiltInOffsetsM.GetValueOrDefault(icao);
    }

    /// <summary>Remembers an offset (rounded to 0.1 m) and writes only that key into stopbars.json, so nothing else in the file changes.</summary>
    public void SaveOffset(string icao, double metres, string fileName = "stopbars.json")
    {
        icao = icao.ToUpperInvariant();
        metres = Math.Round(Math.Clamp(metres, -15, 15), 1);
        AirportOffsetsM[icao] = metres;
        var path = Path.Combine(AppContext.BaseDirectory, fileName);
        try
        {
            var root = File.Exists(path) ? System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path)) as System.Text.Json.Nodes.JsonObject ?? [] : [];
            var map = root["airportOffsetsM"] as System.Text.Json.Nodes.JsonObject ?? [];
            map[icao] = metres;
            root["airportOffsetsM"] = map;
            File.WriteAllText(path, root.ToJsonString(Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { /* read-only: applies until the program closes */ }
    }
    /// <summary>Pilot client: lamp brightness. "auto" = by the sun's height in the simulator (night / day); or force "night", "day", "bright".</summary>
    public string LampBrightness { get; set; } = "auto";
    /// <summary>Pilot client: which of the brighter variants "auto" uses in daylight: "day" (4x) or "bright" (16x).</summary>
    public string DayLampLevel { get; set; } = "day";
    /// <summary>Folder with the airport files; empty = "data/airports" next to the program.</summary>
    public string DataDir { get; set; } = "";

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static AppSettings Load(string fileName = "stopbars.json")
    {
        var path = Path.Combine(AppContext.BaseDirectory, fileName);
        var s = new AppSettings();
        try
        {
            if (File.Exists(path)) s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json) ?? s;
            else File.WriteAllText(path, JsonSerializer.Serialize(s, Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { /* unreadable or read-only: keep defaults */ }
        static string? Env(string k) => Environment.GetEnvironmentVariable(k) is { Length: > 0 } v ? v : null;
        if (Env("STOPBARS_SERVER") is { } srv) s.Server = srv;
        if (Env("STOPBARS_CONTROLLER_TOKEN") is { } tok) s.Token = tok;
        if (Env("AURORA_PORT") is { } ap && int.TryParse(ap, out var port)) s.AuroraPort = port;
        if (Env("STOPBARS_DATA_DIR") is { } dd) s.DataDir = dd;
        return s;
    }

    /// <summary>The airport folder: configured, or data/airports next to the program, or (development) found by walking up.</summary>
    public string ResolveDataDir()
    {
        if (DataDir.Length > 0 && Directory.Exists(DataDir)) return Path.GetFullPath(DataDir);
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
            for (var d = new DirectoryInfo(start); d is not null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "data", "airports"))) return Path.Combine(d.FullName, "data", "airports");
        return Path.Combine(AppContext.BaseDirectory, "data", "airports");
    }
}
