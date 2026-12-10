using System.Buffers.Binary;
using Stopbars.Pilot.Core;
using Xunit;

namespace Stopbars.Pilot.Tests;

public class HoldPointTests
{
    // one bar heading north (towards the runway), lamp centre at 50.0/8.0; the OSM hold node is 3 m north of it
    static AirportData Airport() => new("TEST", 1,
        [new StopbarGeometry("A1", "07", 0, [new Light(50.0, 7.9999), new Light(50.0, 8.0), new Light(50.0, 8.0001)])]);

    [Fact]
    public void Bar_moves_onto_nearby_scenery_hold_point()
    {
        var hold = new HoldPoint(50.0 + 13.0 / 111_320, 8.0, 0, 2);   // 10 m further north than the OSM node
        var (data, n) = HoldSnap.Apply(Airport(), [hold]);
        Assert.Equal(1, n);
        var c = data.Stopbars[0].Lights.Average(l => l.Lat);
        Assert.Equal(50.0 + 10.0 / 111_320, c, 7);                     // centre = hold point minus the 3 m offset
        Assert.Equal(3, data.Stopbars[0].Lights.Count);
    }

    [Fact]
    public void Far_or_missing_hold_points_keep_the_stored_position()
    {
        var far = new HoldPoint(50.01, 8.0, 0, 2);
        Assert.Equal(0, HoldSnap.Apply(Airport(), [far]).Snapped);
        Assert.Equal(0, HoldSnap.Apply(Airport(), []).Snapped);
    }

    const double M = 111_320.0;
    static double LonOffset(double metres) => metres / (M * Math.Cos(50.0 * Math.PI / 180));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Bar_is_centred_on_the_scenery_centreline(bool reversed)
    {
        // centreline runs north-south 5 m east of the stored lamp centre; the taxiway is 18 m wide
        var lon = 8.0 + LonOffset(5);
        TaxiSegment[] seg = reversed ? [new(50.001, lon, 49.999, lon, 18)] : [new(49.999, lon, 50.001, lon, 18)];
        var (data, n) = CentreSnap.Apply(Airport(), seg);
        Assert.Equal(1, n);
        var bar = data.Stopbars[0];
        Assert.Equal(0, bar.Heading);                                   // still points north, towards the runway
        Assert.Equal(7, bar.Lights.Count);                              // 18 m wide: 7 lamps, 3 m apart
        Assert.Equal(lon, bar.Lights.Average(l => l.Lon), 8);
        Assert.Equal(50.0, bar.Lights.Average(l => l.Lat), 7);          // still 3 m before the hold node
        Assert.All(bar.Lights, l => Assert.Equal(50.0, l.Lat, 7));      // the row is exactly across the taxiway
    }

    [Fact]
    public void Centre_snap_ignores_segments_across_the_bar_or_too_far()
    {
        TaxiSegment[] across = [new(50.0, 7.999, 50.0, 8.001, 18)];                                   // east-west: not along the heading
        TaxiSegment[] far = [new(49.999, 8.0 + LonOffset(40), 50.001, 8.0 + LonOffset(40), 18)];       // 40 m away
        Assert.Equal(0, CentreSnap.Apply(Airport(), across).Centred);
        Assert.Equal(0, CentreSnap.Apply(Airport(), far).Centred);
        Assert.Equal(0, CentreSnap.Apply(Airport(), []).Centred);
    }

    [Theory]
    [InlineData(3.0, 3.0)]     // positive = right: looking north that is east
    [InlineData(-2.0, -2.0)]
    public void Lateral_offset_shifts_the_row_to_the_right_when_looking_to_the_runway(double offset, double expectedEastM)
    {
        var lines = new List<string>();
        var (data, n) = CentreSnap.Apply(Airport(), [new(49.999, 8.0, 50.001, 8.0, 18)], lateralOffsetM: offset, log: lines.Add);
        Assert.Equal(1, n);
        Assert.Equal(8.0 + LonOffset(expectedEastM), data.Stopbars[0].Lights.Average(l => l.Lon), 8);
        Assert.Contains("A1:", Assert.Single(lines));
        Assert.Contains("path width 18 m", lines[0]);
    }

