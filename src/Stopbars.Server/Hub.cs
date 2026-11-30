using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Stopbars.Protocol;

namespace Stopbars.Server;

public sealed record ServerOptions(string ControllerToken, TimeSpan Grace, IReadOnlyDictionary<string, string[]> Airports)
{
    /// <summary>
    /// A released stopbar switches itself on again after this time (zero = never). In real operation the bar is relit when the
    /// aircraft has passed a sensor behind it, with a timer as fallback; this is the timer. Passing detection comes later.
    /// </summary>
    public TimeSpan RelightAfter { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Callsigns of ATC currently online on IVAO (upper case), or null if unknown. APP and CTR may only take over an airport while
    /// this list shows them online and no more local position (TWR/GND, for CTR also APP) of that airport. Unknown = they may not.
    /// </summary>
    public Func<IReadOnlySet<string>?> OnlineAtc { get; init; } = () => null;

    /// <summary>Folder for airports created on request from OpenStreetMap (kept across updates); empty = creating airports is off.</summary>
    public string GeneratedDir { get; init; } = "";
    /// <summary>Folders searched for airport files, in addition to GeneratedDir.</summary>
    public IReadOnlyList<string> AirportDirs { get; init; } = [];
    public string LatestClientVersion { get; init; } = "0.2.0";
    public string DownloadUrl { get; init; } = "";
    /// <summary>Builds a new airport (default: OpenStreetMap import). Replaced in tests.</summary>
    public Func<string, CancellationToken, Task<OsmImporter.Result>>? CreateAirport { get; init; }
}

/// <summary>One connected peer. Outgoing messages are queued so broadcasting never blocks on a slow socket.</summary>
public sealed class Client
{
    // Bounded: a client that does not read cannot make the server run out of memory; on overflow it is disconnected (see ServeSocket).
    readonly Channel<string> _out = Channel.CreateBounded<string>(new BoundedChannelOptions(2000) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true });
    internal string? Airport;       // subscribed or controlled airport
    internal bool IsController;
    internal string Callsign = "";
    internal bool Bypass;           // logged in with the server owner's test token (no IVAO check)
    public ChannelReader<string> Outgoing => _out.Reader;
    public void Send(Message m) { if (!_out.Writer.TryWrite(Codec.Serialize(m))) _out.Writer.TryComplete(); }
    public void Complete() => _out.Writer.TryComplete();
}

/// <summary>
/// Single source of truth for stopbar state, in memory, one room per airport.
/// ponytail: one global lock; shard per airport (or move state to Redis) when load demands it.
/// </summary>
public sealed partial class Hub(ServerOptions opt)
{
    sealed class Room(string[] ids)
    {
        public readonly string[] Ids = ids;
        public readonly HashSet<string> Released = [];   // bars the controller switched off
        public readonly HashSet<Client> Members = [], Controllers = [];
        public bool Online;
        public long Seq;
        public CancellationTokenSource? Grace;
        public readonly Dictionary<string, CancellationTokenSource> Relight = [];   // pending automatic relights per bar
    }

    [GeneratedRegex(@"^[A-Z]{4}_(?:[A-Z0-9]+_)*(TWR|GND|APP|CTR)$")]
    private static partial Regex ControllerCallsign();

    /// <summary>0 = tower/ground (local), 1 = approach, 2 = centre. A lower rank online takes the airport from a higher one.</summary>
    static int Rank(string callsign) => callsign.EndsWith("_APP") ? 1 : callsign.EndsWith("_CTR") ? 2 : 0;

    /// <summary>
    /// May this callsign control the airport right now? The callsign must be online on IVAO (public list); APP only if no TWR/GND of the
    /// airport is online, CTR only if neither TWR/GND nor APP is. bypassList (test token, set by the server owner) skips the IVAO checks.
    /// </summary>
    public bool MayControl(string callsign, string icao, bool bypassList = false)
    {
        if (!ControllerCallsign().IsMatch(callsign)) return false;
        var rank = Rank(callsign);
        if (rank == 2 ? callsign[..2] != icao[..2] : !callsign.StartsWith(icao + "_")) return false;   // CTR: same country prefix (EDMM_CTR for EDDM)
        if (bypassList) return true;
        var online = opt.OnlineAtc();
        return online is not null && online.Contains(callsign)
            && !online.Any(o => o.StartsWith(icao + "_") && ControllerCallsign().IsMatch(o) && Rank(o) < rank);
    }

