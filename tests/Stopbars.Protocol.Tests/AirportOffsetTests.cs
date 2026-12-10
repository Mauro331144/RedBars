using System.Text.Json.Nodes;

namespace Stopbars.Protocol.Tests;

public class AirportOffsetTests
{
    [Fact]
    public void Munich_has_a_built_in_offset_and_other_airports_none()
    {
        var s = new AppSettings();
        Assert.Equal(3.0, s.OffsetFor("EDDM"));
        Assert.Equal(3.0, s.OffsetFor("eddm"));
        Assert.Equal(0.0, s.OffsetFor("EDDF"));
    }

    [Fact]
    public void Saved_offset_wins_over_the_built_in_one_and_keeps_the_other_keys()
    {
        var file = Path.Combine(Path.GetTempPath(), $"stopbars-{Guid.NewGuid():N}.json");
        File.WriteAllText(file, """{ "server": "wss://x/ws", "auroraPort": 1131 }""");
        try
        {
            var s = new AppSettings();
            s.SaveOffset("EDDM", 2.84, file);
            s.SaveOffset("eddf", -0.3, file);
            Assert.Equal(2.8, s.OffsetFor("EDDM"));
            Assert.Equal(-0.3, s.OffsetFor("EDDF"));
            var json = JsonNode.Parse(File.ReadAllText(file))!;
            Assert.Equal("wss://x/ws", (string?)json["server"]);
            Assert.Equal(1131, (int?)json["auroraPort"]);
            Assert.Equal(2.8, (double?)json["airportOffsetsM"]!["EDDM"]);
            Assert.Equal(-0.3, (double?)json["airportOffsetsM"]!["EDDF"]);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void Offset_is_limited_to_15_metres()
    {
        var file = Path.Combine(Path.GetTempPath(), $"stopbars-{Guid.NewGuid():N}.json");
        try { var s = new AppSettings(); s.SaveOffset("EDDF", 99, file); Assert.Equal(15.0, s.OffsetFor("EDDF")); }
        finally { File.Delete(file); }
    }
}
