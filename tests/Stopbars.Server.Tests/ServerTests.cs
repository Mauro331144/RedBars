using Microsoft.AspNetCore.Builder;
using System.Net.WebSockets;
using System.Text;
using Stopbars.Protocol;
using Stopbars.Server;

namespace Stopbars.Server.Tests;

sealed class TestClient : IAsyncDisposable
{
    readonly ClientWebSocket _ws = new();
    TestClient() { }

    public static async Task<TestClient> Connect(string url)
    {
        var c = new TestClient();
        await c._ws.ConnectAsync(new Uri(url.Replace("http", "ws") + "/ws"), CancellationToken.None);
        return c;
    }

    public Task Send(Message m) => SendRaw(Codec.Serialize(m));

    public Task SendRaw(string text) =>
        _ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, CancellationToken.None);

    public async Task<T> Next<T>(int ms = 2000) where T : Message
    {
        var m = await TryNext(ms) ?? throw new TimeoutException($"No message, expected {typeof(T).Name}");
        return Assert.IsType<T>(m);
    }

    Task<Message>? _pending; // a cancelled ReceiveAsync would abort the socket, so keep the read running

    public async Task<Message?> TryNext(int ms)
    {
        _pending ??= Read();
        if (await Task.WhenAny(_pending, Task.Delay(ms)) != _pending) return null;
        var m = await _pending;
        _pending = null;
        return m;
    }

    async Task<Message> Read()
    {
        var buf = new byte[16384];
        var r = await _ws.ReceiveAsync(buf, CancellationToken.None);
        return Codec.Deserialize(Encoding.UTF8.GetString(buf, 0, r.Count));
    }

    /// <summary>True once the server has closed or dropped the connection (waits up to ms).</summary>
    public async Task<bool> WaitClosedAsync(int ms)
    {
        using var cts = new CancellationTokenSource(ms);
        var buf = new byte[4096];
        try
        {
            while (_ws.State == WebSocketState.Open)
            {
                var r = await _ws.ReceiveAsync(buf, cts.Token);
                if (r.MessageType == WebSocketMessageType.Close) return true;
            }
            return true;
        }
        catch (WebSocketException) { return true; }
        catch (OperationCanceledException) { return false; }
    }

    public Task Close() => _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
    public ValueTask DisposeAsync() { _ws.Dispose(); return ValueTask.CompletedTask; }
}

public class ServerTests : IAsyncLifetime
{
    const string Token = "test-token";
    WebApplication _app = null!;
    string _url = null!;

