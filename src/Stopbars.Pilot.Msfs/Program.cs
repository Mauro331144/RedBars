using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Stopbars.Pilot.Core;
using Stopbars.Pilot.Msfs;
using Stopbars.Protocol;
using Stopbars.UI;

// Normal use: just start the program. Settings are in stopbars.json next to it.
// Diagnostics (command line): --debug [ICAO]   lamps toggle without a server
//                             --debug-here     four lamps around the aircraft
[DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
AttachConsole(-1);   // so diagnostics also print into the console they were started from

var settings = AppSettings.Load();
AppBuilder.Configure(() => new PilotApp(settings, args)).UsePlatformDetect().StartWithClassicDesktopLifetime(args);

sealed class PilotApp(AppSettings settings, string[] args) : Application
{
    PilotWindow? _window;
    readonly CancellationTokenSource _cts = new();

    public override void Initialize() => Ui.Apply(this);

    void Log(string m)
    {
        var line = $"{DateTime.Now:HH:mm:ss} {m}";
        Console.WriteLine(line);
        FileLog.Write("RedBars-Pilot", m);
        _window?.AddLog(line);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var debug = args.Any(a => a.StartsWith("--debug"));
        if (!debug && OperatingSystem.IsWindows()) ApplyAutostart(settings.StartWithWindows);
        var dataDir = settings.ResolveDataDir();
        var airports = Directory.Exists(dataDir) ? AirportData.LoadDirectory(dataDir) : [];
        var sim = new MsfsSimulator(Log, verbose: debug);
        if (Environment.GetEnvironmentVariable("STOPBARS_HEADING_OFFSET") is null) sim.HeadingOffset = settings.LampHeadingOffset;
        sim.Brightness = settings.LampBrightness.ToLowerInvariant(); sim.DayLevel = settings.DayLampLevel.ToLowerInvariant();
        var server = new Uri(settings.Server);
        var core = debug ? null : new PilotCore(sim, server, airports, log: Log, visibleRadiusM: settings.VisibleRadiusM, offsetFor: settings.OffsetFor, saveOffset: (i, m) => { settings.SaveOffset(i, m); Log($"{i}: rows shifted {settings.OffsetFor(i):0.0} m (saved)."); });
        _window = new PilotWindow(core, debug ? "diagnostic mode" : server.ToString(), airports.Count);
        _window.Closed += (_, _) => { _cts.Cancel(); };
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d) d.MainWindow = _window;
        base.OnFrameworkInitializationCompleted();

        _ = Task.Run(async () =>
        {
            Log("RedBars pilot client. Keep this window open while you fly; close it to remove the lights.");
            PackageInstaller.EnsureInstalled(Log);
            Log(airports.Count == 0 ? $"No airport data found in {dataDir}." : $"{airports.Count} airports loaded: {string.Join(", ", airports.Keys.Order())}");
            if (core is not null) _ = SyncAirports(core, dataDir, server);
            if (await UpdateCheck.CheckAsync(server, _cts.Token) is { } hint) Log(hint);
            if (Environment.GetEnvironmentVariable("STOPBARS_LIGHT_TITLE") is { Length: > 0 } title) { sim.Title = title; Log($"Using object title {title} (STOPBARS_LIGHT_TITLE)."); }
            try
            {
                if (core is not null) await core.RunAsync(_cts.Token);
                else await Diagnostics(sim, airports, _cts.Token);
            }
            catch (Exception e) when (e is not OperationCanceledException) { Log($"Stopped: {e.Message}"); }
            finally { await sim.DisposeAsync(); }
        });
    }

    /// <summary>Airports that controllers created on the server after this program was built are downloaded (at start, then every 10 minutes).</summary>
    async Task SyncAirports(PilotCore core, string dataDir, Uri server)
    {
        while (!_cts.IsCancellationRequested)
        {
            foreach (var icao in await AirportSync.DownloadMissingAsync(dataDir, server, _cts.Token))
            {
                try { core.AddAirport(AirportData.LoadDirectory(dataDir)[icao]); Log($"New airport from the server: {icao}"); }
                catch (Exception e) when (e is IOException or System.Text.Json.JsonException or KeyNotFoundException) { Log($"Airport {icao} could not be read: {e.Message}"); }
            }
            try { await Task.Delay(TimeSpan.FromMinutes(10), _cts.Token); } catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Per-user autostart entry (HKCU Run, no admin rights); the client itself waits until the simulator is up.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    void ApplyAutostart(bool on)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            if (key is null) return;
            var exe = Environment.ProcessPath;
            if (on && exe is not null) { if (key.GetValue("RedBars") as string != $"\"{exe}\"") { key.SetValue("RedBars", $"\"{exe}\""); Log("Autostart with Windows enabled."); } }
            else if (key.GetValue("RedBars") is not null) { key.DeleteValue("RedBars"); Log("Autostart with Windows disabled."); }
            foreach (var old in new[] { "IvaoStopbars", "RedBar" }) if (key.GetValue(old) is not null) key.DeleteValue(old);   // entries of the pre-release names
        }
        catch (Exception e) { Log($"Autostart setting failed: {e.Message}"); }
    }

    async Task Diagnostics(MsfsSimulator sim, Dictionary<string, AirportData> airports, CancellationToken ct)
    {
        if (args.Any(a => a.StartsWith("--debug-here")))
        {
            // 4 lights 15 m north/east/south/west of the aircraft, independent of the airport data.
            Position? here = null;
            while (here is null && !ct.IsCancellationRequested) { here = await sim.GetPositionAsync(ct); await Task.Delay(500, ct); }
            if (args.Contains("--debug-here-plane"))
            {
                // Spawn copies of the user's own aircraft instead of lights: if visible, spawning works and the light model is the problem.
                sim.Title = await sim.GetAircraftTitleAsync(ct) ?? throw new InvalidOperationException("no aircraft title");
                Log($"Using aircraft title \"{sim.Title}\" instead of the light object.");
            }
            var dLat = 15 / 110540.0; var dLon = 15 / (111320.0 * Math.Cos(here!.Lat * Math.PI / 180));
            var bar = new StopbarGeometry("HERE", "-", 0, [new(here.Lat + dLat, here.Lon), new(here.Lat - dLat, here.Lon), new(here.Lat, here.Lon + dLon), new(here.Lat, here.Lon - dLon)]);
            Log($"DEBUG-HERE: 4 lights 15 m around the aircraft at {here.Lat:F5}, {here.Lon:F5}. Close the window to stop.");
            await PilotCore.DebugLoopAsync(sim, new AirportData("HERE", 1, [bar]), TimeSpan.FromSeconds(10), Log, ct);
            return;
        }
        var i = Array.IndexOf(args, "--debug");
        var icao = args.Length > i + 1 ? args[i + 1] : "EDDF";
        Log($"DEBUG mode, no server. Toggling all stopbars of {icao} every 10 s. Close the window to stop.");
        while (!ct.IsCancellationRequested)
        {
            try { await PilotCore.DebugLoopAsync(sim, airports[icao], TimeSpan.FromSeconds(10), Log, ct); }
            catch (Exception e) when (e is not OperationCanceledException) { Log($"Debug step failed (is the simulator running?): {e.Message}"); await Task.Delay(3000, ct); }
        }
    }
}
