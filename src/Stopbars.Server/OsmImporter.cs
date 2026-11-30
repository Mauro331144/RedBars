using System.Text.Json;

namespace Stopbars.Server;

/// <summary>
/// Builds stopbar data for any airport from OpenStreetMap (Overpass API, free, ODbL). Same algorithm as tools/osm_import.py:
/// every runway holding position gets lamps across its taxiway, 3 m apart, 3 m before the OSM point on the approach side; the file also carries a
/// simplified runway/taxiway layout for the controller map. Output is a draft, not checked against the AIP. No payware scenery data is involved.
/// </summary>
public static class OsmImporter
{
    public sealed record Result(string Json, int Stopbars, int Skipped);

    const double Spacing = 3, DefaultWidth = 18, MaxWidth = 27, Offset = 3;
    const int Radius = 4500;
    static readonly string[] Endpoints =
        ["https://overpass-api.de/api/interpreter", "https://overpass.private.coffee/api/interpreter", "https://overpass.kumi.systems/api/interpreter"];
    static readonly JsonSerializerOptions Out = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    record P(double X, double Y);
    record Bar(string Id, string Runway, string Type, double Heading, List<object> Lights, long Osm);
    record Way(string Ref, Dictionary<string, string> Tags, List<P> Pts);

    public static bool ValidIcao(string icao) => icao.Length == 4 && icao.All(c => c is >= 'A' and <= 'Z');

    public static async Task<Result> ImportAsync(string icao, HttpClient http, CancellationToken ct, TimeSpan? retryBase = null)
    {
        if (!ValidIcao(icao)) throw new ArgumentException("ICAO must be four letters A-Z.");
        var centre = (await Overpass(http, retryBase ?? TimeSpan.FromSeconds(5), $"[out:json][timeout:60];nwr[\"aeroway\"=\"aerodrome\"][\"icao\"=\"{icao}\"];out center 1;", ct)).GetProperty("elements");
        if (centre.GetArrayLength() == 0) throw new InvalidOperationException($"No aerodrome with icao={icao} in OpenStreetMap.");
        var c = centre[0];
        var ce = c.TryGetProperty("lat", out _) ? c : c.GetProperty("center");
        double lat0 = ce.GetProperty("lat").GetDouble(), lon0 = ce.GetProperty("lon").GetDouble();
        double dlat = Radius / 110540.0, dlon = Radius / (111320 * Math.Cos(lat0 * Math.PI / 180));
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var box = string.Create(inv, $"({lat0 - dlat:F5},{lon0 - dlon:F5},{lat0 + dlat:F5},{lon0 + dlon:F5})");
        var data = (await Overpass(http, retryBase ?? TimeSpan.FromSeconds(5), "[out:json][timeout:240];(node[\"aeroway\"=\"holding_position\"][\"holding_position:type\"=\"runway\"]" + box
            + ";way[\"aeroway\"=\"taxiway\"]" + box + ";way[\"aeroway\"=\"runway\"]" + box + ";);out geom qt;", ct)).GetProperty("elements");

        var holds = new List<(long Id, double Lat, double Lon, Dictionary<string, string> Tags)>();
        var taxiways = new List<Way>(); var runways = new List<Way>();
        foreach (var e in data.EnumerateArray())
        {
            var tags = e.TryGetProperty("tags", out var t) ? t.EnumerateObject().ToDictionary(x => x.Name, x => x.Value.ToString()) : [];
            switch (e.GetProperty("type").GetString())
            {
                case "node": holds.Add((e.GetProperty("id").GetInt64(), e.GetProperty("lat").GetDouble(), e.GetProperty("lon").GetDouble(), tags)); break;
                case "way" when e.TryGetProperty("geometry", out var g):
                    var pts = g.EnumerateArray().Select(p => ToXy(p.GetProperty("lat").GetDouble(), p.GetProperty("lon").GetDouble(), lat0, lon0)).ToList();
                    if (tags.GetValueOrDefault("aeroway") == "taxiway") taxiways.Add(new Way(tags.GetValueOrDefault("ref", ""), tags, pts));
                    else if (tags.GetValueOrDefault("aeroway") == "runway") runways.Add(new Way(tags.GetValueOrDefault("ref", "?"), tags, pts));
                    break;
            }
        }

        var stopbars = new List<Bar>(); var used = new HashSet<string>(); int skipped = 0;
        foreach (var h in holds)
        {
            var p = ToXy(h.Lat, h.Lon, lat0, lon0);
            var cand = taxiways.Select(w => (N: Nearest(p, w.Pts), w)).Where(x => x.N is { D: < 25 }).ToList();
            var rw = runways.Select(w => (N: Nearest(p, w.Pts), w)).Where(x => x.N is not null).ToList();
            if (cand.Count == 0 || rw.Count == 0) { skipped++; continue; }
            var (n, tw) = cand.MinBy(x => x.N!.Value.D);
            var rn = rw.MinBy(x => x.N!.Value.D).N!.Value;
            var u = n!.Value.U;
            if ((rn.Q.X - p.X) * u.X + (rn.Q.Y - p.Y) * u.Y < 0) u = new P(-u.X, -u.Y);   // heading points from the taxiway towards the runway
            var width = tw.Tags.TryGetValue("width", out var ws) && double.TryParse(ws.Split(' ')[0].Replace(',', '.'), inv, out var wv) ? wv : DefaultWidth;
            if (!double.IsFinite(width)) width = DefaultWidth;
            width = Math.Clamp(width, 6, MaxWidth);                                       // OSM width tags are sometimes wrong (negative, zero, NaN): never produce a bar without lights
            var count = (int)(width / Spacing);
            var bx = p.X - u.X * Offset; var by = p.Y - u.Y * Offset;
            var side = new P(-u.Y, u.X);
            var lights = new List<object>();
            for (var i = -(count / 2); i <= count / 2; i++)
            {
                var (la, lo) = ToLl(bx + side.X * i * Spacing, by + side.Y * i * Spacing, lat0, lon0);
                lights.Add(new { lat = Math.Round(la, 7), lon = Math.Round(lo, 7) });
            }
            var baseId = h.Tags.GetValueOrDefault("ref") is { Length: > 0 } r ? r : tw.Tags.GetValueOrDefault("ref") is { Length: > 0 } tr ? tr : $"HP{h.Id}";
            baseId = new string(baseId.Where(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.').Take(16).ToArray());   // the ref tag is editable by anyone on OSM
            if (baseId.Length == 0) baseId = $"HP{h.Id}";
            var id = baseId; var k = 1;
            while (!used.Add(id)) id = $"{baseId}-{++k}";                                // several holding points may share a ref: L10, L10-2, ...
            var heading = Math.Round((Math.Atan2(u.X, u.Y) * 180 / Math.PI + 360) % 360, 1);
            stopbars.Add(new Bar(id, rw.MinBy(x => x.N!.Value.D).w.Ref, "runway", heading, lights, h.Id));
        }

        double[][] Line(List<P> pts) => Simplify(pts, 2.0).Select(q => { var (la, lo) = ToLl(q.X, q.Y, lat0, lon0); return new[] { Math.Round(la, 6), Math.Round(lo, 6) }; }).ToArray();
        var json = JsonSerializer.Serialize(new
        {
            icao, dataVersion = 1,
            source = $"OpenStreetMap (ODbL), {DateTime.UtcNow:yyyy-MM-dd}, automatic import, NOT checked against the AIP. Lamps {Spacing} m apart, {Offset} m before the OSM holding point.",
            layout = new
            {
                runways = runways.Select(w => new { @ref = w.Ref, points = Line(w.Pts) }).ToArray(),
                taxiways = taxiways.Select(w => new { @ref = w.Ref, points = Line(w.Pts) }).ToArray(),
            },
            stopbars = stopbars.OrderBy(s => s.Id, StringComparer.Ordinal).ToArray(),
        }, Out);
        return new Result(json, stopbars.Count, skipped);
    }

    static async Task<JsonElement> Overpass(HttpClient http, TimeSpan retryBase, string query, CancellationToken ct)
    {
        Exception? last = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            foreach (var url in Endpoints)
                try
                {
                    using var res = await http.GetAsync(url + "?data=" + Uri.EscapeDataString(query), ct);
                    res.EnsureSuccessStatusCode();
                    using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                    return doc.RootElement.Clone();
                }
                catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested) { last = e; }
            await Task.Delay(retryBase * (attempt + 1), ct);
        }
        throw new InvalidOperationException($"Overpass (OpenStreetMap) not reachable: {last?.Message}");
    }

