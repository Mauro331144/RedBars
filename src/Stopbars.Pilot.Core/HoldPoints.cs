using System.Buffers.Binary;

namespace Stopbars.Pilot.Core;

/// <summary>A holding position as defined by the loaded scenery (taken from the simulator, never stored).</summary>
public record HoldPoint(double Lat, double Lon, double HeadingDeg, int Kind);

/// <summary>
/// Places stopbars relative to the scenery's own holding points: each stopbar's reference position (the OSM hold
/// node, <see cref="OffsetM"/> in front of the lamp centre) is replaced by the nearest scenery hold point within
/// <c>maxM</c>. Bars without a match keep their OSM position. Pure function, no simulator needed.
/// </summary>
public static class HoldSnap
{
    public const double OffsetM = 3.0;   // importer puts the lamps this far before the hold node (see tools/osm_import.py)
    const double M = 111_320.0;          // metres per degree latitude

    public static (AirportData Data, int Snapped) Apply(AirportData airport, IReadOnlyList<HoldPoint> holds, double maxM = 40)
    {
        if (holds.Count == 0) return (airport, 0);
        var snapped = 0;
        var bars = airport.Stopbars.Select(b =>
        {
            var cLat = b.Lights.Average(l => l.Lat);
            var cLon = b.Lights.Average(l => l.Lon);
            var cos = Math.Cos(cLat * Math.PI / 180);
            var h = b.Heading * Math.PI / 180;
            var nodeLat = cLat + OffsetM * Math.Cos(h) / M;
            var nodeLon = cLon + OffsetM * Math.Sin(h) / (M * cos);
            var best = holds.Select(p => (P: p, D: Math.Sqrt(Math.Pow((p.Lat - nodeLat) * M, 2) + Math.Pow((p.Lon - nodeLon) * M * cos, 2))))
                            .OrderBy(x => x.D).First();
            if (best.D > maxM) return b;
            snapped++;
            double dLat = best.P.Lat - nodeLat, dLon = best.P.Lon - nodeLon;
            return b with { Lights = b.Lights.Select(l => new Light(l.Lat + dLat, l.Lon + dLon)).ToList() };
        }).ToList();
        return (airport with { Stopbars = bars }, snapped);
    }
}

/// <summary>A taxiway centreline segment of the scenery (TAXI_PATH between two taxi points) with its painted width in metres.</summary>
public record TaxiSegment(double Lat1, double Lon1, double Lat2, double Lon2, double WidthM);

/// <summary>Everything the pilot reads from the scenery of one airport: hold points and taxiway centrelines.</summary>
public record SceneryData(IReadOnlyList<HoldPoint> Holds, IReadOnlyList<TaxiSegment> Segments);

/// <summary>
/// Second placement step, after <see cref="HoldSnap"/>: moves each stopbar onto the scenery's taxiway centreline. The hold node
/// (<see cref="HoldSnap.OffsetM"/> in front of the lamp centre) is projected onto the nearest segment that runs roughly along the bar's
/// heading; the row is then centred on that point, turned exactly across the taxiway, and its length follows the taxiway width.
/// Bars without a fitting segment within <c>maxM</c> keep their position. Pure function.
/// </summary>
public static class CentreSnap
{
    const double M = 111_320.0, Spacing = 3.0, MinCos = 0.82;   // segment must be within ~35 degrees of the bar's heading

    /// <param name="lateralOffsetM">Extra sideways shift in metres, seen towards the runway: positive = right (for sceneries whose painted line is off the path data).</param>
    /// <param name="log">Optional: one line per centred bar (distance to the path, path width).</param>
    public static (AirportData Data, int Centred) Apply(AirportData airport, IReadOnlyList<TaxiSegment> segments, double maxM = 12, double lateralOffsetM = 0, Action<string>? log = null)
    {
        if (segments.Count == 0) return (airport, 0);
        var centred = 0;
        var bars = airport.Stopbars.Select(b =>
        {
            if (b.Lights.Count == 0) return b;
            var lat0 = b.Lights.Average(l => l.Lat);
            var lon0 = b.Lights.Average(l => l.Lon);
            var cos = Math.Cos(lat0 * Math.PI / 180);
            var h = b.Heading * Math.PI / 180;
            double hx = Math.Sin(h), hy = Math.Cos(h);
            double nx = HoldSnap.OffsetM * hx, ny = HoldSnap.OffsetM * hy;       // hold node, metres east/north of the lamp centre
            (double Dist, double Px, double Py, double Dx, double Dy, double Width)? best = null;
            foreach (var s in segments)
            {
                double ax = (s.Lon1 - lon0) * M * cos, ay = (s.Lat1 - lat0) * M;
                double dx = (s.Lon2 - lon0) * M * cos - ax, dy = (s.Lat2 - lat0) * M - ay;
                var len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1) continue;
                dx /= len; dy /= len;
                if (Math.Abs(dx * hx + dy * hy) < MinCos) continue;
                var t = Math.Clamp((nx - ax) * dx + (ny - ay) * dy, 0, len);
                double px = ax + dx * t, py = ay + dy * t;
                var d = Math.Sqrt((nx - px) * (nx - px) + (ny - py) * (ny - py));
                if (d <= maxM && (best is null || d < best.Value.Dist)) best = (d, px, py, dx, dy, s.WidthM);
            }
            if (best is not { } r) return b;
            centred++;
            double ux = r.Dx, uy = r.Dy;
            if (ux * hx + uy * hy < 0) { ux = -ux; uy = -uy; }                  // keep pointing towards the runway
            double sx = -uy, sy = ux;                                          // across the taxiway
            double cx = r.Px - HoldSnap.OffsetM * ux + uy * lateralOffsetM, cy = r.Py - HoldSnap.OffsetM * uy - ux * lateralOffsetM;   // right-hand side = (uy, -ux)
            log?.Invoke($"{b.Id}: path {r.Dist:0.0} m from the hold node, path width {(r.Width > 0 ? $"{r.Width:0}" : "unknown")} m, extra offset {lateralOffsetM:0.0} m.");
            var count = r.Width > 0 && double.IsFinite(r.Width) ? (int)(Math.Clamp(r.Width, 6, 27) / Spacing) : b.Lights.Count - 1;
            var lights = new List<Light>();
            for (var i = -(count / 2); i <= count / 2; i++)
            {
                double x = cx + sx * i * Spacing, y = cy + sy * i * Spacing;
                lights.Add(new Light(lat0 + y / M, lon0 + x / (M * cos)));
            }
            var heading = Math.Round((Math.Atan2(ux, uy) * 180 / Math.PI + 360) % 360, 1);
            return b with { Heading = heading, Lights = lights };
        }).ToList();
        return (airport with { Stopbars = bars }, centred);
    }
}

