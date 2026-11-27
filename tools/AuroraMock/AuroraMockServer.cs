using System.Net;
using System.Net.Sockets;
using System.Text;

/// <summary>Fake of Aurora's 3rd-party TCP interface for tests. Not a reverse-engineered implementation: only follows the public wiki.</summary>
public sealed class AuroraMockServer : IDisposable
{
    readonly TcpListener _listener;
    readonly List<TcpClient> _clients = [];
    readonly CancellationTokenSource _cts = new();

    public string Callsign { get; set; } = "EDDF_TWR";
    public string[] ControlledAirports { get; set; } = ["EDDF"];
    // Real format (observed): per airport ICAO; departure runways (":" separated); arrival runways
    public string[] Runways { get; set; } = ["EDDF", "25C:18", "25R:25L"];
    /// <summary>Return a raw line to override the reply, or null for the normal one. Return "" to stay silent.</summary>
    public Func<string, string?>? Override { get; set; }
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public AuroraMockServer(int port = 0) => _listener = new(IPAddress.Loopback, port);

    public AuroraMockServer Start()
    {
        _listener.Start();
        _ = AcceptLoop();
        return this;
    }

    /// <summary>Closes all open client connections but keeps listening (simulates an Aurora hiccup).</summary>
    public void DropConnections()
    {
        lock (_clients) { foreach (var c in _clients) c.Dispose(); _clients.Clear(); }
    }

    async Task AcceptLoop()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var c = await _listener.AcceptTcpClientAsync(_cts.Token);
                lock (_clients) _clients.Add(c);
                _ = Serve(c);
            }
        }
        catch (Exception) when (_cts.IsCancellationRequested) { }
    }

    async Task Serve(TcpClient c)
    {
        try
        {
            var s = c.GetStream();
            var rd = new StreamReader(s, Encoding.ASCII);
            while (await rd.ReadLineAsync(_cts.Token) is { } line)
            {
                var reply = Override?.Invoke(line) ?? Reply(line);
                if (reply.Length == 0) continue;
                await s.WriteAsync(Encoding.ASCII.GetBytes(reply + "\r\n"), _cts.Token);
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException or SocketException) { }
    }

    string Reply(string line)
    {
        var cmd = line.TrimStart('#').Split(';')[0];
        return cmd switch
        {
            "CONN" => $"#CONN;{Callsign}",
            "CTRL" => "#CTRL;" + string.Join(';', ControlledAirports) + ";",   // real Aurora ends lists with ";"
            "CTRLRWY" => "#CTRLRWY;" + string.Join(';', Runways) + ";",
            _ => $"@ERR;UNKNOWN COMMAND {cmd}",
        };
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
        DropConnections();
    }
}
