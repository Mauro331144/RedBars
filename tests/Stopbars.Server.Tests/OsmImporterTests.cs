using System.Net;
using System.Text.Json;

namespace Stopbars.Server.Tests;

/// <summary>The OpenStreetMap importer against canned Overpass answers: geometry, naming and the failure paths (no network involved).</summary>
public class OsmImporterTests
{
    sealed class FakeOverpass(Func<string, (HttpStatusCode, string)> answer) : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            var query = Uri.UnescapeDataString(request.RequestUri!.Query);
            var (code, body) = answer(query);
            return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body) });
        }
    }

    const string Centre = """{"elements":[{"type":"node","id":1,"lat":50.0,"lon":8.0,"tags":{"icao":"EDXX","aeroway":"aerodrome"}}]}""";

    // runway runs east-west at lat 50.0; a taxiway runs north-south and ends at the runway; the holding position sits 67 m north of the runway
    const string Data = """
    {"elements":[
      {"type":"way","id":10,"tags":{"aeroway":"runway","ref":"09/27"},"geometry":[{"lat":50.0,"lon":7.99},{"lat":50.0,"lon":8.01}]},
      {"type":"way","id":11,"tags":{"aeroway":"taxiway","ref":"A","width":"20"},"geometry":[{"lat":50.002,"lon":8.0},{"lat":50.0006,"lon":8.0},{"lat":50.0,"lon":8.0}]},
      {"type":"node","id":12,"lat":50.0006,"lon":8.0,"tags":{"aeroway":"holding_position","holding_position:type":"runway","ref":"A1"}}
    ]}
    """;

    static HttpClient Client(Func<string, (HttpStatusCode, string)> answer, out FakeOverpass handler) => new(handler = new FakeOverpass(answer));
    static (HttpStatusCode, string) Normal(string q) => (HttpStatusCode.OK, q.Contains("aerodrome") ? Centre : Data);

    [Fact]
    public async Task HoldingPosition_BecomesAStopbarAcrossTheTaxiway_FacingTheRunway()
    {
        using var http = Client(Normal, out _);
        var r = await OsmImporter.ImportAsync("EDXX", http, CancellationToken.None, TimeSpan.Zero);
        Assert.Equal(1, r.Stopbars);
        using var doc = JsonDocument.Parse(r.Json);
        var bar = doc.RootElement.GetProperty("stopbars")[0];
        Assert.Equal("A1", bar.GetProperty("id").GetString());
        Assert.Equal("09/27", bar.GetProperty("runway").GetString());
        Assert.InRange(bar.GetProperty("heading").GetDouble(), 179, 181);                 // taxiway direction pointing south, towards the runway
        var lights = bar.GetProperty("lights");
        Assert.Equal(7, lights.GetArrayLength());                                         // 20 m wide: 3 m spacing, centred
        Assert.All(lights.EnumerateArray(), l => Assert.True(l.GetProperty("lat").GetDouble() > 50.0006));   // 3 m before the holding position (north of it)
        Assert.Equal(1, doc.RootElement.GetProperty("layout").GetProperty("runways").GetArrayLength());
        Assert.Equal(1, doc.RootElement.GetProperty("layout").GetProperty("taxiways").GetArrayLength());
        Assert.Equal("EDXX", doc.RootElement.GetProperty("icao").GetString());
    }

    [Fact]
    public async Task AbsurdTaxiwayWidth_IsCappedAt27Metres()
    {
        using var http = Client(q => (HttpStatusCode.OK, q.Contains("aerodrome") ? Centre : Data.Replace("\"width\":\"20\"", "\"width\":\"60\"")), out _);
        var r = await OsmImporter.ImportAsync("EDXX", http, CancellationToken.None, TimeSpan.Zero);
        using var doc = JsonDocument.Parse(r.Json);
        Assert.Equal(9, doc.RootElement.GetProperty("stopbars")[0].GetProperty("lights").GetArrayLength());   // 27 m / 3 m = 9 lamps
    }

    [Theory]
    [InlineData("-6")] [InlineData("0")] [InlineData("NaN")] [InlineData("abc")] [InlineData("1")]
    public async Task NonsenseTaxiwayWidth_StillGivesAtLeastThreeLights(string width)
    {
        using var http = Client(q => (HttpStatusCode.OK, q.Contains("aerodrome") ? Centre : Data.Replace("\"width\":\"20\"", $"\"width\":\"{width}\"")), out _);
        var r = await OsmImporter.ImportAsync("EDXX", http, CancellationToken.None, TimeSpan.Zero);
        using var doc = JsonDocument.Parse(r.Json);
        Assert.True(doc.RootElement.GetProperty("stopbars")[0].GetProperty("lights").GetArrayLength() >= 3);   // a bar without lamps would crash the clients
    }

    [Fact]
    public async Task AirportWithoutHoldingPositions_GivesZeroStopbars()
    {
        using var http = Client(q => (HttpStatusCode.OK, q.Contains("aerodrome") ? Centre : """{"elements":[]}"""), out _);
        Assert.Equal(0, (await OsmImporter.ImportAsync("EDXX", http, CancellationToken.None, TimeSpan.Zero)).Stopbars);
    }

    [Fact]
    public async Task UnknownAerodrome_IsReportedClearly()
    {
        using var http = Client(q => (HttpStatusCode.OK, """{"elements":[]}"""), out _);
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => OsmImporter.ImportAsync("ZZZZ", http, CancellationToken.None, TimeSpan.Zero));
        Assert.Contains("ZZZZ", e.Message);
    }

    [Theory] [InlineData("EDD")] [InlineData("edxx")] [InlineData("ED\"X")] [InlineData("EDXX; out")] [InlineData("")]
    public async Task InvalidIcao_NeverReachesTheQuery(string icao)
    {
        using var http = Client(Normal, out var fake);
        await Assert.ThrowsAsync<ArgumentException>(() => OsmImporter.ImportAsync(icao, http, CancellationToken.None, TimeSpan.Zero));
        Assert.Equal(0, fake.Calls);                                                      // no request was made: nothing can be injected into the Overpass query
    }

    [Fact]
    public async Task BusyOverpass_IsRetriedThenReportedAsUnavailable()
    {
        using var http = Client(_ => (HttpStatusCode.BadGateway, "busy"), out var fake);
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => OsmImporter.ImportAsync("EDXX", http, CancellationToken.None, TimeSpan.Zero));
        Assert.Contains("not reachable", e.Message);
        Assert.True(fake.Calls >= 6, "every endpoint is tried several times");
    }

    [Fact]
    public async Task OnlyTheFirstEndpointsFailure_FallsBackToAnotherServer()
    {
        var first = true;
        using var http = Client(q => { if (first) { first = false; return (HttpStatusCode.GatewayTimeout, ""); } return Normal(q); }, out _);
        Assert.Equal(1, (await OsmImporter.ImportAsync("EDXX", http, CancellationToken.None, TimeSpan.Zero)).Stopbars);
    }
}
