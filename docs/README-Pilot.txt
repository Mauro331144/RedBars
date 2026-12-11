RedBars - Pilot client for Microsoft Flight Simulator 2024
================================================

What it does
  Shows the red runway stopbars in the simulator and switches them off and on as the air traffic controller (TWR, GND, APP or CTR)
  releases them. A stopbar that was released switches itself on again after 20 seconds. Without a controller online all stopbars stay dark.
  Radio clearance always counts. RedBars is a training aid for flight simulation, not for real aviation.

Setup (once)
  1. Unzip this folder anywhere (not into Program Files).
  2. Start "RedBars Pilot.exe". It copies the lamp package into your MSFS Community folder (MSFS 2024, Steam and Microsoft Store).
     If MSFS was running, restart MSFS once. MSFS 2020 is not supported in version 1 (the installer may find its folder, but this is untested).
  3. Windows may show "Windows protected your PC" because the program is not signed yet: click "More info", then "Run anyway".
  4. Optional: to start RedBars together with Windows, open stopbars.json in Notepad and set  "startWithWindows": true  (it waits for the
     simulator by itself).

Every flight
  1. Start MSFS and load a flight on the ground at an airport that has stopbars.
  2. Start "RedBars Pilot.exe" and keep the window open.
  3. Stopbars within about 400 m of your aircraft appear: a dark lamp housing, and the red light while the bar is on.
     Close the window to remove them. New airports are downloaded from the server automatically.

How the positions are found
  The program asks the simulator for the hold-short points of the loaded scenery (read only, nothing is stored or copied) and moves every
  stopbar onto the nearest one (at most 40 m). So the bars sit where your scenery has its hold-short lines. If the simulator cannot tell,
  the position from OpenStreetMap is used. The window says which case applies.

Settings (stopbars.json, open with Notepad)
  server              address of the RedBars server (wss://... once encrypted)
  visibleRadiusM      distance in which stopbars are shown (default 400)
  lampHeadingOffset   180 = lamps face the approaching aircraft (default); use 0 if they look the wrong way
  airportOffsetsM     sideways shift of the rows per airport in metres, e.g. {"EDDM": 3.0}; positive = right, seen towards the runway.
                      Normally you do not edit it: if the rows do not sit on the painted centreline, use the "Shift rows"
                      buttons in the pilot window (0.1 m / 1 m steps); the value is saved for that airport.
  lampBrightness      auto = by the sun's height in the simulator (night: dim, day: brighter); or night / day / bright
  dayLampLevel        brightness 'auto' uses in daylight: day (4x) or bright (16x)
  startWithWindows    true = start together with Windows

Troubleshooting
  - No lights at all: is a controller online? Without a controller the stopbars stay dark by design.
  - Lamps not visible after the first start: restart MSFS once so it loads the lamp package.
  - Something else: send the file "RedBars-Pilot.log" (next to the program) with your question.

Privacy: the program sends only the airport you are at and receives stopbar states. No account, no personal data is stored.
Map data (c) OpenStreetMap contributors (ODbL). See LICENSE and THIRD-PARTY-NOTICES.txt.
Support: support@lineupandwait.de or GitHub Issues (https://github.com/Mauro331144/RedBars/issues). Please attach the program's log file. Feature requests: featurerequest@lineupandwait.de.
