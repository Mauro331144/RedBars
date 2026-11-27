using System.Text.Json;
using Stopbars.Protocol;
using Stopbars.Server;

// Settings come from stopbars-server.json next to the program (created on first start), environment variables override.
var cfg = ServerConfig.Load();
if (cfg.ControllerToken.Length == 0) Console.WriteLine("WARNING: controllerToken is empty in stopbars-server.json, nobody can log in as controller.");

var dataDir = new AppSettings { DataDir = cfg.DataDir }.ResolveDataDir();
var generatedDir = Path.IsPathRooted(cfg.GeneratedDir) ? cfg.GeneratedDir : Path.Combine(AppContext.BaseDirectory, cfg.GeneratedDir);   // survives updates (deploy only replaces data/)
var airports = ServerApp.LoadAirports(dataDir);
foreach (var (k, v) in ServerApp.LoadAirports(generatedDir)) airports.TryAdd(k, v);
Console.WriteLine($"Airport data: {dataDir}");
Console.WriteLine(airports.Count == 0 ? "NOTHING FOUND, every subscribe will fail with unknown_airport"
    : $"{airports.Count} airports: {string.Join(", ", airports.OrderBy(a => a.Key).Select(a => $"{a.Key} ({a.Value.Length})"))}");
Console.WriteLine($"Listening on {cfg.Url}. Released stopbars relight after {(cfg.RelightSeconds > 0 ? cfg.RelightSeconds + " s" : "never")}; controller grace period {cfg.GraceSeconds} s.");

var ivao = new IvaoOnline();
var app = ServerApp.Build(new ServerOptions(cfg.ControllerToken, TimeSpan.FromSeconds(cfg.GraceSeconds), airports)
    { RelightAfter = TimeSpan.FromSeconds(cfg.RelightSeconds), OnlineAtc = ivao.Get, GeneratedDir = cfg.CreateAirports ? generatedDir : "", AirportDirs = [dataDir], LatestClientVersion = cfg.LatestClientVersion, DownloadUrl = cfg.DownloadUrl }, cfg.Url);
// Public IVAO tracker API, read only, callsigns only: decides who may control (TWR/GND/APP/CTR must be online; APP/CTR only without a more local position).
if (cfg.IvaoCheck) _ = ivao.RunAsync(() => { }, app.Lifetime.ApplicationStopping);
else Console.WriteLine("IvaoCheck is off: nobody can log in as controller except with the test token.");
await app.RunAsync();

sealed class ServerConfig
{
    public string Url { get; set; } = "http://0.0.0.0:5080";
    public string ControllerToken { get; set; } = "";
    public double GraceSeconds { get; set; } = 30;
    public double RelightSeconds { get; set; } = 20;
    public string DataDir { get; set; } = "";
    /// <summary>Ask IVAO's public online list: a controller may log in only while the callsign is online there (switch off only for tests).</summary>
    public bool IvaoCheck { get; set; } = true;
    /// <summary>Online controllers may have the server build a missing airport from OpenStreetMap.</summary>
    public bool CreateAirports { get; set; } = true;
    /// <summary>Where created airports are stored (relative to the program).</summary>
    public string GeneratedDir { get; set; } = "generated";
    /// <summary>Newest client version and where to get it; clients show a hint if they are older.</summary>
    public string LatestClientVersion { get; set; } = "0.2.0";
    public string DownloadUrl { get; set; } = "";

    public static ServerConfig Load()
    {
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
        var path = Path.Combine(AppContext.BaseDirectory, "stopbars-server.json");
        var c = new ServerConfig();
        try
        {
            if (File.Exists(path)) c = JsonSerializer.Deserialize<ServerConfig>(File.ReadAllText(path), json) ?? c;
            else File.WriteAllText(path, JsonSerializer.Serialize(c, json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        static string? Env(string k) => Environment.GetEnvironmentVariable(k) is { Length: > 0 } v ? v : null;
        if (Env("STOPBARS_URL") is { } u) c.Url = u;
        if (Env("STOPBARS_CONTROLLER_TOKEN") is { } t) c.ControllerToken = t;
        if (Env("STOPBARS_GRACE_SECONDS") is { } g && double.TryParse(g, out var gs)) c.GraceSeconds = gs;
        if (Env("STOPBARS_RELIGHT_SECONDS") is { } r && double.TryParse(r, out var rs)) c.RelightSeconds = rs;
        if (Env("STOPBARS_DATA_DIR") is { } d) c.DataDir = d;
        return c;
    }
}