    public async Task InitializeAsync()
    {
        var airports = new Dictionary<string, string[]> { ["EDDF"] = ["A", "B"] };
        _app = ServerApp.Build(new ServerOptions(Token, TimeSpan.FromMilliseconds(500), airports), "http://127.0.0.1:0");
        await _app.StartAsync();
        _url = _app.Urls.First();
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    async Task<TestClient> Pilot()
    {
        var p = await TestClient.Connect(_url);
        await p.Send(new Subscribe { Airport = "EDDF" });
        return p;
    }

    async Task<TestClient> Controller(string callsign = "EDDF_TWR", string token = Token)
    {
        var c = await TestClient.Connect(_url);
        await c.Send(new Auth(token, callsign) { Airport = "EDDF" });
        return c;
    }

    [Fact]
    public async Task DistributesStateToController_AndTwoPilots()
    {
        await using var p1 = await Pilot();

        // No controller yet: everything dark.
        Assert.All((await p1.Next<Snapshot>()).Stopbars, s => Assert.Equal(StopbarState.Off, s.State));
        Assert.False((await p1.Next<ControllerStatus>()).Online);

        // Controller logs in: everything red, pilot is told.
        await using var ctl = await Controller();
        Assert.True((await p1.Next<ControllerStatus>()).Online);
        Assert.Equal(StopbarState.On, (await p1.Next<StopbarStateChanged>()).State);
        Assert.Equal(StopbarState.On, (await p1.Next<StopbarStateChanged>()).State);
        Assert.All((await ctl.Next<Snapshot>()).Stopbars, s => Assert.Equal(StopbarState.On, s.State));
        await ctl.Next<ControllerStatus>();

        // Controller releases A.
        await ctl.Send(new SetStopbar("A", StopbarState.Off) { Airport = "EDDF" });
        var changed = await p1.Next<StopbarStateChanged>();
        Assert.Equal(("A", StopbarState.Off), (changed.StopbarId, changed.State));

        // Pilot 2 joins late and sees the current state at once.
        await using var p2 = await Pilot();
        var late = await p2.Next<Snapshot>();
        Assert.Equal(changed.Seq, late.Seq);
        Assert.Equal(StopbarState.Off, late.Stopbars.Single(s => s.Id == "A").State);
        Assert.Equal(StopbarState.On, late.Stopbars.Single(s => s.Id == "B").State);
        Assert.True((await p2.Next<ControllerStatus>()).Online);

        // Both pilots get later changes, with increasing seq.
        await ctl.Send(new SetStopbar("A", StopbarState.On) { Airport = "EDDF" });
        var back = await p2.Next<StopbarStateChanged>();
        Assert.Equal(StopbarState.On, back.State);
        Assert.True(back.Seq > changed.Seq);
        Assert.Equal(back.Seq, (await p1.Next<StopbarStateChanged>()).Seq);
    }

    [Theory]
    [InlineData("EDDM_TWR", Token)]   // wrong airport
    [InlineData("EDDF_DEL", Token)]   // not an ATC position that may switch
    [InlineData("EDDF_TWR", "wrong")] // wrong token
    public async Task RejectsBadControllerLogin_AndStaysDark(string callsign, string token)
    {
        await using var bad = await Controller(callsign, token);
        Assert.Equal("unauthorized", (await bad.Next<ErrorMessage>()).Code);

        await bad.Send(new SetStopbar("A", StopbarState.Off) { Airport = "EDDF" });
        Assert.Equal("unauthorized", (await bad.Next<ErrorMessage>()).Code);

        await using var p = await Pilot();
        Assert.All((await p.Next<Snapshot>()).Stopbars, s => Assert.Equal(StopbarState.Off, s.State));
        Assert.False((await p.Next<ControllerStatus>()).Online);
    }

    [Fact]
    public async Task PilotCannotSwitch_AndUnknownAirportIsReported()
    {
        await using var p = await Pilot();
        await p.Next<Snapshot>(); await p.Next<ControllerStatus>();
        await p.Send(new SetStopbar("A", StopbarState.Off) { Airport = "EDDF" });
        Assert.Equal("unauthorized", (await p.Next<ErrorMessage>()).Code);
        await p.Send(new Subscribe { Airport = "XXXX" });
        Assert.Equal("unknown_airport", (await p.Next<ErrorMessage>()).Code);
    }

    [Fact]
    public async Task ControllerDisconnect_DarkensAfterGracePeriodOnly()
    {
        await using var p = await Pilot();
        await p.Next<Snapshot>(); await p.Next<ControllerStatus>();

        var ctl = await Controller();
        await ctl.Next<Snapshot>(); await ctl.Next<ControllerStatus>();
        await p.Next<ControllerStatus>(); await p.Next<StopbarStateChanged>(); await p.Next<StopbarStateChanged>();
        await ctl.Send(new SetStopbar("A", StopbarState.Off) { Airport = "EDDF" });
        await p.Next<StopbarStateChanged>();

        await ctl.Close(); await ctl.DisposeAsync();
        Assert.Null(await p.TryNext(150)); // still within grace period

        Assert.False((await p.Next<ControllerStatus>()).Online);
        var dark = await p.Next<StopbarStateChanged>();   // only B was still lit
        Assert.Equal(("B", StopbarState.Off), (dark.StopbarId, dark.State));
    }

    [Fact]
    public async Task ControllerReturningWithinGrace_CancelsDarkening()
    {
        var ctl = await Controller();
        await ctl.Next<Snapshot>();
        await ctl.Close(); await ctl.DisposeAsync();
        await using var again = await Controller();
        await again.Next<Snapshot>();
        await Task.Delay(800); // longer than the grace period
        await using var p = await Pilot();
        Assert.All((await p.Next<Snapshot>()).Stopbars, s => Assert.Equal(StopbarState.On, s.State));
        Assert.True((await p.Next<ControllerStatus>()).Online);
    }

    [Fact]
    public async Task MalformedJsonGetsErrorAndConnectionSurvives()
    {
        await using var p = await TestClient.Connect(_url);
        await p.SendRaw("{nope");
        Assert.Equal("bad_message", (await p.Next<ErrorMessage>()).Code);
        await p.Send(new Subscribe { Airport = "EDDF" });
        await p.Next<Snapshot>();
    }
}
