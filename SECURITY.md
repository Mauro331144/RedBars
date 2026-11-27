# Security

## Reporting a vulnerability
Please do not open a public issue for a security problem. Use GitHub's private "Report a vulnerability" (Security tab) once the repository is
public, or the contact given in the project's README. Include what you found, how to reproduce it and the version (`RedBar-Pilot.log` shows it).
You will get an answer within a few days; fixes ship as a new release with a note in `CHANGELOG.md`.

## What the system trusts, and what it does not
- **Server -> clients:** clients accept only airport files whose ICAO matches the request, limited to four capital ASCII letters (no path can be
  chosen by a server), at most 8 MB, valid JSON. Messages that do not parse are dropped.
- **Clients -> server:** every message is size-limited (16 KB) and rate-limited (50 per second per connection); malformed input is answered with
  an error, never a crash. Connections per address and airport creations per address are limited; the outgoing queue per client is bounded and a
  client that does not read is disconnected.
- **Who may switch stopbars:** a callsign must be online in IVAO's public tracker list (checked at login and every 30 s afterwards). The list shows
  callsigns, not people: someone who knows an online callsign could log in as that controller. The effect is limited to the simulation (stopbars
  in a flight simulator); there is no account, no password and no personal data to steal. A separate test token exists for the server owner only,
  is never put into distributed packages and is compared in constant time.
- **Airport creation:** only for online controllers, one import at a time, ICAO strictly validated before any query is built, results written
  atomically.
- **Transport:** use `wss://` (HTTPS) in operation, see `docs/ENCRYPTION-SETUP.md`. The server answers with `nosniff`, a restrictive Content-Security-Policy and
  no server banner. The systemd unit in `deploy/redbar.service` runs it unprivileged with a read-only file system except its own folder.
- **Data:** the server keeps stopbar state and callsigns in memory only. Nothing personal is written to disk; clients write only airport files and a
  local log file next to the program.
- **Simulators:** the pilot client reads simulator state (position, time) and hold-short points of the loaded scenery through SimConnect, read only.
  It does not read or copy scenery files.

## Supply chain
Dependencies are few (Avalonia, SimConnect.NET, the .NET runtime, the X-Plane SDK for the plugin). `dotnet list package --vulnerable` reports none at
release time; run it before every release. Releases are built from this repository with `tools/publish.py`. Programs are not code-signed yet.
