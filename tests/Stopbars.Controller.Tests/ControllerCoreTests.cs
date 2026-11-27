using Microsoft.AspNetCore.Builder;
using Stopbars.Aurora;
using Stopbars.Controller.Core;
using Stopbars.Protocol;
using Stopbars.Server;

namespace Stopbars.Controller.Tests;

public class CallsignRuleTests
{
    [Theory]
    [InlineData("EDDF_TWR", "EDDF", true)]
    [InlineData("eddf_gnd", "EDDF", true)]
    [InlineData("EDDF_N_TWR", "EDDF", true)]
    [InlineData("EDDM_TWR", "EDDF", false)]
    [InlineData("EDDF_APP", "EDDF", true)]
    [InlineData("EDMM_CTR", "EDDF", true)]
    [InlineData("LOVV_CTR", "EDDF", false)]
    [InlineData("EDDF_DEL", "EDDF", false)]
    [InlineData("EDDFX_TWR", "EDDF", false)]
    [InlineData(null, "EDDF", false)]
    public void CallsignMustMatchAirportAndPosition(string? callsign, string airport, bool expected) =>
        Assert.Equal(expected, CallsignRule.CanSwitch(callsign, airport, ["EDDF"]));

    [Fact]
    public void AirportMustBeInControlledList() =>
        Assert.False(CallsignRule.CanSwitch("EDDF_TWR", "EDDF", ["EDDM"]));
}

public class ControllerCoreTests : IAsyncLifetime
{
    const string Token = "t";
    readonly AuroraMockServer _aurora = new AuroraMockServer().Start();
    readonly CancellationTokenSource _cts = new();
    WebApplication _app = null!;
    ControllerCore _core = null!;
    Task _run = null!;

    public async Task InitializeAsync()
    {
        _app = ServerApp.Build(new ServerOptions(Token, TimeSpan.FromMilliseconds(200),
            new Dictionary<string, string[]> { ["EDDF"] = ["A", "B"] }), "http://127.0.0.1:0");
        await _app.StartAsync();
        var uri = new Uri(_app.Urls.First().Replace("http", "ws") + "/ws");
        _core = new ControllerCore(new AuroraClient("127.0.0.1", _aurora.Port, TimeSpan.FromSeconds(1)), uri, Token, "EDDF", TimeSpan.FromMilliseconds(100));
    }

    public async Task DisposeAsync()
    {
        _cts.Cancel();
        try { await _run; } catch (OperationCanceledException) { }
        _aurora.Dispose();
        await _app.DisposeAsync();
    }

    static async Task WaitFor(Func<bool> cond, string what)
    {
        for (var i = 0; i < 60 && !cond(); i++) await Task.Delay(50);
        Assert.True(cond(), $"timed out waiting for: {what}");
    }

    void Start() => _run = _core.RunAsync(_cts.Token);

    [Fact]
    public async Task QualifiedController_LogsInAndSwitches()
    {
        Start();
        await WaitFor(() => _core.CanSwitch, "login");
        Assert.Equal("EDDF_TWR", _core.Callsign);
        Assert.True(_core.ControllerOnline);
        Assert.All(_core.Stopbars.Values, s => Assert.Equal(StopbarState.On, s));

        Assert.True(await _core.SetStopbarAsync("A", StopbarState.Off));
        await WaitFor(() => _core.Stopbars["A"] == StopbarState.Off, "server echo");
        Assert.Equal(StopbarState.On, _core.Stopbars["B"]);
    }

    [Fact]
    public async Task WrongAirportCallsign_NeverLogsInOrSwitches()
    {
        _aurora.Callsign = "EDDM_TWR";
        Start();
        await WaitFor(() => _core.AuroraConnected, "aurora");
        await Task.Delay(400);
        Assert.False(_core.Eligible);
        Assert.False(_core.ServerConnected);
        Assert.False(await _core.SetStopbarAsync("A", StopbarState.Off));
    }

    [Fact]
    public async Task AirportNotInControlledList_IsNotEligible()
    {
        _aurora.ControlledAirports = [];
        Start();
        await WaitFor(() => _core.AuroraConnected, "aurora");
        await Task.Delay(400);
        Assert.False(_core.ServerConnected);
    }

    [Fact]
    public async Task CallsignChangeAwayFromEddf_LogsOut()
    {
        Start();
        await WaitFor(() => _core.CanSwitch, "login");
        _aurora.Callsign = "EDDM_TWR";
        await WaitFor(() => !_core.CanSwitch && !_core.ServerConnected, "logout");
    }

    [Fact]
    public async Task AuroraDrop_IsSurvivedAndRecovered()
    {
        Start();
        await WaitFor(() => _core.CanSwitch, "login");
        _aurora.DropConnections();
        await Task.Delay(400);
        await WaitFor(() => _core.AuroraConnected && _core.CanSwitch, "recovery");
    }
}

public class AirportLayoutTests
{
    [Fact]
    public void Eddf_HasMapLayoutAndStopbarsWithRunways()
    {
        var map = AirportLayout.Load("EDDF");
        Assert.True(map.HasLayout);
        Assert.True(map.Runways.Count >= 3);
        Assert.True(map.Taxiways.Count > 100);
        Assert.True(map.Bars.Count > 50);
        Assert.All(map.Bars, b => Assert.InRange(b.Lat, 49.9, 50.2));
        Assert.Equal("07C/25C", AirportLayout.Runways("EDDF")["M24"]);
    }

    [Fact]
    public void UnknownAirport_GivesEmptyMap() => Assert.False(AirportLayout.Load("ZZZZ").HasLayout);
}
