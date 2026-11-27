using System.Text.Json;
using Stopbars.Server;

namespace Stopbars.Server.Tests;

public class AirportDataTests
{
    static string DataDir()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(d.FullName, "data", "airports"))) d = d.Parent!;
        return Path.Combine(d.FullName, "data", "airports");
    }

    [Fact]
    public void Eddf_LoadsManyStopbars_WithUniqueIds()
    {
        var ids = ServerApp.LoadAirports(DataDir())["EDDF"];
        Assert.Contains("M24", ids);
        Assert.True(ids.Length > 50);
        Assert.Equal(ids.Length, ids.Distinct().Count());
    }

    [Fact]
    public void EveryAirportFile_IsPlausible()
    {
        foreach (var file in Directory.GetFiles(DataDir(), "*.json").Where(f => !Path.GetFileName(f).StartsWith('_')))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var root = doc.RootElement;
            Assert.Equal(Path.GetFileNameWithoutExtension(file), root.GetProperty("icao").GetString());
            foreach (var sb in root.GetProperty("stopbars").EnumerateArray())
            {
                Assert.False(string.IsNullOrEmpty(sb.GetProperty("runway").GetString()));
                var h = sb.GetProperty("heading").GetDouble();
                Assert.InRange(h, 0, 360);
                var l = sb.GetProperty("lights").EnumerateArray().Select(x => (lat: x.GetProperty("lat").GetDouble(), lon: x.GetProperty("lon").GetDouble())).ToList();
                Assert.True(l.Count >= 2);
                // all lights within 30 m of each other (same stopbar), and not at 0,0
                var k = 111320 * Math.Cos(l[0].lat * Math.PI / 180);
                Assert.All(l, p => Assert.True(Math.Abs(p.lat) > 1 && double.Hypot((p.lat - l[0].lat) * 110540, (p.lon - l[0].lon) * k) < 30));
            }
        }
    }
}
