using System.Text.Json;
using Stopbars.Protocol;

namespace Stopbars.Protocol.Tests;

public class CodecTests
{
    static readonly DateTimeOffset T = new(2026, 11, 8, 18, 0, 0, TimeSpan.Zero);

    public static IEnumerable<object[]> All() => new Message[]
    {
        new Hello(Role.Pilot, "0.1") { Airport = "EDDF", Ts = T },
        new Auth("secret", "EDDF_TWR") { Airport = "EDDF", Ts = T },
        new Subscribe { Airport = "EDDF", Ts = T },
        new Snapshot(1, 7, [new("S1", StopbarState.On)]) { Airport = "EDDF", Ts = T },
        new SetStopbar("S1", StopbarState.Off) { Airport = "EDDF", Ts = T },
        new StopbarStateChanged("S1", StopbarState.Off, 8) { Airport = "EDDF", Ts = T },
        new ControllerStatus(true) { Airport = "EDDF", Ts = T },
        new ErrorMessage("forbidden", "no") { Airport = "EDDF", Ts = T },
    }.Select(m => new object[] { m });

    [Theory, MemberData(nameof(All))]
    public void RoundTrips(Message m)
    {
        var back = Codec.Deserialize(Codec.Serialize(m));
        Assert.Equal(m.GetType(), back.GetType());
        Assert.Equal(Codec.Serialize(m), Codec.Serialize(back));
    }

    [Fact]
    public void MatchesDocumentedWireFormat()
    {
        const string json = """{"v":1,"type":"set_stopbar","airport":"EDDF","stopbarId":"X","state":"off","ts":"2026-11-08T18:00:00Z"}""";
        var m = Assert.IsType<SetStopbar>(Codec.Deserialize(json));
        Assert.Equal(("X", StopbarState.Off, T), (m.StopbarId, m.State, m.Ts));
    }

    [Fact]
    public void IgnoresUnknownFields() =>
        Assert.IsType<ControllerStatus>(Codec.Deserialize("""{"v":2,"type":"controller_status","airport":"EDDF","online":false,"extra":1,"ts":"2026-11-08T18:00:00Z"}"""));

    [Fact]
    public void UnknownTypeThrows() =>
        Assert.ThrowsAny<JsonException>(() => Codec.Deserialize("""{"v":1,"type":"nope","airport":"EDDF"}"""));
}
