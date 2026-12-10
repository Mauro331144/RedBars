using System.Runtime.InteropServices;
using SimConnect.NET;
using Stopbars.Pilot.Core;

namespace Stopbars.Pilot.Msfs;

/// <summary>
/// Reads the taxi points (incl. hold-short points) of the loaded airport via the SimConnect facility API. SimConnect.NET
/// does not expose the call, so the two native functions are imported directly; replies arrive via RawMessageReceived.
/// Read-only: nothing is extracted from the scenery files, the positions are only used for this session.
/// </summary>
static class FacilityReader
{
    [DllImport("SimConnect.dll", CharSet = CharSet.Ansi, EntryPoint = "SimConnect_AddToFacilityDefinition")]
    static extern int AddField(IntPtr h, uint defineId, string field);
    [DllImport("SimConnect.dll", CharSet = CharSet.Ansi, EntryPoint = "SimConnect_RequestFacilityData")]
    static extern int Request(IntPtr h, uint defineId, uint requestId, string icao, string region);

    const uint DefineId = 0xB0A00001;
    static uint _next = 0xB0A10000;
    static IntPtr _definedFor;
    static uint _useId = DefineId;

    static bool Define(SimConnectClient c, uint id, IEnumerable<string> fields, Action<string> log)
    {
        foreach (var f in fields)
            if (AddField(c.Handle, id, f) != 0) { log($"Facility definition rejected at '{f}'."); return false; }
        return true;
    }

    public static async Task<SceneryData?> ReadAsync(SimConnectClient c, string icao, Action<string> log, CancellationToken ct)
    {
        if (_definedFor != c.Handle)   // definitions belong to the connection
        {
            string[] points = ["OPEN AIRPORT", "LATITUDE", "LONGITUDE", "OPEN TAXI_POINT", "ORIENTATION", "BIAS_X", "BIAS_Z", "TYPE", "CLOSE TAXI_POINT"];
            string[] paths = ["OPEN TAXI_PATH", "START", "END", "WIDTH", "TYPE", "CLOSE TAXI_PATH"];
            // first try with the taxiway paths; if SimConnect rejects them, fall back to hold points only (own definition id)
            if (!Define(c, DefineId, [.. points, .. paths, "CLOSE AIRPORT"], log))
            {
                if (!Define(c, DefineId + 1, [.. points, "CLOSE AIRPORT"], log)) return null;
                _useId = DefineId + 1;
            }
            else _useId = DefineId;
            _definedFor = c.Handle;
        }
        var req = ++_next;
        var col = new HoldPointCollector(req);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void On(object? _, SimConnect.NET.Events.RawSimConnectMessageEventArgs e)
        {
            if (e.DataSize < 16) return;
            var buf = new byte[e.DataSize];
            Marshal.Copy(e.DataPointer, buf, 0, buf.Length);
            col.Feed(buf);
            if (col.Done) done.TrySetResult();
        }
        c.RawMessageReceived += On;
        try
        {
            var rc = Request(c.Handle, _useId, req, icao, "");
            if (rc != 0) { log($"Facility request for {icao} failed (0x{rc:X})."); return null; }
            await done.Task.WaitAsync(ct);
            var segments = col.Segments;
            log($"{icao}: scenery has {col.TaxiPoints} taxi points ({col.Points.Count} hold points) and {segments.Count} of {col.TaxiPaths} taxiway paths usable (path types seen: {col.PathTypeSummary}).");
            return new SceneryData(col.Points, segments);
        }
        finally { c.RawMessageReceived -= On; }
    }
}