    /// <summary>Anyone who may control at least one airport right now (used to allow creating a missing airport).</summary>
    public bool IsOnlineController(string callsign) =>
        ControllerCallsign().IsMatch(callsign.ToUpperInvariant()) && opt.OnlineAtc() is { } online && online.Contains(callsign.ToUpperInvariant());

    /// <summary>Called periodically: controllers lose the airport as soon as IVAO no longer lists them or a more local position shows up.</summary>
    public void Reevaluate()
    {
        var listKnown = opt.OnlineAtc() is not null;     // IVAO list unreachable: keep everybody rather than switching the airport off
        lock (_lock)
            foreach (var (icao, r) in _rooms)
            {
                if (listKnown)
                    foreach (var c in r.Controllers.Where(c => !c.Bypass && !MayControl(c.Callsign, icao)).ToList())
                        Demote(c, icao, r);
                if (r.Online && r.Controllers.Count == 0 && r.Grace is null or { IsCancellationRequested: true }) StartGrace(icao, r);
            }
    }

    void Demote(Client c, string icao, Room r)
    {
        r.Controllers.Remove(c);
        c.IsController = false;
        c.Send(Err(icao, "handover", "A more local ATC position is online (or IVAO no longer lists you). Control handed over."));
    }

    void StartGrace(string icao, Room r)
    {
        var cts = r.Grace = new CancellationTokenSource();
        _ = Task.Delay(opt.Grace, cts.Token).ContinueWith(t =>
        {
            if (t.IsCanceled) return;
            lock (_lock) { if (r.Controllers.Count == 0) GoDark(icao, r); }
        });
    }

    readonly object _lock = new();
    readonly Dictionary<string, Room> _rooms = opt.Airports.ToDictionary(a => a.Key.ToUpperInvariant(), a => new Room(a.Value));

    public void Handle(Client c, Message m)
    {
        lock (_lock)
        {
            var icao = m.Airport.ToUpperInvariant();
            switch (m)
            {
                case Hello: break;
                case Subscribe when Find(c, icao) is { } r: Join(c, icao, r, controller: false); break;
                case Auth a when Find(c, icao) is { } r: Authenticate(c, a, icao, r); break;
                case SetStopbar s when Find(c, icao) is { } r: Switch(c, s, icao, r); break;
                case Subscribe or Auth or SetStopbar: break; // Room() already replied with an error
                default: c.Send(Err(icao, "unexpected_message", $"Clients must not send {m.GetType().Name}.")); break;
            }
        }
    }

    /// <summary>Makes a newly created airport known to the server (existing airports are left alone).</summary>
    public void AddAirport(string icao, string[] ids)
    {
        lock (_lock) _rooms.TryAdd(icao.ToUpperInvariant(), new Room(ids));
    }

    public sealed record AirportStatus(string Icao, bool ControllerOnline, int Pilots, int Total, int On, int Released);

    /// <summary>Anonymous overview for the dashboard: no callsigns, no tokens.</summary>
    public List<AirportStatus> Status()
    {
        lock (_lock)
            return _rooms.OrderBy(x => x.Key).Select(x =>
            {
                var r = x.Value;
                var on = r.Ids.Count(id => Effective(r, id) == StopbarState.On);
                return new AirportStatus(x.Key, r.Online, r.Members.Count - r.Controllers.Count, r.Ids.Length, on, r.Ids.Length - on);
            }).ToList();
    }

    public void Disconnect(Client c)
    {
        lock (_lock)
        {
            if (c.Airport is null || !_rooms.TryGetValue(c.Airport, out var r)) return;
            r.Members.Remove(c);
            if (!r.Controllers.Remove(c) || r.Controllers.Count > 0) return;
            StartGrace(c.Airport, r);
        }
    }

    Room? Find(Client c, string icao)
    {
        if (_rooms.TryGetValue(icao, out var r)) return r;
        c.Send(Err(icao, "unknown_airport", "No stopbar data for this airport."));
        return null;
    }

