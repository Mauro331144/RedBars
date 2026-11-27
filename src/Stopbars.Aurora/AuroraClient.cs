using System.Net.Sockets;

namespace Stopbars.Aurora;

/// <summary>Aurora answered with an error packet ('$' prefix or '@ERR') or something unparseable.</summary>
public sealed class AuroraException(string message) : Exception(message);

/// <summary>Reply packet without the leading '#'. <see cref="Fields"/> excludes the command name.</summary>
public sealed record AuroraReply(string Command, string[] Fields);

/// <summary>Active runways of one controlled airport as reported by Aurora (#CTRLRWY).</summary>
public sealed record RunwayConfig(string Airport, string[] Departures, string[] Arrivals);

/// <summary>
/// Client for the documented Aurora 3rd-party TCP interface (localhost:1130, ASCII, CR/LF).
/// One request at a time; replies are matched by order, not by command name, because the
/// documentation is inconsistent (e.g. #CONN is documented to answer "#CTRL;CALLSIGN").
/// A broken or silent connection is dropped and re-established on the next attempt.
/// </summary>
public sealed class AuroraClient(string host = "127.0.0.1", int port = 1130, TimeSpan? timeout = null) : IAsyncDisposable
{
    const int Attempts = 3;
    readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(3);
    readonly SemaphoreSlim _gate = new(1);
    TcpClient? _tcp;
    StreamReader? _reader;
    StreamWriter? _writer;

    public async Task<AuroraReply> RequestAsync(string command, string[]? args = null, CancellationToken ct = default)
    {
        args ??= [];
        if (args.Any(a => a.Contains(';') || a.Contains('\n') || a.Contains('\r')))
            throw new ArgumentException("Arguments must not contain ';' or line breaks.", nameof(args));
        var line = "#" + string.Join(';', args.Prepend(command));

        await _gate.WaitAsync(ct);
        try
        {
            Exception? last = null;
            for (var i = 0; i < Attempts; i++)
            {
                try
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    cts.CancelAfter(_timeout);
                    await EnsureConnectedAsync(cts.Token);
                    await _writer!.WriteAsync(line + "\r\n");
                    await _writer.FlushAsync(cts.Token);
                    return Parse(await ReadReplyAsync(cts.Token));
                }
                catch (Exception e) when (e is IOException or SocketException or OperationCanceledException && !ct.IsCancellationRequested)
                {
                    Drop(); // a timed-out stream would be out of sync, so never reuse it
                    last = e;
                    if (i < Attempts - 1) await Task.Delay(200, ct);
                }
            }
            throw new IOException($"Aurora at {host}:{port} not reachable.", last);
        }
        finally { _gate.Release(); }
    }

    public async Task<string> GetCallsignAsync(CancellationToken ct = default)
    {
        var r = await RequestAsync("CONN", ct: ct);
        return r.Fields.LastOrDefault() is { Length: > 0 } c ? c : throw new AuroraException("Empty callsign in reply.");
    }

    public async Task<string[]> GetControlledAirportsAsync(CancellationToken ct = default) =>
        (await RequestAsync("CTRL", ct: ct)).Fields;

    /// <summary>
    /// Format seen from a real Aurora: "#CTRLRWY;EDDF;25C:18;25R:25L;ETOU;25;25;" = per airport: ICAO; departure runways
    /// (separated by ':'); arrival runways. Groups that do not fit this pattern are ignored.
    /// </summary>
    public async Task<List<RunwayConfig>> GetRunwayConfigsAsync(CancellationToken ct = default)
    {
        var f = (await RequestAsync("CTRLRWY", ct: ct)).Fields;
        var result = new List<RunwayConfig>();
        for (var i = 0; i + 2 < f.Length; i += 3)
            result.Add(new RunwayConfig(f[i], f[i + 1].Split(':', StringSplitOptions.RemoveEmptyEntries), f[i + 2].Split(':', StringSplitOptions.RemoveEmptyEntries)));
        return result;
    }

    static AuroraReply Parse(string line)
    {
        if (line.StartsWith('$') || line.StartsWith("@ERR", StringComparison.OrdinalIgnoreCase))
            throw new AuroraException($"Aurora error: {line}");
        if (!line.StartsWith('#'))
            throw new AuroraException($"Unexpected reply: {line}");
        var f = line[1..].Split(';');
        var fields = f[1..];
        var n = fields.Length;
        while (n > 0 && fields[n - 1].Length == 0) n--;      // Aurora ends its lists with a ';', i.e. an empty last field
        return new AuroraReply(f[0], fields[..n]);
    }

    async Task<string> ReadReplyAsync(CancellationToken ct)
    {
        while (true)
        {
            var l = await _reader!.ReadLineAsync(ct) ?? throw new IOException("Connection closed by Aurora.");
            if (l.Length > 0) return l;
        }
    }

    async Task EnsureConnectedAsync(CancellationToken ct)
    {
        if (_tcp is { Connected: true }) return;
        Drop();
        var tcp = new TcpClient();
        await tcp.ConnectAsync(host, port, ct);
        var s = tcp.GetStream();
        (_tcp, _reader, _writer) = (tcp, new StreamReader(s, System.Text.Encoding.ASCII), new StreamWriter(s, System.Text.Encoding.ASCII));
    }

    void Drop()
    {
        _tcp?.Dispose();
        _tcp = null;
    }

    public ValueTask DisposeAsync() { Drop(); return ValueTask.CompletedTask; }
}
