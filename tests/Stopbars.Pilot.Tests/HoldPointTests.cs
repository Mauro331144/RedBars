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
}
