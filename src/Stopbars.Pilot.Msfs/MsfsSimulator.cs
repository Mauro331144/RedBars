using SimConnect.NET;
using SimConnect.NET.AI;
using Stopbars.Pilot.Core;

namespace Stopbars.Pilot.Msfs;

/// <summary>
/// MSFS 2020/2024 via SimConnect. Each lamp is a fixture (always present) plus a light overlay SimObject (title from msfs-package)
/// that exists only while the bar is on. Connection is (re)established lazily, so the client can start before the sim.
/// </summary>
sealed class MsfsSimulator(Action<string> log, bool verbose = false) : ISimulator, IAsyncDisposable
{
    public const string LightTitle = "Stopbars_Light_Red"; // must match msfs-package sim.cfg [FLTSIM.0] title
    /// <summary>Title of the object to spawn; only changed by the --debug-here-plane diagnostic.</summary>
    public string Title { get; set; } = LightTitle;
    /// <summary>The lens faces the model's front, the data heading points at the runway, so lamps are turned by 180 degrees. STOPBARS_HEADING_OFFSET overrides (e.g. 0 if the lens shows the wrong way).</summary>
    public double HeadingOffset { get; set; } = double.TryParse(Environment.GetEnvironmentVariable("STOPBARS_HEADING_OFFSET"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var o) ? o : 180;
    /// <summary>"auto" (by the sun's height in the simulator), "night", "day" or "bright": which brightness variant of the red light is spawned.</summary>
    public string Brightness { get; set; } = "auto";
    /// <summary>Variant "auto" uses in daylight: "day" or "bright".</summary>
    public string DayLevel { get; set; } = "day";
    (DateTime At, string Title) _titleCache;
    readonly SemaphoreSlim _gate = new(1);
    public const string BaseTitle = "Stopbars_Lamp_Base";   // the fixture without light; must match its sim.cfg title
    readonly Dictionary<string, List<SimObject>> _base = [];
    readonly Dictionary<string, List<SimObject>> _lit = [];
    SimConnectClient? _client;

    public async Task<Position?> GetPositionAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (await ConnectedAsync(ct) is not { } c) return null;
            try
            {
                var lat = await c.SimVars.GetAsync<double>("PLANE LATITUDE", "degrees", cancellationToken: ct);
                var lon = await c.SimVars.GetAsync<double>("PLANE LONGITUDE", "degrees", cancellationToken: ct);
                var ground = await c.SimVars.GetAsync<int>("SIM ON GROUND", "bool", cancellationToken: ct);
                return new Position(lat, lon, ground != 0);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log($"Lost connection to the simulator: {e.Message}");
                Reset();
                return null;
            }
        }
        finally { _gate.Release(); }
    }

    public async Task<string?> GetAircraftTitleAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try { return await ConnectedAsync(ct) is { } c ? await c.SimVars.GetAsync<string>("TITLE", "", cancellationToken: ct) : null; }
        finally { _gate.Release(); }
    }

    public async Task ShowAsync(StopbarGeometry bar, bool lit, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var c = await ConnectedAsync(ct) ?? throw new InvalidOperationException("Simulator not connected.");
            // Aircraft altitude (feet MSL) + OnGround=1: the sim snaps the object to the ground (altitude 0 or a looked-up ground altitude did not work reliably).
            var alt = await c.SimVars.GetAsync<double>("PLANE ALTITUDE", "feet", cancellationToken: ct);
            if (verbose)
            {
                var lat = await c.SimVars.GetAsync<double>("PLANE LATITUDE", "degrees", cancellationToken: ct);
                var lon = await c.SimVars.GetAsync<double>("PLANE LONGITUDE", "degrees", cancellationToken: ct);
                log($"  aircraft is {Geo.DistanceNm(lat, lon, bar.Lights[0].Lat, bar.Lights[0].Lon) * 1852:F0} m from stopbar {bar.Id}");
            }
            // The fixtures stay while the airport is active, so a switched-off bar still shows its (dark) lamps.
            if (!_base.ContainsKey(bar.Id))
            {
                var fixtures = _base[bar.Id] = [];
                try { await Spawn(c, BaseTitle, bar, alt, fixtures, ct); }
                catch { _base.Remove(bar.Id); throw; }   // Spawn removed what it created: the next call tries the whole bar again
                log($"Stopbar {bar.Id}: {fixtures.Count} fixtures placed");
            }
            if (lit && !_lit.ContainsKey(bar.Id))
            {
                var objs = _lit[bar.Id] = [];
                try { await Spawn(c, await LitTitleAsync(c, ct), bar, alt, objs, ct); }     // all lamps requested at once, so the bar switches on together
                catch { _lit.Remove(bar.Id); throw; }
                log($"Stopbar {bar.Id}: {objs.Count} lights ON");
                if (verbose) await ProbeAsync(c, bar.Id, objs, ct);
            }
            else if (!lit && _lit.Remove(bar.Id, out var old))
            {
                await Task.WhenAll(old.Select(o => c.AIObjects.RemoveObjectAsync(o, ct)));
                log($"Stopbar {bar.Id}: lights OFF (fixtures stay)");
            }
        }
        finally { _gate.Release(); }
    }

    /// <summary>The light object for the current brightness: dim at night, brighter by day (the sun's height is computed from the simulator's own time and position).</summary>
    async Task<string> LitTitleAsync(SimConnectClient c, CancellationToken ct)
    {
        if (Title != LightTitle) return Title;                                   // diagnostic override
        var day = DayLevel == "bright" ? LightTitle + "_Bright" : LightTitle + "_Day";
        switch (Brightness)
        {
            case "night": return LightTitle;
            case "day": return LightTitle + "_Day";
            case "bright": return LightTitle + "_Bright";
        }
        if (DateTime.UtcNow - _titleCache.At < TimeSpan.FromSeconds(30) && _titleCache.Title is not null) return _titleCache.Title;
        try
        {
            var secs = await c.SimVars.GetAsync<double>("ZULU TIME", "seconds", cancellationToken: ct);
            var doy = await c.SimVars.GetAsync<int>("ZULU DAY OF YEAR", "number", cancellationToken: ct);
            var lat = await c.SimVars.GetAsync<double>("PLANE LATITUDE", "degrees", cancellationToken: ct);
            var lon = await c.SimVars.GetAsync<double>("PLANE LONGITUDE", "degrees", cancellationToken: ct);
            var sun = Sun.ElevationDeg(lat, lon, doy, secs);
            var title = sun > -3 ? day : LightTitle;                             // civil twilight and day: brighter variant
            if (title != _titleCache.Title) log($"Sun {sun:F0} degrees: lamp brightness {(title == LightTitle ? "night" : title[(LightTitle.Length + 1)..].ToLowerInvariant())}");
            _titleCache = (DateTime.UtcNow, title);
            return title;
        }
        catch (Exception e) when (e is not OperationCanceledException) { return day; }   // time unknown: the brighter one is safer (night lamps are barely visible by day)
    }

    /// <summary>Creates every lamp of a bar. If one fails, the ones that were created are removed again (all or nothing) and the error is rethrown.</summary>
    async Task Spawn(SimConnectClient c, string title, StopbarGeometry bar, double altitudeFeet, List<SimObject> into, CancellationToken ct)
    {
        var tasks = bar.Lights.Select(l => c.AIObjects.CreateObjectAsync(title,
            new SimConnectDataInitPosition { Latitude = l.Lat, Longitude = l.Lon, Altitude = altitudeFeet, Heading = ((bar.Heading + HeadingOffset) % 360 + 360) % 360, OnGround = 1 },
            bar.Id, ct)).ToList();
        try { await Task.WhenAll(tasks); }
        catch
        {
            foreach (var t in tasks.Where(t => t.IsCompletedSuccessfully))
                try { await c.AIObjects.RemoveObjectAsync(t.Result, CancellationToken.None); } catch { /* best effort */ }
            throw;
        }
        into.AddRange(tasks.Select(t => t.Result));
    }

    /// <summary>Debug aid: checks after a moment whether the simulator still knows the objects (it may delete them on its own).</summary>
    async Task ProbeAsync(SimConnectClient c, string id, List<SimObject> objs, CancellationToken ct)
    {
        await Task.Delay(1500, ct);
        var alive = 0;
        foreach (var o in objs)
        {
            try { await c.SimVars.GetAsync<double>("PLANE ALTITUDE", "feet", o.ObjectId, ct); alive++; }
            catch (Exception e) when (e is not OperationCanceledException) { log($"  object {o.ObjectId}: {e.Message}"); }
        }
        log($"  probe after 1.5 s: {alive}/{objs.Count} lights of {id} still exist");
    }

    public async Task HideAsync(StopbarGeometry bar, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_client is not { IsConnected: true } c) return;
            var all = new List<SimObject>();
            if (_lit.Remove(bar.Id, out var l)) all.AddRange(l);
            if (_base.Remove(bar.Id, out var b)) all.AddRange(b);
            await Task.WhenAll(all.Select(o => c.AIObjects.RemoveObjectAsync(o, ct)));
            if (all.Count > 0) log($"Stopbar {bar.Id}: out of range, removed");
        }
        finally { _gate.Release(); }
    }

    public async Task<IReadOnlyList<HoldPoint>?> GetHoldPointsAsync(string icao, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try { return await ConnectedAsync(ct) is { } c ? await FacilityReader.ReadAsync(c, icao, log, ct) : null; }
        finally { _gate.Release(); }
    }

    public async Task RemoveAllAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            _lit.Clear();
            _base.Clear();
            if (_client is { IsConnected: true } c)
                try { await c.AIObjects.RemoveAllObjectsAsync(ct); }
                catch (Exception e) when (e is not OperationCanceledException) { log($"Cleanup failed: {e.Message}"); Reset(); }
        }
        finally { _gate.Release(); }
    }

    async Task<SimConnectClient?> ConnectedAsync(CancellationToken ct)
    {
        if (_client is { IsConnected: true } ok) return ok;
        Reset();
        var c = new SimConnectClient("RedBar");
        try
        {
            await c.ConnectAsync(cancellationToken: ct);
            _client = c;
            log("Connected to the simulator.");
            return c;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            c.Dispose();   // sim not running (yet)
            return null;
        }
    }

    void Reset()
    {
        _lit.Clear();
        _base.Clear();
        try { _client?.Dispose(); } catch (Exception) { }
        _client = null;
    }

    public ValueTask DisposeAsync() { Reset(); return ValueTask.CompletedTask; }
}
