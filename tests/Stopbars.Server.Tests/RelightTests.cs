using Microsoft.AspNetCore.Builder;
using Stopbars.Protocol;

namespace Stopbars.Server.Tests;

/// <summary>A released stopbar switches itself on again after RelightAfter (like a real stop bar after the aircraft has passed).</summary>
public class RelightTests : IAsyncLifetime
{
    WebApplication _app = null!;
    string _url = null!;

    public async Task InitializeAsync()
    {
        var airports = new Dictionary<string, string[]> { ["EDDF"] = ["A", "B"] };
        _app = ServerApp.Build(new ServerOptions("t", TimeSpan.FromSeconds(5), airports) { RelightAfter = TimeSpan.FromMilliseconds(500) }, "http://127.0.0.1:0");
        await _app.StartAsync();
        _url = _app.Urls.First();
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    async Task<(TestClient pilot, TestClient controller)> Setup()
    {
        var pilot = await TestClient.Connect(_url);
        await pilot.Send(new Subscribe { Airport = "EDDF" });
        await pilot.Next<Snapshot>(); await pilot.Next<ControllerStatus>();
        var ctl = await TestClient.Connect(_url);
        await ctl.Send(new Auth("t", "EDDF_TWR") { Airport = "EDDF" });
        await pilot.Next<ControllerStatus>(); await pilot.Next<StopbarStateChanged>(); await pilot.Next<StopbarStateChanged>();
        return (pilot, ctl);
    }

    [Fact]
    public async Task ReleasedBarRelightsItselfAfterTheTimeout()
    {
        var (pilot, ctl) = await Setup();
        await using var _ = pilot; await using var __ = ctl;
        await ctl.Send(new SetStopbar("A", StopbarState.Off) { Airport = "EDDF" });
        var off = await pilot.Next<StopbarStateChanged>();
        Assert.Equal(StopbarState.Off, off.State);
        Assert.Null(await pilot.TryNext(200));                       // still released after 200 ms
        var on = await pilot.Next<StopbarStateChanged>();            // relit by the server after ~500 ms
        Assert.Equal(("A", StopbarState.On), (on.StopbarId, on.State));
        Assert.True(on.Seq > off.Seq);
    }

    [Fact]
    public async Task ManualRelightCancelsTheTimer_NoSecondMessage()
    {
        var (pilot, ctl) = await Setup();
        await using var _ = pilot; await using var __ = ctl;
        await ctl.Send(new SetStopbar("A", StopbarState.Off) { Airport = "EDDF" });
        await pilot.Next<StopbarStateChanged>();
        await ctl.Send(new SetStopbar("A", StopbarState.On) { Airport = "EDDF" });
        Assert.Equal(StopbarState.On, (await pilot.Next<StopbarStateChanged>()).State);
        Assert.Null(await pilot.TryNext(900));                       // the timer must not fire again
    }
}
