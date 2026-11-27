using Microsoft.AspNetCore.Builder;
using Stopbars.Protocol;

namespace Stopbars.Server.Tests;

/// <summary>APP/CTR may control an airport only while IVAO shows them online and no more local position (TWR/GND, for CTR also APP) is online.</summary>
public class HandoverTests : IAsyncLifetime
{
    WebApplication _app = null!;
    string _url = null!;
    HashSet<string>? _online = [];

    public async Task InitializeAsync()
    {
        var airports = new Dictionary<string, string[]> { ["EDDM"] = ["A", "B"] };
        _app = ServerApp.Build(new ServerOptions("t", TimeSpan.FromSeconds(5), airports) { OnlineAtc = () => _online }, "http://127.0.0.1:0");
        await _app.StartAsync();
        _url = _app.Urls.First();
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    async Task<bool> Login(string callsign, string token = "")
    {
        await using var c = await TestClient.Connect(_url);
        await c.Send(new Auth(token, callsign) { Airport = "EDDM" });
        var first = await c.TryNext(1500);
        return first is not ErrorMessage;
    }

    [Fact] public async Task TestToken_SkipsTheIvaoList() { _online = null; Assert.True(await Login("EDDM_TWR", "t")); }

    [Fact] public async Task Tower_DeniedWhenIvaoListUnknown() { _online = null; Assert.False(await Login("EDDM_TWR")); }

    [Fact] public async Task Tower_DeniedWhenNotOnline() { _online = []; Assert.False(await Login("EDDM_TWR")); }

    [Fact] public async Task Tower_AllowedWhenOnline() { _online = ["EDDM_TWR"]; Assert.True(await Login("EDDM_TWR")); }

    [Fact] public async Task Ground_AllowedWhenOnline() { _online = ["EDDM_GND"]; Assert.True(await Login("EDDM_GND")); }

    [Fact] public async Task Tower_DeniedForOtherAirport() { _online = ["EDDF_TWR"]; Assert.False(await Login("EDDF_TWR")); }

    [Fact] public async Task Approach_DeniedWhenIvaoListUnknown() { _online = null; Assert.False(await Login("EDDM_APP")); }

    [Fact] public async Task Approach_AllowedWithoutTower() { _online = ["EDDM_APP"]; Assert.True(await Login("EDDM_APP")); }

    [Fact] public async Task Approach_DeniedWhenNotOnline() { _online = []; Assert.False(await Login("EDDM_APP")); }

    [Fact] public async Task Approach_DeniedWhenTowerOnline() { _online = ["EDDM_APP", "EDDM_TWR"]; Assert.False(await Login("EDDM_APP")); }

    [Fact] public async Task Centre_AllowedWithoutTowerAndApproach() { _online = ["EDMM_CTR"]; Assert.True(await Login("EDMM_CTR")); }

    [Fact] public async Task Centre_DeniedWhenApproachOnline() { _online = ["EDMM_CTR", "EDDM_APP"]; Assert.False(await Login("EDMM_CTR")); }

    [Fact] public async Task Centre_DeniedForOtherCountry() { _online = ["LOVV_CTR"]; Assert.False(await Login("LOVV_CTR")); }

    [Fact]
    public async Task Tower_TakesOverFromApproach()
    {
        _online = ["EDDM_APP"];
        await using var app = await TestClient.Connect(_url);
        await app.Send(new Auth("", "EDDM_APP") { Airport = "EDDM" });
        await app.Next<Snapshot>();
        await using var twr = await TestClient.Connect(_url);
        _online = ["EDDM_APP", "EDDM_TWR"];
        await twr.Send(new Auth("", "EDDM_TWR") { Airport = "EDDM" });
        ErrorMessage? err = null;
        for (var i = 0; i < 10 && err is null; i++) err = await app.TryNext(1000) as ErrorMessage;   // skips the state broadcasts
        Assert.Equal("handover", err?.Code);
    }
}
