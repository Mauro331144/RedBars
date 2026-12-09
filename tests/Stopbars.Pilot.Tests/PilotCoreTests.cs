using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Stopbars.Pilot.Core;
using Stopbars.Protocol;
using Stopbars.Server;

namespace Stopbars.Pilot.Tests;

sealed class FakeSim : ISimulator
{
    public volatile Position? Pos;
    public readonly ConcurrentDictionary<string, bool> Lights = new();
    public Task<Position?> GetPositionAsync(CancellationToken ct) => Task.FromResult(Pos);
    public Task ShowAsync(StopbarGeometry bar, bool lit, CancellationToken ct) { Lights[bar.Id] = lit; return Task.CompletedTask; }
    public Task HideAsync(StopbarGeometry bar, CancellationToken ct) { Lights.TryRemove(bar.Id, out _); return Task.CompletedTask; }
    public Task RemoveAllAsync(CancellationToken ct) { Lights.Clear(); return Task.CompletedTask; }
}

public class PilotCoreTests : IAsyncLifetime
{
    const string Token = "t";
    static readonly Position AtEddf = new(50.0366, 8.5554, true);
    readonly FakeSim _sim = new() { Pos = AtEddf };
    readonly CancellationTokenSource _cts = new();
    readonly AirportData _data = new("EDDF", 1, [new("A", "07C/25C", 9, [new(50.0366, 8.5554), new(50.0367, 8.5555)])]);
    WebApplication _app = null!;
    Uri _uri = null!;
    Task _run = null!;

    public async Task InitializeAsync()
    {
        _app = ServerApp.Build(new ServerOptions(Token, TimeSpan.FromMilliseconds(200),
            new Dictionary<string, string[]> { ["EDDF"] = ["A"] }), "http://127.0.0.1:0");
        await _app.StartAsync();
        _uri = new Uri(_app.Urls.First().Replace("http", "ws") + "/ws");
        var core = new PilotCore(_sim, _uri, new Dictionary<string, AirportData> { ["EDDF"] = _data }, TimeSpan.FromMilliseconds(100), log: _ => { });
        _run = core.RunAsync(_cts.Token);
    }

    public async Task DisposeAsync()
    {
        _cts.Cancel();
        await _run;
        await _app.DisposeAsync();
    }

    static async Task WaitFor(Func<bool> cond, string what)
    {
        for (var i = 0; i < 60 && !cond(); i++) await Task.Delay(50);
        Assert.True(cond(), $"timed out waiting for: {what}");
    }

    async Task<ClientWebSocket> Controller()
    {
        var ws = new ClientWebSocket();
        await ws.ConnectAsync(_uri, CancellationToken.None);
        await Send(ws, new Auth(Token, "EDDF_TWR") { Airport = "EDDF" });
        return ws;
    }

    static Task Send(ClientWebSocket ws, Message m) =>
        ws.SendAsync(Encoding.UTF8.GetBytes(Codec.Serialize(m)), WebSocketMessageType.Text, true, CancellationToken.None);

    [Fact]
    public async Task LightsFollowControllerAndAreDarkWithoutOne()
    {
        await WaitFor(() => _sim.Lights.TryGetValue("A", out var lit) && !lit, "dark lights without controller");

        using var ctl = await Controller();
        await WaitFor(() => _sim.Lights["A"], "red after controller login");

        await Send(ctl, new SetStopbar("A", StopbarState.Off) { Airport = "EDDF" });
        await WaitFor(() => !_sim.Lights["A"], "off after release");

        await Send(ctl, new SetStopbar("A", StopbarState.On) { Airport = "EDDF" });
        await WaitFor(() => _sim.Lights["A"], "on again");
    }

    [Fact]
    public async Task NoSubscription_WhenAirborneOrFarAway()
    {
        _sim.Pos = AtEddf with { OnGround = false };
        await Task.Delay(400);
        Assert.Empty(_sim.Lights);
        _sim.Pos = new Position(48.35, 11.78, true); // Munich
        await Task.Delay(400);
        Assert.Empty(_sim.Lights);
        _sim.Pos = null;                              // simulator not running
        await Task.Delay(300);
        Assert.Empty(_sim.Lights);
    }

