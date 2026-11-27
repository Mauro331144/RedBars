using System.Text.Json;

namespace Stopbars.Server;

/// <summary>
/// Which ATC positions are online on IVAO, from IVAO's public tracker API (read only, no login, polled every 30 s).
/// Only callsigns are kept, in memory. Get() is null while the list is unknown or older than 3 minutes.
/// </summary>
public sealed class IvaoOnline
{
    sealed record Snapshot(IReadOnlySet<string> Callsigns, DateTime At);

    const string Url = "https://api.ivao.aero/v2/tracker/whazzup";
    readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };
    volatile Snapshot? _snap;

    public IvaoOnline() => _http.DefaultRequestHeaders.UserAgent.ParseAdd("redbar-server");

    public IReadOnlySet<string>? Get() => _snap is { } s && DateTime.UtcNow - s.At < TimeSpan.FromMinutes(3) ? s.Callsigns : null;

    public async Task RunAsync(Action onUpdated, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var stream = await _http.GetStreamAsync(Url, ct);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
                var set = doc.RootElement.GetProperty("clients").GetProperty("atcs").EnumerateArray()
                    .Select(a => a.GetProperty("callsign").GetString()?.ToUpperInvariant()).OfType<string>().ToHashSet();
                _snap = new Snapshot(set, DateTime.UtcNow);
                onUpdated();
            }
            catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                Console.WriteLine($"IVAO online list not available: {e.Message}");
            }
            catch (OperationCanceledException) { return; }
            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { return; }
        }
    }
}