    [Fact]
    public void Centre_snap_keeps_the_lamp_count_without_a_width()
    {
        var (data, n) = CentreSnap.Apply(Airport(), [new(49.999, 8.0, 50.001, 8.0, 0)]);
        Assert.Equal(1, n);
        Assert.Equal(3, data.Stopbars[0].Lights.Count);
    }

    static byte[] Msg(uint id, uint req, uint type, byte[] data)
    {
        var b = new byte[40 + data.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), id);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(12), req);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(24), type);
        data.CopyTo(b, 40);
        return b;
    }

    [Fact]
    public void Collector_reads_airport_reference_and_hold_points()
    {
        var col = new HoldPointCollector(7);
        var apt = new byte[16];
        BinaryPrimitives.WriteDoubleLittleEndian(apt, 50.0);
        BinaryPrimitives.WriteDoubleLittleEndian(apt.AsSpan(8), 8.0);
        col.Feed(Msg(28, 7, 0, apt));
        byte[] Tp(float o, float x, float z, byte kind)
        {
            var d = new byte[16];
            BinaryPrimitives.WriteSingleLittleEndian(d, o);
            BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(4), x);
            BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(8), z);
            d[12] = kind;
            return d;
        }
        col.Feed(Msg(28, 7, 14, Tp(90, 0, 111.32f, 2)));     // hold short, 111.32 m north of the reference
        col.Feed(Msg(28, 7, 14, Tp(0, 5, 5, 1)));            // normal taxi point: ignored
        col.Feed(Msg(28, 99, 14, Tp(0, 5, 5, 2)));           // other request: ignored
        Assert.False(col.Done);
        col.Feed(Msg(29, 7, 0, []));
        Assert.True(col.Done);
        Assert.Equal(2, col.TaxiPoints);
        var p = Assert.Single(col.Points);
        Assert.Equal(50.001, p.Lat, 6);
        Assert.Equal(8.0, p.Lon, 6);
    }

    [Fact]
    public void Collector_reads_taxiway_paths_between_taxi_points()
    {
        var col = new HoldPointCollector(7);
        var apt = new byte[16];
        BinaryPrimitives.WriteDoubleLittleEndian(apt, 50.0);
        BinaryPrimitives.WriteDoubleLittleEndian(apt.AsSpan(8), 8.0);
        col.Feed(Msg(28, 7, 0, apt));
        byte[] Tp(float z)
        {
            var d = new byte[16];
            BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(8), z);
            d[12] = 1;
            return d;
        }
        byte[] Path(int start, int end, float width, byte kind)
        {
            var d = new byte[16];
            BinaryPrimitives.WriteInt32LittleEndian(d, start);
            BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(4), end);
            BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(8), width);
            d[12] = kind;
            return d;
        }
        col.Feed(Msg(28, 7, 14, Tp(0)));
        col.Feed(Msg(28, 7, 14, Tp(111.32f)));
        col.Feed(Msg(28, 7, 16, Path(0, 1, 18, 1)));       // taxiway
        col.Feed(Msg(28, 7, 16, Path(0, 1, 40, 2)));       // runway path: ignored
        col.Feed(Msg(28, 7, 16, Path(0, 1, 40, 3)));       // parking path: ignored
        col.Feed(Msg(28, 7, 16, Path(0, 9, 18, 1)));       // index out of range: dropped
        Assert.Equal("1:2, 2:1, 3:1", col.PathTypeSummary);
        var s = Assert.Single(col.Segments);
        Assert.Equal(50.0, s.Lat1, 6);
        Assert.Equal(50.001, s.Lat2, 6);
        Assert.Equal(18, s.WidthM);
    }
}
