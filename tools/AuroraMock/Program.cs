// Usage: AuroraMock [port] [callsign]   e.g. AuroraMock 1130 EDDM_TWR  (the controlled airport is taken from the callsign)
var port = args.Length > 0 ? int.Parse(args[0]) : 1130;
var callsign = args.Length > 1 ? args[1].ToUpperInvariant() : "EDDF_TWR";
var icao = callsign[..4];
using var mock = new AuroraMockServer(port) { Callsign = callsign, ControlledAirports = [icao], Runways = [icao] }.Start();
Console.WriteLine($"Aurora mock listening on 127.0.0.1:{mock.Port} as {mock.Callsign} (airport {icao}). Start the Stopbars Controller now. Ctrl+C or close this window to stop.");
await Task.Delay(Timeout.Infinite);
