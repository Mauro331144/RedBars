RedBars - Controller (for online air traffic controllers)
=======================================================

What it does
  Reads your callsign and airport from Aurora (its local 3rd-party interface, 127.0.0.1) and lets you switch the stopbars of your airport on
  a map or a list. A released stopbar switches itself on again after 20 seconds. Pilots with the RedBars pilot client see the result in
  their simulator. RedBars never connects to IVAO's network and does not read IVAO software internals.

Setup (once)
  1. In Aurora open PVD > Settings (F7) > Other and set "3rd Party Software Access" to YES.
  2. Unzip this folder anywhere and start "RedBars Controller.exe".
     Windows may show "Windows protected your PC" because the program is not signed yet: "More info", then "Run anyway".

Using it
  1. Connect in Aurora as <ICAO>_TWR (or _GND, _APP, or <prefix>_CTR) and make sure the airport is among your controlled airports.
  2. Start the program. The airport is taken from your callsign. Click a stopbar to release it; click again to switch it on.
  3. The first time anyone controls an airport that has no map yet, the program asks the server to build it from OpenStreetMap
     ("Building the map ..."). This takes a few minutes, once; afterwards everybody gets the stored map.

Who may switch
  The server checks IVAO's public online list. Your callsign must be online there. TWR and GND switch the airport. APP only while no TWR/GND
  of that airport is online, CTR (for example EDMM_CTR for EDDM) only while neither TWR/GND nor APP is. If a more local position logs on, the
  program tells you that control was handed over.

Troubleshooting
  - "Aurora offline": check the setting above and the port (stopbars.json, auroraPort, default 1130).
  - "Not logged in": your callsign must be online on IVAO and match the airport.
  - Something else: send the file "RedBars-Controller.log" (next to the program) with your question.

Privacy: the server keeps your callsign only in memory while you are connected. Nothing is stored.
Map data (c) OpenStreetMap contributors (ODbL). See LICENSE and THIRD-PARTY-NOTICES.txt.
Support: support@lineupandwait.de or GitHub Issues (https://github.com/Mauro331144/RedBars/issues). Please attach the program's log file. Feature requests: featurerequest@lineupandwait.de.
