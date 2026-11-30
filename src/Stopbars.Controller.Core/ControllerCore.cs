using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Stopbars.Aurora;
using Stopbars.Protocol;

namespace Stopbars.Controller.Core;

public static class CallsignRule
{
    /// <summary>
    /// EDDF_TWR / EDDF_GND / EDDF_APP (also EDDF_N_TWR style) or a centre position EDMM_CTR for airports of the same country prefix;
    /// the airport must be in Aurora's #CTRL list. Whether APP/CTR may really take over (no tower online) is decided by the server.
    /// </summary>
    public static bool CanSwitch(string? callsign, string airport, IEnumerable<string> controlled) =>
        callsign is not null
        && (callsign.EndsWith("_CTR", StringComparison.OrdinalIgnoreCase)
            ? callsign.StartsWith(airport[..2], StringComparison.OrdinalIgnoreCase)
            : callsign.StartsWith(airport + "_", StringComparison.OrdinalIgnoreCase)
              && new[] { "_TWR", "_GND", "_APP" }.Any(s => callsign.EndsWith(s, StringComparison.OrdinalIgnoreCase)))
        && controlled.Contains(airport, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// UI-independent controller logic: reads callsign/airports from Aurora, logs in at the stopbar server
/// while the callsign qualifies, mirrors the server state, and sends switch commands.
/// </summary>
public sealed class ControllerCore(AuroraClient aurora, Uri server, string token, string? fixedAirport = null, TimeSpan? poll = null)
{
    readonly TimeSpan _poll = poll ?? TimeSpan.FromSeconds(2);
    readonly object _lock = new();
    readonly SemaphoreSlim _sendGate = new(1);
    Dictionary<string, StopbarState> _bars = [];
    string[] _controlled = [];
    long _seq;
    readonly Dictionary<string, DateTime> _releasedAt = [];   // when each released bar was switched off (local clock, for the UI countdown)
    ClientWebSocket? _ws;
    CancellationTokenSource? _session;

    public event Action? Changed;

    public string? Callsign { get; private set; }
    public bool AuroraConnected { get; private set; }
    public bool ServerConnected { get; private set; }
    public bool LoggedIn { get; private set; }
    public bool ControllerOnline { get; private set; }
    public string? LastError { get; private set; }
    /// <summary>Non-urgent hint for the user, for example that a newer version exists.</summary>
    public string? Notice { get; set; }
    /// <summary>Set while the program prepares something slow (for example building an airport map); null otherwise.</summary>
    public string? Busy { get; private set; }
    /// <summary>Raised after a Provision succeeded, so the UI reloads the airport data.</summary>
    public int DataRevision { get; private set; }
    /// <summary>Called before logging in at an airport: makes sure its data exists (local, downloaded or created). Returns null if fine, else the reason.</summary>
    public Func<string, string, CancellationToken, Action<string>, Task<string?>>? Provision { get; set; }

    /// <summary>The airport this controller works at: given explicitly, otherwise the first four letters of the Aurora callsign (EDDF_TWR -> EDDF).</summary>
    public string? Airport => fixedAirport ?? (Callsign is { Length: > 5 } c && c[4] == '_' && c[..4].All(char.IsLetter) ? AirportFor(c) : null);

    /// <summary>Which airports have stopbar data (set by the program); a centre callsign picks the first of its controlled airports with data.</summary>
    public Func<string, bool> HasData { get; set; } = _ => true;

    string? AirportFor(string callsign) => callsign.EndsWith("_CTR", StringComparison.OrdinalIgnoreCase)
        ? _controlled.Where(a => a.Length == 4 && a.StartsWith(callsign[..2], StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(a => HasData(a)).FirstOrDefault()?.ToUpperInvariant()   // prefer airports we already have a map for
        : callsign[..4].ToUpperInvariant();

    public bool Eligible => AuroraConnected && Airport is { } a && CallsignRule.CanSwitch(Callsign, a, _controlled);
    public bool CanSwitch => Eligible && LoggedIn;

    /// <summary>How long a bar has been released, or null if it is on (or the release time is unknown).</summary>
    public TimeSpan? ReleasedFor(string id) { lock (_lock) return _releasedAt.TryGetValue(id, out var t) ? DateTime.UtcNow - t : null; }

    public IReadOnlyDictionary<string, StopbarState> Stopbars { get { lock (_lock) return new Dictionary<string, StopbarState>(_bars); } }

    public Task RunAsync(CancellationToken ct) => Task.WhenAll(AuroraLoop(ct), ServerLoop(ct));

    public async Task<bool> SetStopbarAsync(string id, StopbarState state)
    {
        if (!CanSwitch || _ws is not { State: WebSocketState.Open } ws) return false;
        await Send(ws, new SetStopbar(id, state) { Airport = Airport! });
        return true;
    }

    async Task AuroraLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            string? callsign = null; string[] controlled = [];
            try
            {
                callsign = await aurora.GetCallsignAsync(ct);
                controlled = await aurora.GetControlledAirportsAsync(ct);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) { LastError = e.Message; }   // any failure: keep polling, never end this loop silently

            var changed = callsign != Callsign;
            _controlled = controlled;
            AuroraConnected = callsign is not null;
            Callsign = callsign;
            if (changed) { try { _session?.Cancel(); } catch (ObjectDisposedException) { } } // re-login with the new callsign (or log out); the old session may already be disposed
            Changed?.Invoke();
            try { await Task.Delay(_poll, ct); } catch (OperationCanceledException) { return; }
        }
    }

    async Task ServerLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            if (Eligible)
            {
                var airport = Airport!;      // a callsign change cancels the session, so this stays valid while it runs
                using var ws = new ClientWebSocket();
                using var session = _session = CancellationTokenSource.CreateLinkedTokenSource(ct);
                try
                {
                    if (Provision is not null)
                    {
                        var problem = await Provision(airport, Callsign ?? "", session.Token, m => { Busy = m; Changed?.Invoke(); });
                        Busy = null;
                        if (problem is not null) { LastError = problem; Changed?.Invoke(); await Task.Delay(TimeSpan.FromSeconds(20), session.Token); continue; }
                        DataRevision++;
                    }
                    await ws.ConnectAsync(server, session.Token);
                    _ws = ws; ServerConnected = true; Changed?.Invoke();
                    await Send(ws, new Hello(Role.Controller, AppInfo.Version) { Airport = airport });
                    await Send(ws, new Auth(token, Callsign!) { Airport = airport });
                    await ReceiveLoop(ws, session.Token);
                }
                catch (Exception e) { LastError ??= e.Message; }   // any failure ends this session only; the loop reconnects on the next poll
                finally
                {
                    _ws = null; ServerConnected = LoggedIn = ControllerOnline = false;
                    lock (_lock) _bars = [];
                    Changed?.Invoke();
                }
            }
            try { await Task.Delay(_poll, ct); } catch (OperationCanceledException) { return; }
        }
    }

