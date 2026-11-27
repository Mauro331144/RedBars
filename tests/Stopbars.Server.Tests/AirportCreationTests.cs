using System.Net;
using Microsoft.AspNetCore.Builder;
using Stopbars.Protocol;

namespace Stopbars.Server.Tests;

/// <summary>A controller can have the server build a missing airport once; afterwards everybody just gets the stored file.</summary>
public class AirportCreationTests : IAsyncLifetime
{
    const string Json = """{"icao":"LOWW","dataVersion":1,"layout":{"runways":[],"taxiways":[]},"stopbars":[{"id":"A1","runway":"11","type":"runway","heading":90,"lights":[{"lat":48.1,"lon":16.5}]}]}""";
    readonly string _dir = Path.Combine(Path.GetTempPath(), "sb-gen-" + Guid.NewGuid().ToString("N"));
    WebApplication _app = null!;
    HttpClient _http = null!;
    int _created;
    HashSet<string>? _online = [];

    public async Task InitializeAsync()
    {
        var airports = new Dictionary<string, string[]> { ["EDDF"] = ["A"] };
        _app = ServerApp.Build(new ServerOptions("t", TimeSpan.FromSeconds(5), airports)
        {
            GeneratedDir = _dir, OnlineAtc = () => _online,
            CreateAirport = (icao, _) => { _created++; return Task.FromResult(icao == "LOWW" ? new OsmImporter.Result(Json, 1, 0) : new OsmImporter.Result("{}", 0, 3)); },
        }, "http://127.0.0.1:0");
        await _app.StartAsync();
        _http = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
    }

    public async Task DisposeAsync() { await _app.DisposeAsync(); _http.Dispose(); if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    Task<HttpResponseMessage> Post(string icao, string token = "t")
    {
        var req = new HttpRequestMessage(HttpMethod.Post, $"/api/airports/{icao}");
        req.Headers.Add("X-Controller-Token", token);
        return _http.SendAsync(req);
    }

    [Fact] public async Task WrongToken_IsRefused() { Assert.Equal(HttpStatusCode.Unauthorized, (await Post("LOWW", "nope")).StatusCode); Assert.Equal(0, _created); }

    [Fact]
    public async Task OnlineController_CanCreateWithoutToken()
    {
        _online = ["LOWW_TWR"];
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/airports/LOWW");
        req.Headers.Add("X-Callsign", "LOWW_TWR");
        Assert.Equal(HttpStatusCode.Created, (await _http.SendAsync(req)).StatusCode);
        var offline = new HttpRequestMessage(HttpMethod.Post, "/api/airports/LOXX");
        offline.Headers.Add("X-Callsign", "LOXX_TWR");
        Assert.Equal(HttpStatusCode.Unauthorized, (await _http.SendAsync(offline)).StatusCode);
    }

    [Fact] public async Task BadIcao_IsRefused() => Assert.Equal(HttpStatusCode.BadRequest, (await Post("LO1W")).StatusCode);

    [Fact]
    public async Task NewAirport_IsCreatedOnce_StoredAndServed()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync("/api/airports/LOWW")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post("LOWW")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post("LOWW")).StatusCode);          // already there: no second import
        Assert.Equal(1, _created);
        Assert.Equal(Json, await _http.GetStringAsync("/api/airports/LOWW"));
        Assert.Contains("LOWW", await _http.GetStringAsync("/api/airports"));

        await using var pilot = await TestClient.Connect(_app.Urls.First());          // the new airport is usable at once
        await pilot.Send(new Subscribe { Airport = "LOWW" });
        Assert.Equal("A1", (await pilot.Next<Snapshot>()).Stopbars.Single().Id);
    }

    [Fact]
    public async Task AirportWithoutHoldingPositions_IsNotStored()
    {
        Assert.Equal((HttpStatusCode)422, (await Post("LOXX")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync("/api/airports/LOXX")).StatusCode);
    }
}
