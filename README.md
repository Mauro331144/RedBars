# RedBars

Realistic runway stopbars for flight simulators, switched by real-time air traffic control.

RedBars shows the red lights of a runway stopbar in **Microsoft Flight Simulator 2024** (version 1). Support for MSFS 2020 and X-Plane 12 is experimental and not part of version 1. A controller switches them
from a small controller program that reads the callsign and airport from the controller client (IVAO Aurora). A server relays the state, so
every pilot who runs the pilot client sees the bars switch off and on live, at any airport in the world.

> **Training aid for flight simulation only.** Radio clearance always counts. Not for real-world aviation. RedBars is independent and not
> affiliated with, endorsed or sponsored by IVAO, Microsoft, Laminar Research or any other company named here.

## How it works

```
 Aurora (local 3rd-party interface) --> RedBars Controller --\
                                                              >-- RedBars Server (WebSocket) --> Pilot client / plugin --> simulator
 IVAO public online list (read only) -----------------------/
```

| Part | What it does | Folder |
|---|---|---|
| **Controller** | Reads callsign and airport from Aurora (127.0.0.1), logs in at the server, shows a map and a list of the airport's stopbars, switches them | `src/Stopbars.Controller*`, `src/Stopbars.Aurora` |
| **Server** | One room per airport, in memory. Checks controllers against IVAO's public online list, relights a released bar after 20 s, serves airport files, builds missing airports from OpenStreetMap | `src/Stopbars.Server` |
| **Pilot client (MSFS)** | Shows the bars near the aircraft (400 m): a dark fixture, plus a red light while the bar is on. Positions snap onto the loaded scenery's own hold-short points (read only through SimConnect, nothing stored) | `src/Stopbars.Pilot.*`, `msfs-package` |
| **Plugin (X-Plane 12, experimental)** | Same behaviour, runs inside X-Plane; not part of version 1 | `xplane-plugin` |
| **Airport data** | Runway holding positions, runways and taxiways drafted from OpenStreetMap | `data/airports` |

Rules the project keeps: it never connects to IVAO's network, never reverse-engineers IVAO software, never reads or stores data from payware
scenery, uses only free sources (OpenStreetMap, AIP for checking) and stores no personal data. Who may switch is decided by IVAO's public
online list: the callsign must be online, APP only without TWR/GND of that airport, CTR only without TWR/GND/APP.

## Using it
- Pilots: `docs/README-Pilot.txt` (MSFS 2024); `docs/README-XPlane.txt` (experimental)
- Controllers: `docs/README-Controller.txt`
- Hosting a server: `docs/README-Server.txt`, `docs/VPS-SETUP.md`, `docs/ENCRYPTION-SETUP.md`
- Which airports have stopbars: `docs/STOPBARS-EUROPE.md`; adding airports: `docs/WORLDWIDE.md`

## Building
Requirements: .NET 10 SDK; for the X-Plane plugin Visual Studio Build Tools 2022 and the X-Plane SDK 4.1.1 in `third_party/xplane-sdk`
(download from developer.x-plane.com, not included).

```
dotnet build                      # everything
dotnet test                       # all tests
python tools/publish.py --server wss://your.server/ws --linux-server   # zips in dist/
xplane-plugin\compile_here.cmd    # X-Plane plugin
```
Python 3 is used for the tools in `tools/` (standard library only).

## Contributing and security
Support: support@lineupandwait.de, or open a GitHub issue. Feature requests: featurerequest@lineupandwait.de. Issues and pull requests are welcome. Please read `SECURITY.md` before reporting a vulnerability. Data fixes are especially valuable: improving
OpenStreetMap helps every user of every tool that uses it.

## Licence
MIT, see `LICENSE`. Third-party components and the map data licence (ODbL) are listed in `THIRD-PARTY-NOTICES.txt`.
Map data (c) OpenStreetMap contributors.