    async Task ReceiveLoop(ClientWebSocket ws, CancellationToken ct)
    {
        var buf = new byte[256 * 1024];
        while (ws.State == WebSocketState.Open)
        {
            var n = 0;
            ValueWebSocketReceiveResult r;
            do { r = await ws.ReceiveAsync(buf.AsMemory(n), ct); n += r.Count; }
            while (!r.EndOfMessage && r.MessageType != WebSocketMessageType.Close && n < buf.Length);
            if (r.MessageType == WebSocketMessageType.Close) return;
            if (!r.EndOfMessage) throw new InvalidDataException("Server message too large.");   // never parse a truncated message
            try { Apply(Codec.Deserialize(Encoding.UTF8.GetString(buf, 0, n))); }
            catch (JsonException e) { LastError = e.Message; }
        }
    }

    void Apply(Message m)
    {
        lock (_lock)
        {
            switch (m)
            {
                case Snapshot s:
                    _bars = s.Stopbars.ToDictionary(b => b.Id, b => b.State);
                    _seq = s.Seq; LoggedIn = true; LastError = null;
                    _releasedAt.Clear();
                    foreach (var b in s.Stopbars.Where(b => b.State == StopbarState.Off)) _releasedAt[b.Id] = DateTime.UtcNow;
                    break;
                case StopbarStateChanged c when c.Seq > _seq:   // drop stale messages
                    _bars[c.StopbarId] = c.State; _seq = c.Seq;
                    if (c.State == StopbarState.Off) _releasedAt.TryAdd(c.StopbarId, DateTime.UtcNow); else _releasedAt.Remove(c.StopbarId);
                    break;
                case ControllerStatus cs: ControllerOnline = cs.Online; break;
                case ErrorMessage e: LastError = $"{e.Code}: {e.Text}"; break;
            }
        }
        Changed?.Invoke();
    }

    async Task Send(ClientWebSocket ws, Message m)
    {
        await _sendGate.WaitAsync();
        try { await ws.SendAsync(Encoding.UTF8.GetBytes(Codec.Serialize(m)), WebSocketMessageType.Text, true, CancellationToken.None); }
        finally { _sendGate.Release(); }
    }
}
