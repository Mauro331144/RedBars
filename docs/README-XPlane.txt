RedBars - Pilot plugin for X-Plane 12 (Windows)
===============================================

STATUS: new, tested only against a stand-in for X-Plane and the real server. Please report problems.

Install
  1. Copy the folder "RedBars" into  X-Plane 12\Resources\plugins\  (result: ...\plugins\RedBars\64\win.xpl).
  2. Start X-Plane. The plugin loads by itself. Menu Plugins > RedBars > "Show / hide status window" shows what it is doing.

What it does
  The same as the MSFS pilot client: stopbars within about 400 m of your aircraft appear as dark lamp housings; while a controller keeps a bar
  on, a red light shows on top. Released bars go dark and switch on again after 20 seconds. Airports that controllers created on the server are
  downloaded automatically. Positions come from OpenStreetMap data (X-Plane cannot report scenery hold points).

Settings (stopbars.cfg, Notepad)
  server=wss://...            RedBars server
  visible_radius_m=400        distance in which stopbars are shown
  lamp_heading_offset=0       use 180 if the lamps look the wrong way
  show_window=0               1 = open the status window at start
  sync=1                      0 = do not download new airports

Troubleshooting: X-Plane's Log.txt contains lines starting with [RedBars]; send them with your question.
Map data (c) OpenStreetMap contributors (ODbL). See LICENSE and THIRD-PARTY-NOTICES.txt.
Support: support@lineupandwait.de or GitHub Issues (https://github.com/Mauro331144/RedBars/issues). Please attach the program's log file. Feature requests: featurerequest@lineupandwait.de.