    void Authenticate(Client c, Auth a, string icao, Room r)
    {
        var bypass = opt.ControllerToken.Length > 0
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a.Token), Encoding.UTF8.GetBytes(opt.ControllerToken));
        if (!MayControl(a.Callsign.ToUpperInvariant(), icao, bypass))
        {
            c.Send(Err(icao, "unauthorized", "This callsign is not online on IVAO, or may not control this airport now (APP only without TWR/GND online, CTR only without TWR/GND/APP)."));
            return;
        }

        c.Callsign = a.Callsign.ToUpperInvariant(); c.Bypass = bypass;
        if (Rank(c.Callsign) == 0)   // tower/ground takes over from approach/centre
            foreach (var other in r.Controllers.Where(o => Rank(o.Callsign) > 0).ToList()) Demote(other, icao, r);
        r.Grace?.Cancel();
        if (!r.Online)
        {
            r.Online = true;
            r.Released.Clear();   // controller appears: everything red
            Broadcast(r, icao, new ControllerStatus(true));
            foreach (var id in r.Ids) Broadcast(r, icao, new StopbarStateChanged(id, StopbarState.On, ++r.Seq));
        }
        Join(c, icao, r, controller: true);
    }

    void Join(Client c, string icao, Room r, bool controller)
    {
        if (c.Airport is not null && c.Airport != icao) { Disconnect(c); c.IsController = false; }
        c.Airport = icao;
        c.IsController |= controller;
        r.Members.Add(c);
        if (controller) r.Controllers.Add(c);
        c.Send(new Snapshot(1, r.Seq, r.Ids.Select(id => new StopbarEntry(id, Effective(r, id))).ToList()) { Airport = icao });
        c.Send(new ControllerStatus(r.Online) { Airport = icao });
    }

    void Switch(Client c, SetStopbar s, string icao, Room r)
    {
        if (!c.IsController || c.Airport != icao || !r.Controllers.Contains(c))
        { c.Send(Err(icao, "unauthorized", "Only an authenticated controller of this airport may switch stopbars.")); return; }
        if (!r.Ids.Contains(s.StopbarId))
        { c.Send(Err(icao, "unknown_stopbar", $"Unknown stopbar {s.StopbarId}.")); return; }
        if (s.State is not (StopbarState.On or StopbarState.Off))   // JSON numbers are accepted as enum values: never broadcast an undefined state
        { c.Send(Err(icao, "bad_message", "State must be \"on\" or \"off\".")); return; }
        if (Effective(r, s.StopbarId) == s.State) return;
        if (s.State == StopbarState.Off) { r.Released.Add(s.StopbarId); ScheduleRelight(icao, r, s.StopbarId); }
        else { r.Released.Remove(s.StopbarId); CancelRelight(r, s.StopbarId); }
        Broadcast(r, icao, new StopbarStateChanged(s.StopbarId, s.State, ++r.Seq));
    }

    void ScheduleRelight(string icao, Room r, string id)
    {
        CancelRelight(r, id);
        if (opt.RelightAfter <= TimeSpan.Zero) return;
        var cts = r.Relight[id] = new CancellationTokenSource();
        _ = Task.Delay(opt.RelightAfter, cts.Token).ContinueWith(t =>
        {
            if (t.IsCanceled) return;
            lock (_lock)
            {
                if (!r.Online || !r.Released.Remove(id)) return;
                r.Relight.Remove(id);
                Broadcast(r, icao, new StopbarStateChanged(id, StopbarState.On, ++r.Seq));
            }
        });
    }

    static void CancelRelight(Room r, string id)
    {
        if (r.Relight.Remove(id, out var c)) c.Cancel();
    }

    void GoDark(string icao, Room r)
    {
        foreach (var id in r.Relight.Keys.ToList()) CancelRelight(r, id);
        r.Online = false;
        var lit = r.Ids.Where(id => !r.Released.Contains(id)).ToList();
        r.Released.Clear();
        Broadcast(r, icao, new ControllerStatus(false));
        foreach (var id in lit) Broadcast(r, icao, new StopbarStateChanged(id, StopbarState.Off, ++r.Seq));
    }

    static StopbarState Effective(Room r, string id) =>
        r.Online && !r.Released.Contains(id) ? StopbarState.On : StopbarState.Off;

    static void Broadcast(Room r, string icao, Message m)
    {
        m = m with { Airport = icao };
        foreach (var c in r.Members) c.Send(m);
    }

    static ErrorMessage Err(string icao, string code, string text) => new(code, text) { Airport = icao };
}
