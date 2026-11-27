using System.Text.Json;

namespace Stopbars.Controller.Core;

/// <summary>A runway or taxiway centre line (lat/lon points).</summary>
public sealed record MapLine(string Ref, List<(double Lat, double Lon)> Points);

/// <summary>A stopbar marker on the map (centre of its lamps).</summary>
public sealed record MapBar(string Id, string Runway, double Lat, double Lon);

/// <summary>Everything the controller UI needs from data/airports/&lt;ICAO&gt;.json: stopbars with runway, and the simplified layout for the map.</summary>
public sealed record AirportMap(List<MapLine> Runways, List<MapLine> Taxiways, List<MapBar> Bars)
{
    public bool HasLayout => Runways.Count + Taxiways.Count > 0;
}

public static class AirportLayout
{
    /// <summary>stopbar id -> runway designator (e.g. "07C/25C"). Empty if the file is not found.</summary>
    public static Dictionary<string, string> Runways(string icao, string? dataDir = null) =>
        Load(icao, dataDir).Bars.ToDictionary(b => b.Id, b => b.Runway);

    public static AirportMap Load(string icao, string? dataDir = null)
    {
        var file = FindFile(icao, dataDir);
        if (file is null) return new AirportMap([], [], []);
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var root = doc.RootElement;
        var bars = new List<MapBar>();
        foreach (var sb in root.GetProperty("stopbars").EnumerateArray())
        {
            var lights = sb.GetProperty("lights").EnumerateArray().Select(l => (l.GetProperty("lat").GetDouble(), l.GetProperty("lon").GetDouble())).ToList();
            bars.Add(new MapBar(sb.GetProperty("id").GetString()!, sb.TryGetProperty("runway", out var r) ? r.GetString() ?? "?" : "?",
                lights.Average(l => l.Item1), lights.Average(l => l.Item2)));
        }
        List<MapLine> Lines(string name) => !root.TryGetProperty("layout", out var lay) || !lay.TryGetProperty(name, out var arr) ? [] :
            arr.EnumerateArray().Select(e => new MapLine(e.GetProperty("ref").GetString() ?? "",
                e.GetProperty("points").EnumerateArray().Select(p => (p[0].GetDouble(), p[1].GetDouble())).ToList())).ToList();
        return new AirportMap(Lines("runways"), Lines("taxiways"), bars);
    }

    static string? FindFile(string icao, string? dataDir)
    {
        if (dataDir is not null) return Path.Combine(dataDir, icao + ".json") is var f && File.Exists(f) ? f : null;
        if (Environment.GetEnvironmentVariable("STOPBARS_DATA_DIR") is { Length: > 0 } e && File.Exists(Path.Combine(e, icao + ".json")))
            return Path.Combine(e, icao + ".json");
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(start); d is not null; d = d.Parent)
                if (Path.Combine(d.FullName, "data", "airports", icao + ".json") is var f && File.Exists(f)) return f;
        return null;
    }
}
