# MSFS-Lichtobjekt (Entwurf, nicht gebaut)

Ein SimObject `Stopbars_Light_Red` (kleine rot leuchtende Box, 0,4 m breit). Der Piloten-Client erzeugt pro Lampe
ein Objekt, wenn die Stopbar an ist, und entfernt es, wenn sie aus ist. Der Titel in `sim.cfg` muss zu
`MsfsSimulator.LightTitle` im Client passen.

**Stand:** Projekt- und Paketdefinition laufen durch `fspackagetool` (SDK 1.8.1) bis zur Modellliste. Danach bricht der Build ab,
weil die Datei `model/Stopbars_Light.MDL` fehlt: Das glTF wird nicht von der Kommandozeile kompiliert.
Das Modell (`model/Stopbars_Light.gltf`) ist von Hand geschrieben und nie im Simulator gesehen worden.

**Bauen (du, im Simulator):**
1. MSFS im Developer Mode starten, Project Editor öffnen, `stopbars-lights.xml` laden.
2. Das glTF in ein Modell umwandeln und das Paket bauen (Build All). Falls das Modell Fehler meldet, in Blender mit dem
   MSFS-Plugin (liegt in `C:\MSFS 2024 SDK\Tools\Blender`) eine einfache rote Emissive-Box exportieren und die Datei ersetzen.
3. Den Ordner `Packages\stopbars-lights` in den Community-Ordner kopieren.
4. Prüfen: `Stopbars.Pilot.Msfs --debug EDDF` spawnt die Lichter und schaltet sie alle 3 s an und aus.

Unsicher: `category=SimpleObject` in `sim.cfg` und ob MSFS 2020 und 2024 dieselbe Struktur akzeptieren.
