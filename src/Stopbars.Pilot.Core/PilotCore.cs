using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Stopbars.Protocol;

namespace Stopbars.Pilot.Core;

public record Position(double Lat, double Lon, bool OnGround);
public record Light(double Lat, double Lon);
public record StopbarGeometry(string Id, string Runway, double Heading, List<Light> Lights);

public record AirportData(string Icao, int DataVersion, List<StopbarGeometry> Stopbars)
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Dictionary<string, AirportData> LoadDirectory(string dir) =>
        Directory.GetFiles(dir, "*.json").Where(f => !Path.GetFileName(f).StartsWith('_'))
            .Select(f => JsonSerializer.Deserialize<AirportData>(File.ReadAllText(f), Json)!)
            .Select(a => a with { Stopbars = a.Stopbars.Where(s => s.Lights.Count > 0).ToList() })   // a bar without lamps has no position and must never reach the logic below
            .ToDictionary(a => a.Icao);

    /// <summary>Mean light position, good enough as airport centre for a 10 NM radius check.</summary>
    public Position Centre()
    {
        var l = Stopbars.SelectMany(s => s.Lights).ToList();
        return new Position(l.Average(x => x.Lat), l.Average(x => x.Lon), true);
    }
}

/// <summary>The only thing the pilot logic needs from a simulator. MSFS implements it via SimConnect.</summary>
public interface ISimulator
{
    /// <summary>Null when the simulator is not running / not connected.</summary>
    Task<Position?> GetPositionAsync(CancellationToken ct);
    /// <summary>Creates the lights of this stopbar if needed and switches them on (lit) or off.</summary>
    Task ShowAsync(StopbarGeometry bar, bool lit, CancellationToken ct);
    /// <summary>Removes everything of this stopbar (fixtures and lights), used when it is out of range.</summary>
    Task HideAsync(StopbarGeometry bar, CancellationToken ct);
    Task RemoveAllAsync(CancellationToken ct);
    /// <summary>Hold points of the loaded scenery for this airport, or null if the simulator cannot tell (then the stored positions are used).</summary>
    Task<SceneryData?> GetSceneryAsync(string icao, CancellationToken ct) => Task.FromResult<SceneryData?>(null);
}

public static class Geo
{
    public static double DistanceNm(double lat1, double lon1, double lat2, double lon2)
    {
        static double Rad(double d) => d * Math.PI / 180;
        var a = Math.Pow(Math.Sin(Rad(lat2 - lat1) / 2), 2)
              + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Pow(Math.Sin(Rad(lon2 - lon1) / 2), 2);
        return 2 * 3440.065 * Math.Asin(Math.Sqrt(a));
    }
}

