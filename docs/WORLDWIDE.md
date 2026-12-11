# Using RedBars at any airport in the world

## How placement works
1. **Stored data** (`data/airports/<ICAO>.json`): for every runway holding position a stopbar with its lamp positions, drafted from OpenStreetMap (free, ODbL). This gives a position everywhere OSM has the holding points mapped.
2. **Scenery hold points** (pilot client, MSFS): when you are on the ground at an airport the pilot client asks the simulator for the *loaded scenery's* own holding points (SimConnect facility API, read-only, nothing is stored or copied). Every stopbar is moved onto the nearest scenery hold point (max. 40 m). So the bars sit exactly where *your* scenery has its hold-short lines, whether default, freeware or payware, without reading any scenery files.
3. If the simulator cannot tell (or no hold point is near), the stored position is used. The pilot window shows which case applies ("12 of 14 stopbars placed on scenery hold points").

Because the bars are placed relative to the loaded scenery, local controllers and pilots decide themselves: whoever runs the controller / pilot program gets the bars, everyone else sees nothing.

## Adding an airport
**Automatically (normal case):** when a controller who is online on IVAO works at an airport that has no data yet, the controller program asks the server to build it from
OpenStreetMap ("Building the map ..."). This happens once, takes a few minutes, and then every controller and pilot gets the stored file. Airports without runway
holding positions in OSM cannot be built and are reported.

**In bulk (for the release):** `python tools/import_retry.py LOWW LSZH EGLL ...` (needs internet; retries while the free Overpass servers are busy; skips airports that have a file).
Then rebuild and deploy: `python tools/publish.py --linux-server --server <address>` and `python tools/deploy.py`.

## Controller side
The controller derives the airport from the Aurora callsign (`LOWW_TWR` -> LOWW). Any ICAO works as soon as its file exists on the server.

## Limits
- OSM quality varies; airports with unmapped holding positions need a manual file or an OSM edit (improving OSM helps everybody).
- Hold point reading needs MSFS (2020/2024). X-Plane uses the stored positions for now.
- Review a new airport against the AIP before real use: stopbars exist only at some holding positions.
