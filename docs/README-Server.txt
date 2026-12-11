RedBars - Server (for the host)
===============================

Runs the stopbar rooms (one per airport), checks controllers against IVAO's public online list, serves airport files and builds missing
airports from OpenStreetMap. Setup on a Linux VPS with HTTPS: docs/VPS-SETUP.md and docs/ENCRYPTION-SETUP.md in the repository.

Settings: stopbars-server.json next to the program
  url                    listen address (behind Caddy: http://127.0.0.1:5080)
  controllerToken        test token for the server owner only (empty = none); normal controllers do not need it
  graceSeconds           how long an airport stays lit after its controller disconnects
  relightSeconds         a released stopbar switches on again after this time (0 = never)
  ivaoCheck              true = controllers must be online on IVAO (public list); keep it true in operation
  createAirports         true = online controllers may have the server build a missing airport from OpenStreetMap
  generatedDir           where created airports are stored (kept across updates)
  latestClientVersion    clients older than this show an update hint; downloadUrl is shown with it

Pages: /  status dashboard, /api/status, /api/airports, /api/version.
The server stores no personal data. Callsigns exist only in memory while connected.
Support: support@lineupandwait.de or GitHub Issues (https://github.com/Mauro331144/RedBars/issues). Please attach the program's log file. Feature requests: featurerequest@lineupandwait.de.