/// <summary>
/// Simulator-independent pilot logic: while the aircraft is on the ground within <c>radiusNm</c> of a known airport it
/// subscribes at the server and mirrors the stopbar state into the simulator. Leaving, losing the server or
/// the simulator removes all lights again.
/// </summary>
public sealed class PilotCore(ISimulator sim, Uri server, IReadOnlyDictionary<string, AirportData> airports,
    TimeSpan? poll = null, double radiusNm = 10, Action<string>? log = null, double visibleRadiusM = 400,
    Func<string, double>? offsetFor = null, Action<string, double>? saveOffset = null)
{
    long _restartAt;   // Environment.TickCount64 at which the current airport is placed again (0 = none); lets several button clicks count as one

    /// <summary>Sideways offset in metres of the current airport's rows (positive = right, towards the runway).</summary>
    public double Offset => Airport is { } a ? offsetFor?.Invoke(a) ?? 0 : 0;

    /// <summary>Changes the offset of the current airport by a delta (rounded to 0.1 m), remembers it and places the rows again shortly after the last change.</summary>
    public void AdjustOffset(double deltaM)
    {
        if (Airport is not { } a || saveOffset is null) return;
        saveOffset(a, Math.Round(Offset + deltaM, 1));
        Interlocked.Exchange(ref _restartAt, Environment.TickCount64 + 1200);
        Notify();
    }

    readonly Dictionary<string, AirportData> _airports = new(airports);                           // owned by the RunAsync loop
    readonly System.Collections.Concurrent.ConcurrentQueue<AirportData> _incoming = new();

    /// <summary>Adds airports downloaded while running (any thread); they are picked up by the main loop.</summary>
    public void AddAirport(AirportData a) => _incoming.Enqueue(a);

    readonly TimeSpan _poll = poll ?? TimeSpan.FromSeconds(2);
    readonly Action<string> _log = log ?? (m => Console.WriteLine($"{DateTime.Now:HH:mm:ss} {m}"));
    (string? Icao, Task Task, CancellationTokenSource Cts)? _session;
    volatile Position? _lastPos;
    volatile StopbarView? _view;

    /// <summary>Raised whenever one of the status properties may have changed (any thread).</summary>
    public event Action? Changed;
    public bool SimConnected => _lastPos is not null;
    public bool OnGround => _lastPos?.OnGround == true;
    public string? Airport => _session?.Icao;
    public bool ServerConnected { get; private set; }
    /// <summary>One line about where the stopbar positions come from for the current airport.</summary>
    public string Placement { get; private set; } = "";
    public int Visible => _view?.VisibleCount ?? 0;
    public int Lit => _view?.LitCount ?? 0;
    public int Total { get; private set; }
    void Notify() => Changed?.Invoke();

    public async Task RunAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    while (_incoming.TryDequeue(out var added)) _airports[added.Icao] = added;
                    var target = await FindAirportAsync(ct);
                    if (Interlocked.Read(ref _restartAt) is var at and > 0 && Environment.TickCount64 >= at) { Interlocked.Exchange(ref _restartAt, 0); await StopSessionAsync(); }
                    if (_session is not { } s || s.Icao != target || s.Task.IsCompleted)
                    {
                        await StopSessionAsync();
                        if (target is not null)
                        {
                            _log($"Near {target} on the ground, connecting to server.");
                            var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                            _session = (target, Session(_airports[target], cts.Token), cts);
                        }
                    }
                    if (_view is { } v && _lastPos is { } pos) await v.MoveAsync(pos, ct);
                    Notify();
                }
                catch (Exception e) when (e is not OperationCanceledException) { _log($"Pilot loop error (continuing): {e.Message}"); }   // never end the loop silently
                await Task.Delay(_poll, ct);
            }
        }
        catch (OperationCanceledException) { }
        finally { await StopSessionAsync(); }
    }

    async Task<string?> FindAirportAsync(CancellationToken ct)
    {
        Position? p = null;
        try { p = await sim.GetPositionAsync(ct); }
        catch (Exception e) when (e is not OperationCanceledException) { _log($"Simulator position unavailable: {e.Message}"); }
        _lastPos = p;
        if (p is not { OnGround: true }) return null;
        // Airports without stopbars (AIP: none) have no centre; skipping them keeps the loop alive ("Sequence contains no elements").
        return _airports.Values.Where(a => a.Stopbars.Any(s => s.Lights.Count > 0))
            .Select(a => { var c = a.Centre(); return (a.Icao, Dist: Geo.DistanceNm(p.Lat, p.Lon, c.Lat, c.Lon)); })
            .Where(x => x.Dist <= radiusNm).OrderBy(x => x.Dist).Select(x => x.Icao).FirstOrDefault();
    }

    async Task StopSessionAsync()
    {
        if (_session is not { } s) return;
        _session = null;
        s.Cts.Cancel();
        try { await s.Task; }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log($"Session for {s.Icao} failed: {e.Message}"); }   // a faulted session must never end the main loop
        s.Cts.Dispose();
    }

    async Task Session(AirportData airport, CancellationToken ct)
    {
        airport = await SnapToSceneryAsync(airport, ct);
        using var ws = new ClientWebSocket();
        StopbarView? view = null;
        try
        {
            view = new StopbarView(sim, airport, visibleRadiusM, _lastPos);
            await ws.ConnectAsync(server, ct);
            ServerConnected = true; Total = airport.Stopbars.Count; Notify();
            await Send(ws, new Hello(Role.Pilot, AppInfo.Version) { Airport = airport.Icao }, ct);
            await Send(ws, new Subscribe { Airport = airport.Icao }, ct);
            long seq = -1;
            var buf = new byte[256 * 1024];
            while (ws.State == WebSocketState.Open)
            {
                var n = 0;
                ValueWebSocketReceiveResult r;
                do { r = await ws.ReceiveAsync(buf.AsMemory(n), ct); n += r.Count; }
                while (!r.EndOfMessage && r.MessageType != WebSocketMessageType.Close && n < buf.Length);
                if (r.MessageType == WebSocketMessageType.Close) break;
                if (!r.EndOfMessage) throw new InvalidDataException("Server message too large.");   // never parse a truncated message
                Message m;
                try { m = Codec.Deserialize(Encoding.UTF8.GetString(buf, 0, n)); }
                catch (JsonException e) { _log($"Ignoring unreadable message: {e.Message}"); continue; }
                _view = view;
                Notify();
                seq = await Apply(airport, view, m, seq, ct);
            }
            _log($"Server closed the connection for {airport.Icao}.");
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _log($"Session for {airport.Icao} ended: {e.Message}");   // main loop reconnects on its next poll
        }
        finally
        {
            _view = null; ServerConnected = false; Placement = ""; Total = 0; Notify();
            try { await sim.RemoveAllAsync(CancellationToken.None); _log("Lights removed."); }
            catch (Exception e) { _log($"Could not remove lights: {e.Message}"); }
        }
    }

    /// <summary>Moves the stopbars onto the holding points of the loaded scenery, when the simulator can tell them.</summary>
    async Task<AirportData> SnapToSceneryAsync(AirportData airport, CancellationToken ct)
    {
        try
        {
            using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
            t.CancelAfter(TimeSpan.FromSeconds(12));
            var scenery = await sim.GetSceneryAsync(airport.Icao, t.Token);
            var holds = scenery?.Holds;
            if (scenery is null || holds is null || holds.Count == 0) { Placement = "Map data (no scenery hold points readable)"; _log($"{airport.Icao}: no scenery hold points available, using the stored positions."); return airport; }
            var (data, n) = HoldSnap.Apply(airport, holds);
            var (centred, c) = CentreSnap.Apply(data, scenery.Segments, lateralOffsetM: offsetFor?.Invoke(airport.Icao) ?? 0, log: s => _log(s));
            var shifts = data.Stopbars.Zip(centred.Stopbars, (a, b) => Geo.DistanceNm(a.Lights.Average(l => l.Lat), a.Lights.Average(l => l.Lon), b.Lights.Average(l => l.Lat), b.Lights.Average(l => l.Lon)) * 1852).Where(d => d > 0.01).ToList();
            if (shifts.Count > 0) _log($"{airport.Icao}: centre snap moved the rows by {shifts.Average():0.0} m on average, {shifts.Max():0.0} m at most.");
            Placement = $"{n} of {airport.Stopbars.Count} stopbars placed on scenery hold points, {c} centred on the taxiway";
            _log($"{airport.Icao}: {holds.Count} scenery hold points read, {n} of {airport.Stopbars.Count} stopbars placed on them, {c} centred on the scenery taxiway centreline.");
            return centred;
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            Placement = "Map data (scenery hold points not readable)";
            _log($"{airport.Icao}: could not read scenery hold points ({e.Message}), using the stored positions.");
            return airport;
        }
    }

    async Task<long> Apply(AirportData airport, StopbarView view, Message m, long seq, CancellationToken ct)
    {
        switch (m)
        {
            case Snapshot s:
                if (s.DataVersion != airport.DataVersion) _log($"Data version differs (server {s.DataVersion}, local {airport.DataVersion}).");
                await view.SetSnapshotAsync(s.Stopbars.ToDictionary(b => b.Id, b => b.State == StopbarState.On), ct);
                _log($"Snapshot for {airport.Icao}: {s.Stopbars.Count(b => b.State == StopbarState.On)} of {s.Stopbars.Count} stopbars on, {view.VisibleCount} near the aircraft.");
                return s.Seq;
            case StopbarStateChanged c when c.Seq > seq:   // drop stale messages
                if (airport.Stopbars.Any(b => b.Id == c.StopbarId))
                {
                    await view.SetStateAsync(c.StopbarId, c.State == StopbarState.On, ct);
                    _log($"{c.StopbarId} -> {c.State}");
                }
                return c.Seq;
            case ErrorMessage e: _log($"Server error {e.Code}: {e.Text}"); break;
        }
        return seq;
    }

    static Task Send(ClientWebSocket ws, Message m, CancellationToken ct) =>
        ws.SendAsync(Encoding.UTF8.GetBytes(Codec.Serialize(m)), WebSocketMessageType.Text, true, ct);

    /// <summary>Debug mode: no server. Toggles every stopbar of the airport so the lights can be checked in the sim.</summary>
    public static async Task DebugLoopAsync(ISimulator sim, AirportData airport, TimeSpan interval, Action<string> log, CancellationToken ct)
    {
        var lit = true;
        try
        {
            while (true)
            {
                foreach (var bar in airport.Stopbars) await sim.ShowAsync(bar, lit, ct);
                log($"[debug] {airport.Icao}: all stopbars {(lit ? "ON (red)" : "OFF")}");
                lit = !lit;
                await Task.Delay(interval, ct);
            }
        }
        catch (OperationCanceledException) { }
        finally { await sim.RemoveAllAsync(CancellationToken.None); }
    }
}

