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

/// <summary>
/// Assembles hold points from the raw SimConnect facility messages of one request (AIRPORT reference position plus a
/// TAXI_POINT list, fields in the order LATITUDE, LONGITUDE | ORIENTATION, BIAS_X, BIAS_Z, TYPE). Hold types are 2..5
/// (HOLD_SHORT, ILS_HOLD_SHORT and the "no draw" variants).
/// </summary>
public sealed class HoldPointCollector(uint requestId)
{
    const uint IdFacilityData = 28, IdFacilityDataEnd = 29, TypeAirport = 0, TypeTaxiPoint = 14;
    (double Lat, double Lon)? _ref;
    readonly List<HoldPoint> _points = [];
    public bool Done { get; private set; }
    public int TaxiPoints { get; private set; }
    public IReadOnlyList<HoldPoint> Points => _points;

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
            if (kind is < 2 or > 5) return;
            var lat = r.Lat + bz / 111_320.0;
            _points.Add(new HoldPoint(lat, r.Lon + bx / (111_320.0 * Math.Cos(lat * Math.PI / 180)), orient, kind));
        }
    }
}
