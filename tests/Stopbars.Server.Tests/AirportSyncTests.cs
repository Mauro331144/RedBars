using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Stopbars.Protocol;

namespace Stopbars.Server.Tests;

/// <summary>The clients must not trust the server blindly: a hostile or broken server must not be able to write outside the data folder or plant a wrong file.</summary>
public class AirportSyncTests : IAsyncLifetime
{
    WebApplication _app = null!;
    Uri _server = null!;
    readonly string _dir = Path.Combine(Path.GetTempPath(), "sb-sync-" + Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        var b = WebApplication.CreateBuilder();
        b.WebHost.UseUrls("http://127.0.0.1:0");
        b.Logging.SetMinimumLevel(LogLevel.Warning);
        _app = b.Build();
        _app.MapGet("/api/airports", () => Results.Text("""[{"icao":"..\\..\\evil"},{"icao":"ed/df"},{"icao":"EDDM"},{"icao":"EDDG"},{"icao":null}]""", "application/json"));
        _app.MapGet("/api/airports/EDDM", () => Results.Text("""{"icao":"EDDF","stopbars":[]}""", "application/json"));       // wrong airport
        _app.MapGet("/api/airports/EDDG", () => Results.Text("""{"icao":"EDDG","dataVersion":1,"stopbars":[]}""", "application/json"));
        _app.MapGet("/api/airports/EDDH", () => Results.Text("not json", "application/json"));
        await _app.StartAsync();
        _server = new Uri(_app.Urls.First().Replace("http", "ws") + "/ws");
    }

    public async Task DisposeAsync() { await _app.DisposeAsync(); if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Theory]
    [InlineData("EDDF", true)] [InlineData("edDF", false)] [InlineData("EDD", false)] [InlineData("EDDFX", false)]
    [InlineData("ED/F", false)] [InlineData("..\\x", false)] [InlineData("ÄDDF", false)] [InlineData("", false)] [InlineData(null, false)]
    public void IcaoValidation_AcceptsOnlyFourAsciiCapitals(string? icao, bool expected) => Assert.Equal(expected, AirportSync.ValidIcao(icao));

    [Fact]
    public async Task DownloadMissing_IgnoresBadNames_AndRejectsFilesOfTheWrongAirport()
    {
        var added = await AirportSync.DownloadMissingAsync(_dir, _server, CancellationToken.None);
        Assert.Equal(new[] { "EDDG" }, added.ToArray());                                              // only the honest entry
        Assert.Equal(new[] { "EDDG.json" }, Directory.GetFiles(_dir).Select(p => Path.GetFileName(p)!).ToArray());
        Assert.False(File.Exists(Path.Combine(_dir, "EDDM.json")));                 // server answered with EDDF for EDDM
        Assert.Empty(Directory.GetFiles(Path.GetTempPath(), "evil*"));
    }

    [Fact]
    public async Task Ensure_RefusesInvalidNames_AndGarbage()
    {
        Assert.NotNull(await AirportSync.EnsureAsync("../../x", _dir, _server, null, CancellationToken.None));
        Assert.NotNull(await AirportSync.EnsureAsync("EDDH", _dir, _server, null, CancellationToken.None));   // not JSON
        Assert.False(File.Exists(Path.Combine(_dir, "EDDH.json")));
        Assert.Null(await AirportSync.EnsureAsync("EDDG", _dir, _server, null, CancellationToken.None));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }
}