/// <summary>
/// Assembles hold points and taxiway segments from the raw SimConnect facility messages of one request (AIRPORT reference position,
/// a TAXI_POINT list with fields LATITUDE, LONGITUDE | ORIENTATION, BIAS_X, BIAS_Z, TYPE and a TAXI_PATH list with START, END, WIDTH,
/// TYPE). Hold types are 2..5 (HOLD_SHORT, ILS_HOLD_SHORT and the "no draw" variants); path type 1 is a taxiway.
/// </summary>
public sealed class HoldPointCollector(uint requestId)
{
    const uint IdFacilityData = 28, IdFacilityDataEnd = 29, TypeAirport = 0, TypeTaxiPoint = 14, TypeTaxiPath = 16;
    (double Lat, double Lon)? _ref;
    readonly List<HoldPoint> _points = [];
    readonly List<(double Lat, double Lon)> _all = [];
    readonly List<(int Start, int End, double Width)> _paths = [];
    public bool Done { get; private set; }
    public int TaxiPoints { get; private set; }
    public IReadOnlyList<HoldPoint> Points => _points;
    public int TaxiPaths => _paths.Count;
    readonly SortedDictionary<int, int> _pathTypes = [];
    int Count(int kind) { _pathTypes[kind] = _pathTypes.GetValueOrDefault(kind) + 1; return kind; }
    /// <summary>Diagnostics: how many TAXI_PATH entries of each type value arrived, e.g. "1:9, 4:310".</summary>
    public string PathTypeSummary => string.Join(", ", _pathTypes.Select(p => $"{p.Key}:{p.Value}"));
    public IReadOnlyList<TaxiSegment> Segments => _paths
        .Where(p => p.Start >= 0 && p.End >= 0 && p.Start < _all.Count && p.End < _all.Count && p.Start != p.End)
        .Select(p => new TaxiSegment(_all[p.Start].Lat, _all[p.Start].Lon, _all[p.End].Lat, _all[p.End].Lon, p.Width)).ToList();

    public void Feed(ReadOnlySpan<byte> m)
    {
        if (m.Length < 16) return;
        var id = BinaryPrimitives.ReadUInt32LittleEndian(m[8..]);
        if (BinaryPrimitives.ReadUInt32LittleEndian(m[12..]) != requestId) return;
        if (id == IdFacilityDataEnd) { Done = true; return; }
        if (id != IdFacilityData || m.Length < 48) return;
        var type = BinaryPrimitives.ReadUInt32LittleEndian(m[24..]);
        if (type == TypeAirport && m.Length >= 56)
            _ref = (BinaryPrimitives.ReadDoubleLittleEndian(m[40..]), BinaryPrimitives.ReadDoubleLittleEndian(m[48..]));
        else if (type == TypeTaxiPoint && _ref is { } r && m.Length >= 53)
        {
            TaxiPoints++;
            var orient = BinaryPrimitives.ReadSingleLittleEndian(m[40..]);
            var bx = BinaryPrimitives.ReadSingleLittleEndian(m[44..]);
            var bz = BinaryPrimitives.ReadSingleLittleEndian(m[48..]);
            int kind = m[52];
            var lat = r.Lat + bz / 111_320.0;
            var lon = r.Lon + bx / (111_320.0 * Math.Cos(lat * Math.PI / 180));
            _all.Add((lat, lon));                                        // index in this list = the taxi point index used by TAXI_PATH
            if (kind is >= 2 and <= 5) _points.Add(new HoldPoint(lat, lon, orient, kind));
        }
        else if (type == TypeTaxiPath && m.Length >= 53 && Count(m[52]) is 1 or 4)   // path types seen at EDDM: 1 taxi (9), 2 runway, 3 parking, 4 path (1521, the taxiway network)
        {
            var width = BinaryPrimitives.ReadSingleLittleEndian(m[48..]);
            _paths.Add((BinaryPrimitives.ReadInt32LittleEndian(m[40..]), BinaryPrimitives.ReadInt32LittleEndian(m[44..]), double.IsFinite(width) && width is > 0 and < 100 ? width : 0));
        }
    }
}