    [Fact]
    public async Task LeavingTheAirport_RemovesLights()
    {
        await WaitFor(() => !_sim.Lights.IsEmpty, "lights present");
        _sim.Pos = AtEddf with { OnGround = false };
        await WaitFor(() => _sim.Lights.IsEmpty, "lights removed after takeoff");
    }

    [Fact]
    public async Task ServerLoss_RemovesLights_AndSimStaysUsable()
    {
        await WaitFor(() => !_sim.Lights.IsEmpty, "lights present");
        await _app.StopAsync();
        await WaitFor(() => _sim.Lights.IsEmpty, "lights removed after server loss");
        Assert.NotNull(await _sim.GetPositionAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AirportWithoutStopbars_DoesNotStopTheLoop()
    {
        // Regression: "Sequence contains no elements" killed the pilot as soon as the simulator was connected (EDDH, EDDL ... have no stopbars).
        var logs = new ConcurrentQueue<string>();
        var airports = new Dictionary<string, AirportData> { ["EDDH"] = new("EDDH", 1, []), ["EDDF"] = _data };
        var core = new PilotCore(_sim, _uri, airports, TimeSpan.FromMilliseconds(100), log: logs.Enqueue);
        using var cts = new CancellationTokenSource();
        var run = core.RunAsync(cts.Token);
        await WaitFor(() => core.Airport == "EDDF", "EDDF found although EDDH has no stopbars");
        Assert.DoesNotContain(logs, l => l.Contains("no elements"));
        cts.Cancel(); await run;
    }

    [Fact]
    public async Task DebugMode_TogglesLightsWithoutServer()
    {
        var sim = new FakeSim();
        using var cts = new CancellationTokenSource();
        var t = PilotCore.DebugLoopAsync(sim, _data, TimeSpan.FromMilliseconds(100), _ => { }, cts.Token);
        await WaitFor(() => sim.Lights.GetValueOrDefault("A"), "on");
        await WaitFor(() => sim.Lights.TryGetValue("A", out var l) && !l, "off");
        cts.Cancel(); await t;
        Assert.Empty(sim.Lights);
    }

    [Fact]
    public void DistanceIsSane() =>
        Assert.InRange(Geo.DistanceNm(50.0, 8.0, 51.0, 8.0), 59.9, 60.2); // 1° latitude ≈ 60 NM

    [Fact]
    public async Task OnlyStopbarsNearTheAircraftAreShown()
    {
        // second server + data with a bar about 2.2 km north of the aircraft
        var airports = new Dictionary<string, string[]> { ["EDDF"] = ["A", "FAR"] };
        await using var app = ServerApp.Build(new ServerOptions("t", TimeSpan.FromMilliseconds(200), airports), "http://127.0.0.1:0");
        await app.StartAsync();
        var uri = new Uri(app.Urls.First().Replace("http", "ws") + "/ws");
        var data = new AirportData("EDDF", 1, [
            new("A", "07C/25C", 9, [new(50.0366, 8.5554), new(50.0367, 8.5555)]),
            new("FAR", "07C/25C", 9, [new(50.0566, 8.5554), new(50.0567, 8.5555)])]);
        var sim = new FakeSim { Pos = AtEddf };
        using var cts = new CancellationTokenSource();
        var run = new PilotCore(sim, uri, new Dictionary<string, AirportData> { ["EDDF"] = data }, TimeSpan.FromMilliseconds(100), log: _ => { }).RunAsync(cts.Token);

        await WaitFor(() => sim.Lights.ContainsKey("A"), "near bar shown");
        await Task.Delay(300);
        Assert.False(sim.Lights.ContainsKey("FAR"));                 // 2.2 km away: not created

        sim.Pos = new Position(50.0566, 8.5554, true);                // taxi north
        await WaitFor(() => sim.Lights.ContainsKey("FAR") && !sim.Lights.ContainsKey("A"), "far bar shown, old one removed");
        cts.Cancel();
        await run;
    }
}
