# RedBars tester guide (MSFS 2024)

Thank you for testing. This takes about 20 minutes. You need MSFS 2024 on Windows and the file `RedBars-Pilot.zip`.
A mock controller (`EDDM_TWR`) is run by the developer at a time you agree on.

## Setup
1. Unzip `RedBars-Pilot.zip` anywhere (not into Program Files).
2. Start `RedBars Pilot.exe`. Windows may warn "Windows protected your PC" (the program is not signed yet): "More info", then "Run anyway".
3. The program copies a lamp package into your MSFS Community folder. If MSFS was running, restart MSFS once.
4. Leave `RedBars Pilot.exe` running. Its window should say "Server connected" after a moment.

## Test (Munich, EDDM)
1. Start MSFS 2024, choose Munich (EDDM), a parking position or a runway holding point (for example 08L/26R or 08R/26L), on the ground.
2. Taxi to a runway holding point. Tell the developer you are there.
3. While the mock controller has the stopbars **on**: do you see a row of red lights across the taxiway at the holding point?
   Check from the cockpit and, if you can, from outside (external view).
4. The developer releases the bar: the red lights must go out. After 20 seconds they must come back on by themselves.
5. Note for each of these whether it looked right: lights visible, red, facing you (not turned away), brightness (day and night if you can test both),
   bars appear only within roughly 400 m, bar sits on the holding line (not beside it or on the runway).

## What to send back
- Screenshots: the RedBars Pilot window, and at least one stopbar on, one released (cockpit or external view).
- The file `RedBars-Pilot.log` (next to `RedBars Pilot.exe`).
- Short answers: did lights appear? right colour and direction? right position? anything strange (crash, freeze, lights in the wrong place)?
- Your MSFS 2024 version (Steam or Microsoft Store) and whether you use payware scenery at EDDM.

## If the lights face the wrong way
Open `stopbars.json` (next to the program) in Notepad, set `"lampHeadingOffset": 0` (or 180 if it is already 0), save, restart RedBars Pilot, and report which value looked right.

Privacy: the program stores no personal data. Contact: support@lineupandwait.de or GitHub Issues. Feature requests: featurerequest@lineupandwait.de.