/// <summary>
/// Which stopbars of the airport are shown in the simulator: only those near the aircraft (airports have 100+ stopbars,
/// each lamp is a simulator object). Hysteresis of 100 m avoids flicker at the border.
/// </summary>
public sealed class StopbarView(ISimulator sim, AirportData airport, double radiusM, Position? start)
{
    readonly SemaphoreSlim _gate = new(1);
    readonly Dictionary<string, bool> _lit = [];       // state from the server
    readonly Dictionary<string, bool> _shown = [];     // what the simulator currently shows (bar id -> lit)
    readonly Dictionary<string, (double Lat, double Lon)> _centre = airport.Stopbars.ToDictionary(
        b => b.Id, b => (b.Lights.Average(l => l.Lat), b.Lights.Average(l => l.Lon)));
    Position? _pos = start;

    public int VisibleCount => _shown.Count;
    public int LitCount => _shown.Values.Count(l => l);

    public Task SetSnapshotAsync(Dictionary<string, bool> state, CancellationToken ct) => Locked(() => { _lit.Clear(); foreach (var kv in state) _lit[kv.Key] = kv.Value; }, ct);
    public Task SetStateAsync(string id, bool lit, CancellationToken ct) => Locked(() => _lit[id] = lit, ct);
    public Task MoveAsync(Position p, CancellationToken ct) => Locked(() => _pos = p, ct);

    async Task Locked(Action change, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try { change(); await RefreshAsync(ct); }
        finally { _gate.Release(); }
    }

    async Task RefreshAsync(CancellationToken ct)
    {
        if (_pos is not { } p) return;
        foreach (var bar in airport.Stopbars)
        {
            var c = _centre[bar.Id];
            var d = Geo.DistanceNm(p.Lat, p.Lon, c.Lat, c.Lon) * 1852;
            var wasShown = _shown.TryGetValue(bar.Id, out var shownLit);
            if (d <= radiusM + (wasShown ? 100 : 0))
            {
                var lit = _lit.GetValueOrDefault(bar.Id);
                if (!wasShown || shownLit != lit) { await sim.ShowAsync(bar, lit, ct); _shown[bar.Id] = lit; }
            }
            else if (wasShown) { await sim.HideAsync(bar, ct); _shown.Remove(bar.Id); }
        }
    }
}
