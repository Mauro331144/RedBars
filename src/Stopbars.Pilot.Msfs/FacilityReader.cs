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

    public static async Task<IReadOnlyList<HoldPoint>?> ReadAsync(SimConnectClient c, string icao, Action<string> log, CancellationToken ct)
    {
        if (_definedFor != c.Handle)   // definitions belong to the connection
        {
            foreach (var f in new[] { "OPEN AIRPORT", "LATITUDE", "LONGITUDE", "OPEN TAXI_POINT", "ORIENTATION", "BIAS_X", "BIAS_Z", "TYPE", "CLOSE TAXI_POINT", "CLOSE AIRPORT" })
                if (AddField(c.Handle, DefineId, f) != 0) { log($"Facility definition rejected at '{f}'."); return null; }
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
            var rc = Request(c.Handle, DefineId, req, icao, "");
            if (rc != 0) { log($"Facility request for {icao} failed (0x{rc:X})."); return null; }
            await done.Task.WaitAsync(ct);
            log($"{icao}: scenery has {col.TaxiPoints} taxi points, {col.Points.Count} of them hold points.");
            return col.Points;
        }
        finally { c.RawMessageReceived -= On; }
    }
}
