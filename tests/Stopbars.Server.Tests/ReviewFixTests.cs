using System.Text.Json;
using Stopbars.Protocol;

namespace Stopbars.Server.Tests;

/// <summary>Regression tests for problems found in the code review (hostile or broken data must never crash clients or be broadcast).</summary>
public class ReviewFixTests : IAsyncLifetime
{
    Microsoft.AspNetCore.Builder.WebApplication _app = null!;
    string _url = "";

    public async Task InitializeAsync()
    {
        var airports = new Dictionary<string, string[]> { ["EDDM"] = ["A"] };
        _app = ServerApp.Build(new ServerOptions("t", TimeSpan.FromSeconds(5), airports), "http://127.0.0.1:0");
        await _app.StartAsync();
        _url = _app.Urls.First();
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();
    const string Good = """{"icao":"EDDM","stopbars":[{"id":"A","lights":[{"lat":48.35,"lon":11.78}]}]}""";

    [Theory]
    [InlineData(Good, true)]
    [InlineData("""{"icao":"EDDM","stopbars":[]}""", true)]                                                          // an airport without stopbars is valid
    [InlineData("""{"icao":"EDDM","stopbars":[{"id":"A","lights":[]}]}""", false)]                                   // no lights: would crash Average() in the clients
    [InlineData("""{"icao":"EDDM","stopbars":[{"id":"A","lights":[{"lat":1,"lon":1}]},{"id":"A","lights":[{"lat":1,"lon":1}]}]}""", false)]   // duplicate ids
    [InlineData("""{"icao":"EDDM","stopbars":[{"id":"A","lights":[{"lat":99,"lon":1}]}]}""", false)]                // impossible latitude
    [InlineData("""{"icao":"EDDM","stopbars":[{"id":"A","lights":[{"lat":"x","lon":1}]}]}""", false)]               // wrong type
    [InlineData("""{"icao":"EDDF","stopbars":[]}""", false)]                                                         // wrong airport
    [InlineData("""[]""", false)]                                                                                    // wrong shape
    [InlineData("""{"icao":5,"stopbars":[]}""", false)]
    public void AirportFile_Validation(string json, bool valid) =>
        Assert.Equal(valid, AirportSync.Validate(Parse(json), "EDDM") is null);

    [Fact]
    public async Task UndefinedStopbarState_IsRejected_AndNeverBroadcast()
    {
        await using var ctrl = await TestClient.Connect(_url);
        await ctrl.Send(new Auth("t", "EDDM_TWR") { Airport = "EDDM" });
        Assert.IsNotType<ErrorMessage>(await ctrl.TryNext(1500));
        await ctrl.Send(new SetStopbar("A", (StopbarState)5) { Airport = "EDDM" });
        ErrorMessage? reply = null;
        for (var i = 0; i < 6 && reply is null; i++)                                  // login also sends snapshot and status messages first
        {
            var m = await ctrl.TryNext(1500);
            Assert.IsNotType<StopbarStateChanged>(m);                                 // an undefined state must never be broadcast
            reply = m as ErrorMessage;
        }
        Assert.Equal("bad_message", reply?.Code);
    }
}
