using Stopbars.Aurora;

namespace Stopbars.Aurora.Tests;

public class AuroraClientTests : IDisposable
{
    readonly AuroraMockServer _mock = new AuroraMockServer().Start();
    AuroraClient Client(int ms = 1000) => new("127.0.0.1", _mock.Port, TimeSpan.FromMilliseconds(ms));
    public void Dispose() => _mock.Dispose();

    [Fact]
    public async Task ReadsCallsignAirportsRunways()
    {
        await using var c = Client();
        Assert.Equal("EDDF_TWR", await c.GetCallsignAsync());
        Assert.Equal(["EDDF"], await c.GetControlledAirportsAsync());
        var rwy = Assert.Single(await c.GetRunwayConfigsAsync());
        Assert.Equal("EDDF", rwy.Airport);
        Assert.Equal(["25C", "18"], rwy.Departures);
        Assert.Equal(["25R", "25L"], rwy.Arrivals);
    }

    [Fact]
    public async Task UnknownCommandThrowsAndConnectionStaysUsable()
    {
        await using var c = Client();
        await Assert.ThrowsAsync<AuroraException>(() => c.RequestAsync("FOO"));
        Assert.Equal("EDDF_TWR", await c.GetCallsignAsync());
    }

    [Fact]
    public async Task DollarErrorPacketThrows()
    {
        _mock.Override = _ => "$ERR;bad";
        await using var c = Client();
        await Assert.ThrowsAsync<AuroraException>(() => c.GetCallsignAsync());
    }

    [Fact]
    public async Task DocumentedConnQuirkIsAccepted()
    {
        _mock.Override = _ => "#CTRL;EDDF_GND";
        await using var c = Client();
        Assert.Equal("EDDF_GND", await c.GetCallsignAsync());
    }

    [Fact]
    public async Task GarbageReplyThrows()
    {
        _mock.Override = _ => "hello";
        await using var c = Client();
        await Assert.ThrowsAsync<AuroraException>(() => c.GetCallsignAsync());
    }

    [Fact]
    public async Task ReconnectsAfterConnectionDrop()
    {
        await using var c = Client();
        await c.GetCallsignAsync();
        _mock.DropConnections();
        Assert.Equal("EDDF_TWR", await c.GetCallsignAsync());
    }

    [Fact]
    public async Task SilentAuroraTimesOut()
    {
        _mock.Override = _ => "";
        await using var c = Client(150);
        await Assert.ThrowsAsync<IOException>(() => c.GetCallsignAsync());
    }

    [Fact]
    public async Task UnreachableAuroraThrows()
    {
        var port = _mock.Port;
        _mock.Dispose();
        await using var c = new AuroraClient("127.0.0.1", port, TimeSpan.FromMilliseconds(300));
        await Assert.ThrowsAsync<IOException>(() => c.GetCallsignAsync());
    }

    [Fact]
    public async Task SemicolonInArgumentIsRejected()
    {
        await using var c = Client();
        await Assert.ThrowsAsync<ArgumentException>(() => c.RequestAsync("METAR", ["ED;DF"]));
    }

    [Fact]
    public async Task ParsesTheRealAuroraRunwayReply_WithTwoAirports()
    {
        _mock.Override = _ => "#CTRLRWY;EDDF;25C:18;25R:25L;ETOU;25;25;";    // copied from a real Aurora
        await using var c = Client();
        var r = await c.GetRunwayConfigsAsync();
        Assert.Equal(["EDDF", "ETOU"], r.Select(x => x.Airport));
        Assert.Equal(["25"], r[1].Departures);
        Assert.Equal(["25"], r[1].Arrivals);
    }

    [Fact]
    public async Task ControlledAirportsReply_WithTrailingSemicolon_HasNoEmptyEntry()
    {
        _mock.Override = _ => "#CTRL;EDDF;ETOU;";                             // copied from a real Aurora
        await using var c = Client();
        Assert.Equal(["EDDF", "ETOU"], await c.GetControlledAirportsAsync());
    }
}
