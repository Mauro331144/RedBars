# X-Plane 12 Plugin (Entwurf, nicht kompiliert)

`stopbars_plugin.cpp` spiegelt den Stopbar-Zustand des nÃ¤chsten Flughafens (10 NM, am Boden) in X-Plane. Gleiches Protokoll v1 wie der MSFS-Client.

**Stand:** Gegen das X-Plane SDK 4.1.1 (`third_party/xplane-sdk`) mit MSVC (VS Build Tools 17.14) kompiliert; `win.xpl` exportiert `XPluginStart/Stop/Enable/Disable/ReceiveMessage`. Es wurde **noch nie in X-Plane geladen**. Das Objekt `resources/stopbar_light.obj` (flache rote Scheibe mit `ATTR_emission_rgb`) ist ungeprÃ¼ft; Lichtpunkte (`LIGHT_*`) fehlen noch.

Bauen (MSVC, "x64 Native Tools Command Prompt"): `build.cmd`, danach `out\Stopbars` nach `X-Plane 12\Resources\plugins\` kopieren.
Konfiguration: `stopbars.cfg` (`server=ws://host:port/ws`). Flughafendaten: `airports\*.json` (aus `data/airports`).

Offen: Windows-only (WinSock), kein TLS, kein Mac/Linux, Objekt-Optik, Test im Simulator.

**Prüfstand:** `harness\harness.cpp` bindet das Plugin mit Attrappen für die XPLM-Funktionen ein (Bau: `harness\run_build.cmd`). Gegen den echten Server bestätigt: Lichter dunkel ohne Lotsen, rot nach Lotsen-Login, aus/an nach `set_stopbar`, dunkel nach Karenzzeit, Aufräumen beim Abheben.
