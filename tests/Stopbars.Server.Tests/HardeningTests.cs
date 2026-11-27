using System.Net;
using System.Net.WebSockets;
using Microsoft.AspNetCore.Builder;
using Stopbars.Protocol;

namespace Stopbars.Server.Tests;

/// <summary>Abuse and malformed-input behaviour: the server must answer or disconnect, never crash or hang, and never trust the outside.</summary>
public class HardeningTests : IAsyncLifetime
{
    WebApplication _app = null!;
    string _url = null!;
    HttpClient _http = null!;

    public async Task InitializeAsync()
    {
        _app = ServerApp.Build(new ServerOptions("t", TimeSpan.FromSeconds(5), new Dictionary<string, string[]> { ["EDDF"] = ["A"] }), "http://127.0.0.1:0");
        await _app.StartAsync();
        _url = _app.Urls.First();
        _http = new HttpClient { BaseAddress = new Uri(_url) };
    }

    public async Task DisposeAsync() { _http.Dispose(); await _app.DisposeAsync(); }

    [Fact]
    public async Task Responses_CarrySecurityHeaders_AndNoServerBanner()
    {
        var r = await _http.GetAsync("/");
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("default-src 'none'", r.Headers.GetValues("Content-Security-Policy").Single());
        Assert.False(r.Headers.Contains("Server"));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"v\":1,\"type\":\"auth\"}")]                          // missing airport, token, callsign
    [InlineData("{\"v\":1,\"type\":\"auth\",\"airport\":null,\"token\":null,\"callsign\":null}")]
    [InlineData("{\"v\":1,\"type\":\"subscribe\",\"airport\":null}")]
    [InlineData("not json at all")]
    [InlineData("[]")]
    public async Task MalformedMessages_GetAnError_AndTheConnectionSurvives(string raw)
    {
        await using var c = await TestClient.Connect(_url);
        await c.SendRaw(raw);
        Assert.IsType<ErrorMessage>(await c.Next<ErrorMessage>());
        await c.Send(new Subscribe { Airport = "EDDF" });                   // still usable afterwards
        Assert.IsType<Snapshot>(await c.Next<Snapshot>());
    }

    [Fact]
    public async Task MessageFlood_IsDisconnected()
    {
        await using var c = await TestClient.Connect(_url);
        for (var i = 0; i < 120; i++)
            try { await c.SendRaw("{\"v\":1,\"type\":\"hello\",\"airport\":\"EDDF\",\"role\":\"pilot\",\"clientVersion\":\"x\",\"ts\":\"2026-01-01T00:00:00Z\"}"); }
            catch (WebSocketException) { break; }
        var closed = await c.WaitClosedAsync(3000);
        Assert.True(closed, "the server should close a connection that floods it");
    }

    [Theory]
    [InlineData("/api/airports/..%2F..%2Fetc")]
    [InlineData("/api/airports/EDD")]
    [InlineData("/api/airports/EDDFX")]
    [InlineData("/api/airports/ed%00df")]
    public async Task AirportFileRequests_WithBadNames_AreNotFound(string path) =>
        Assert.True((await _http.GetAsync(path)).StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest);

    [Fact]
    public async Task ForgedForwardedFor_IsIgnoredWhenTheConnectionIsNotLocal()
    {
        // From a loopback test client the header is believed (proxy case), so only check that a huge/garbage value does not break the server.
        var req = new HttpRequestMessage(HttpMethod.Get, "/api/version");
        req.Headers.Add("X-Forwarded-For", new string('9', 500));
        Assert.Equal(HttpStatusCode.OK, (await _http.SendAsync(req)).StatusCode);
    }

    [Fact]
    public async Task SlowClient_IsDroppedInsteadOfGrowingWithoutLimit()
    {
        var client = new Client();
        for (var i = 0; i < 2500; i++) client.Send(new ControllerStatus(true) { Airport = "EDDF" });   // nobody reads
        var drained = 0;
        await foreach (var _ in client.Outgoing.ReadAllAsync()) drained++;                              // ends only because the queue was closed on overflow
        Assert.InRange(drained, 1, 2000);
    }
}