    static P ToXy(double lat, double lon, double lat0, double lon0) => new((lon - lon0) * 111320 * Math.Cos(lat0 * Math.PI / 180), (lat - lat0) * 110540);
    static (double Lat, double Lon) ToLl(double x, double y, double lat0, double lon0) => (lat0 + y / 110540, lon0 + x / (111320 * Math.Cos(lat0 * Math.PI / 180)));

    /// <summary>Nearest point on a polyline: distance, point, unit direction of that segment.</summary>
    static (double D, P Q, P U)? Nearest(P p, List<P> pts)
    {
        (double D, P Q, P U)? best = null;
        for (var i = 0; i + 1 < pts.Count; i++)
        {
            P a = pts[i], b = pts[i + 1];
            double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy;
            if (l2 == 0) continue;
            var t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l2, 0, 1);
            var q = new P(a.X + t * dx, a.Y + t * dy);
            var d = Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y));
            if (best is null || d < best.Value.D) { var l = Math.Sqrt(l2); best = (d, q, new P(dx / l, dy / l)); }
        }
        return best;
    }

    /// <summary>Douglas-Peucker line simplification, tolerance in metres.</summary>
    static List<P> Simplify(List<P> pts, double tol)
    {
        if (pts.Count < 3) return pts;
        P a = pts[0], b = pts[^1];
        double dx = b.X - a.X, dy = b.Y - a.Y, l = Math.Sqrt(dx * dx + dy * dy);
        if (l == 0) l = 1e-9;
        int idx = 0; double dmax = 0;
        for (var i = 1; i < pts.Count - 1; i++)
        {
            var d = Math.Abs(dy * pts[i].X - dx * pts[i].Y + b.X * a.Y - b.Y * a.X) / l;
            if (d > dmax) { idx = i; dmax = d; }
        }
        if (dmax <= tol) return [a, b];
        return [.. Simplify(pts[..(idx + 1)], tol)[..^1], .. Simplify(pts[idx..], tol)];
    }
}
