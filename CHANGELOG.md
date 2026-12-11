# Changelog

## 0.2.0 - first public test release (2026-12-11)
- Renamed to **RedBars**.
- Controller login through IVAO's public online list (TWR, GND, APP, CTR with priority TWR/GND > APP > CTR); no shared token in the packages.
- Airports can be created on demand from OpenStreetMap by an online controller and are then downloaded by every client automatically.
- Pilot client (MSFS 2024; MSFS 2020 not supported in this version): stopbars snap onto the loaded scenery's hold-short points; fixture plus red light; lamp direction and
  brightness by sun height (`lampHeadingOffset`, `lampBrightness`, `dayLampLevel`); autostart with Windows (`startWithWindows`); status window; log file.
- X-Plane 12 plugin (experimental, not part of this release): 400 m visibility, fixture plus light, status window, `wss://`, automatic airport download (not yet verified in X-Plane itself).
- Server: limits (connections, messages, creations, queue), security headers, atomic file writes, status dashboard, version endpoint, hardened systemd unit.
- 110+ automated tests, including malformed-input, abuse and importer tests.
- Hardening after an independent code review: JSON parser limits in the X-Plane plugin, validation of downloaded airport files, no lamp-less stopbars from odd OSM widths, all-or-nothing lamp spawning, no silent loop failures, rollback on failed server updates.
- Interface pass: status page with airport search, "controlled only" filter, legend, loading/empty/offline states and screen-reader labels; controller shows why it is empty and its stopbar tiles work with the keyboard; sensible minimum window sizes.
- Status page redesigned: airports grouped by country, lamp rows per airport, monospace ICAO and UTC times, light/dark, mobile layout.
- Airport data for 20+ airports in Germany and the European airports whose AIP states stopbars (`docs/STOPBARS-EUROPE.md`).

## 0.1.0 - internal prototype
- Server, controller and MSFS 2024 pilot client, German airports, first X-Plane plugin.
