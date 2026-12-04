using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Stopbars.Protocol;

namespace Stopbars.Server;

public static class ServerApp
{
    const int MaxMessageBytes = 16 * 1024;

    public static WebApplication Build(ServerOptions options, string url)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls(url);
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;                              // do not advertise the server software
            k.Limits.MaxRequestBodySize = 4 * 1024;                 // no endpoint takes a body
            k.Limits.MaxRequestHeadersTotalSize = 16 * 1024;
            k.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(15);
        });
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        var app = builder.Build();
        var hub = new Hub(options);
        app.Use(async (ctx, next) =>
        {
            var h = ctx.Response.Headers;
            h["X-Content-Type-Options"] = "nosniff";
            h["Referrer-Policy"] = "no-referrer";
            h["X-Frame-Options"] = "DENY";
            h["Content-Security-Policy"] = "default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; connect-src 'self'; base-uri 'none'; frame-ancestors 'none'";
            await next();
        });
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });   // pings detect dead connections
        // APP/CTR controllers lose an airport as soon as a more local position shows up on IVAO (checked every 30 s).
        var sweep = new PeriodicTimer(TimeSpan.FromSeconds(30));
        _ = Task.Run(async () =>
        {
            try
            {
                while (await sweep.WaitForNextTickAsync(app.Lifetime.ApplicationStopping))
                    try { hub.Reevaluate(); } catch (Exception e) { Console.WriteLine($"Sweep failed (will retry): {e.Message}"); }   // one bad pass must not end the sweep for good
            }
            catch (OperationCanceledException) { }
        });
        app.Map("/ws", ctx => Serve(ctx, hub));
        var started = DateTime.UtcNow;
        app.MapGet("/api/status", () => Results.Json(new { uptimeSeconds = (long)(DateTime.UtcNow - started).TotalSeconds, airports = hub.Status() },
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        app.MapGet("/", () => Results.Content(Dashboard.Html, "text/html; charset=utf-8"));
        MapAirports(app, hub, options);
        return app;
    }

    /// <summary>
    /// GET /api/airports lists known airports, GET /api/airports/{icao} returns the airport file (clients cache it locally).
    /// POST /api/airports/{icao} (header X-Callsign of a controller who is online on IVAO) creates the airport from OpenStreetMap if the server does not know it yet.
    /// </summary>
    static void MapAirports(WebApplication app, Hub hub, ServerOptions options)
    {
        var gate = new SemaphoreSlim(1);   // one import at a time: spares the free Overpass servers
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("redbar-server");
        var lastCreate = new System.Collections.Concurrent.ConcurrentDictionary<string, DateTime>();   // per client address: at most one new airport every 30 s
        var create = options.CreateAirport ?? ((icao, ct) => OsmImporter.ImportAsync(icao, http, ct));
        string? Find(string icao) => options.AirportDirs.Append(options.GeneratedDir).Where(d => d.Length > 0)
            .Select(d => Path.Combine(d, icao + ".json")).FirstOrDefault(File.Exists);

        app.MapGet("/api/version", () => Results.Json(new { latest = options.LatestClientVersion, download = options.DownloadUrl }, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        app.MapGet("/api/airports", () => Results.Json(hub.Status().Select(s => new { icao = s.Icao, stopbars = s.Total }),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        app.MapGet("/api/airports/{icao}", (string icao) =>
            OsmImporter.ValidIcao(icao = icao.ToUpperInvariant()) && Find(icao) is { } f ? Results.File(Path.GetFullPath(f), "application/json") : Results.NotFound());
        app.MapPost("/api/airports/{icao}", async (string icao, HttpRequest req, CancellationToken ct) =>
        {
            icao = icao.ToUpperInvariant();
            // allowed for: a callsign that is online on IVAO (header X-Callsign, e.g. LOWW_TWR) or the server owner's test token
            var token = req.Headers["X-Controller-Token"].ToString();
            var tokenOk = options.ControllerToken.Length > 0 && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(options.ControllerToken));
            if (!tokenOk && !hub.IsOnlineController(req.Headers["X-Callsign"].ToString())) return Results.Unauthorized();
            if (!OsmImporter.ValidIcao(icao)) return Results.BadRequest("ICAO must be four letters.");
            if (Find(icao) is { } existing) return Results.File(Path.GetFullPath(existing), "application/json");
            if (options.GeneratedDir.Length == 0) return Results.Problem("Creating airports is switched off on this server.", statusCode: 503);
            // limit first, then queue: otherwise one client could line up many slow imports behind the single gate
            var ip = ClientIp(req.HttpContext);
            if (lastCreate.TryGetValue(ip, out var last) && DateTime.UtcNow - last < TimeSpan.FromSeconds(30))
                return Results.Text("Please wait 30 seconds between creating airports.", statusCode: 429);
            lastCreate[ip] = DateTime.UtcNow;
            if (lastCreate.Count > 5000) foreach (var old in lastCreate.Where(x => DateTime.UtcNow - x.Value > TimeSpan.FromMinutes(1)).ToList()) lastCreate.TryRemove(old);   // keep the table small
            if (!await gate.WaitAsync(TimeSpan.FromMinutes(2), ct)) return Results.Text("The server is busy creating other airports. Please try again later.", statusCode: 503);
            try
            {
                if (Find(icao) is { } again) return Results.File(Path.GetFullPath(again), "application/json");   // created meanwhile by someone else
                var r = await create(icao, ct);
                if (r.Stopbars == 0) return Results.Text($"OpenStreetMap has no runway holding positions for {icao}.", statusCode: 422);
                Directory.CreateDirectory(options.GeneratedDir);
                var target = Path.Combine(options.GeneratedDir, icao + ".json");
                File.WriteAllText(target + ".tmp", r.Json);                       // write, then rename: a crash never leaves a half file
                File.Move(target + ".tmp", target, overwrite: true);
                using var doc = JsonDocument.Parse(r.Json);
                hub.AddAirport(icao, doc.RootElement.GetProperty("stopbars").EnumerateArray().Select(s => s.GetProperty("id").GetString()!).ToArray());
                return Results.Content(r.Json, "application/json", statusCode: 201);
            }
            catch (InvalidOperationException e) { return Results.Text(e.Message, statusCode: 422); }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return Results.Text("Import failed: the map data source is not reachable right now. Please try again later.", statusCode: 502); }   // details stay out of the reply
            finally { gate.Release(); }
        });
    }

    /// <summary>Reads airport files (data/airports/*.json) into ICAO → stopbar ids.</summary>
    public static Dictionary<string, string[]> LoadAirports(string dir)
    {
        var result = new Dictionary<string, string[]>();
        if (!Directory.Exists(dir)) return result;
        foreach (var file in Directory.GetFiles(dir, "*.json").Where(f => !Path.GetFileName(f).StartsWith('_')))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            result[doc.RootElement.GetProperty("icao").GetString()!] =
                doc.RootElement.GetProperty("stopbars").EnumerateArray().Select(s => s.GetProperty("id").GetString()!).ToArray();
        }
        return result;
    }

    const int MaxConnectionsPerIp = 40;      // a flight event can put many pilots behind one address
    const int MaxMessagesPerSecond = 50;     // clients send a handful per minute; more is a bug or abuse
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> Connections = new();

    /// <summary>
    /// Address of the client. Behind the local Caddy proxy the real address is in X-Forwarded-For; the header is only believed when the
    /// connection itself comes from this machine, otherwise anybody could dodge the limits by sending a different header every time.
    /// </summary>
    static string ClientIp(HttpContext ctx)
    {
        var peer = ctx.Connection.RemoteIpAddress;
        if (peer is not null && System.Net.IPAddress.IsLoopback(peer)
            && ctx.Request.Headers["X-Forwarded-For"].ToString().Split(',')[0].Trim() is { Length: > 0 and <= 45 } forwarded)
            return Normalize(forwarded);
        return peer is null ? "?" : Normalize(peer.ToString());
    }

    /// <summary>IPv6 clients usually own a whole /64: count them as one address so rotating addresses does not dodge the limits.</summary>
    static string Normalize(string ip)
    {
        if (!System.Net.IPAddress.TryParse(ip, out var a) || a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6 || a.IsIPv4MappedToIPv6) return ip;
        var b = a.GetAddressBytes(); Array.Clear(b, 8, 8);
        return new System.Net.IPAddress(b).ToString() + "/64";
    }

    static async Task Serve(HttpContext ctx, Hub hub)
    {
        if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
        var ip = ClientIp(ctx);
        if (Connections.AddOrUpdate(ip, 1, (_, n) => n + 1) > MaxConnectionsPerIp) { Connections.AddOrUpdate(ip, 0, (_, n) => n - 1); ctx.Response.StatusCode = 429; return; }
        try { await ServeSocket(ctx, hub); }
        finally { if (Connections.AddOrUpdate(ip, 0, (_, n) => n - 1) <= 0) Connections.TryRemove(new KeyValuePair<string, int>(ip, 0)); }   // drop empty entries
    }

    static async Task ServeSocket(HttpContext ctx, Hub hub)
    {
        using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
        var client = new Client();
        var writer = Task.Run(async () =>
        {
            try
            {
                await foreach (var s in client.Outgoing.ReadAllAsync())
                    await ws.SendAsync(Encoding.UTF8.GetBytes(s), WebSocketMessageType.Text, true, CancellationToken.None);
            }
            catch (WebSocketException) { }
            ws.Abort();     // the outgoing queue ended: the client was too slow (queue overflow) or is gone, so drop the connection
        });
        try
        {
            var buf = new byte[MaxMessageBytes];
            var windowStart = Environment.TickCount64; var inWindow = 0;
            while (ws.State == WebSocketState.Open)
            {
                var n = 0;
                ValueWebSocketReceiveResult r;
                do
                {
                    r = await ws.ReceiveAsync(buf.AsMemory(n), ctx.RequestAborted);
                    n += r.Count;
                } while (!r.EndOfMessage && n < buf.Length && r.MessageType != WebSocketMessageType.Close);

                if (r.MessageType == WebSocketMessageType.Close)
                {
                    await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
                    break;
                }
                if (!r.EndOfMessage || r.MessageType != WebSocketMessageType.Text)
                {
                    await ws.CloseAsync(WebSocketCloseStatus.PolicyViolation, "text messages up to 16 KB only", CancellationToken.None);
                    break;
                }
                if (Environment.TickCount64 - windowStart > 1000) { windowStart = Environment.TickCount64; inWindow = 0; }
                if (++inWindow > MaxMessagesPerSecond)
                {
                    await ws.CloseAsync(WebSocketCloseStatus.PolicyViolation, "too many messages", CancellationToken.None);
                    break;
                }
                try { hub.Handle(client, Codec.Deserialize(Encoding.UTF8.GetString(buf, 0, n))); }
                catch (Exception e) when (e is JsonException or NullReferenceException or ArgumentException or InvalidOperationException or FormatException)
                { client.Send(new ErrorMessage("bad_message", "Could not parse message.")); }   // malformed or incomplete message: answer, never crash the connection
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException) { }
        finally
        {
            hub.Disconnect(client);
            client.Complete();
            await writer;
        }
    }
}
