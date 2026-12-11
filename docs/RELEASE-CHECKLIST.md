# Checkliste vor der Veröffentlichung (RedBar)

Stand 2026-11-27. [x] erledigt, [ ] offen. **Wer** = Du, Ich oder Beide.

## Umfang Version 1 (Entscheidung 2026-12-08): nur MSFS 2024
- MSFS 2020 und X-Plane 12 gehören **nicht** zu Version 1 (kein Testzugang). Doku sagt das (README, README-Pilot, CHANGELOG); `RedBar-XPlane.zip` wird nicht veröffentlicht.
- Version 1 (MSFS 2024): alle Prüfpunkte erledigt (Stand 2026-12-11). Alter SSH-Schlüssel `stopbars-deploy` am 2026-12-11 vom Server entfernt (Sicherung `authorized_keys.bak-20261211`), aktueller Schlüssel `redbar-deploy` geprüft. Offen nur noch das Anlegen des GitHub-Releases (wartet auf Freigabe).
- Punkte zu X-Plane und MSFS 2020 unten sind damit **zurückgestellt**, nicht blockierend.

## Entscheidungen (getroffen)
- [x] Name: **RedBar** (ohne IVAO im Namen; Entscheidung vom 2026-11-27). Prüfe vor dem Release selbst, ob der Name als Domain/GitHub-Name frei ist.
- [x] Lotsen-Login über IVAOs öffentliche Online-Liste (TWR, GND, APP, CTR); APP nur ohne TWR/GND, CTR nur ohne TWR/GND/APP online. Kein Token mehr in den Paketen.
- [x] Lizenz: MIT (`LICENSE`). Drittanbieter-Hinweise: `THIRD-PARTY-NOTICES.txt`.
- [x] Verschlüsselung: DuckDNS zuerst, späterer Umzug auf eigene Domain ist einfach (`docs/ENCRYPTION-SETUP.md`).
- [x] Sprache: alles Englisch. Verteilung (GitHub, FlightSim.to, Forum): macht der Nutzer. Abstimmung mit IVAO: macht der Nutzer.
- [x] Signatur: erst ohne, später SignPath Foundation prüfen. Hosting: 3 Monate gesichert.

## Stand der Qualität und Sicherheit (2026-11-27)
- 121 automatische Tests grün (Protokoll, Server, Aurora, Controller, Pilot, Sonnenstand, OSM-Importer, Missbrauch, Download-Sicherheit).
- Sicherheitsprüfung des Servers: ein echter Fehler gefunden und behoben (Nachricht ohne Typ beendete die Verbindung); Verbindungs-, Nachrichten-, Import- und
  Warteschlangen-Limits; X-Forwarded-For nur von lokalem Proxy; Header (nosniff, CSP, kein Server-Banner); atomares Schreiben; Clients prüfen heruntergeladene Dateien
  (ICAO strikt A-Z, Größe, passender Inhalt). Details: `SECURITY.md`.
- NuGet-Schwachstellenprüfung: keine bekannten Schwachstellen.
- Rauchtest der gebauten Pakete: Server (34 Flughäfen, Header), Pilot (Log, Lampenpaket installiert), Controller mit Aurora-Mock (erkennt EDDM_TWR). Der neue Controller meldet sich gegen den alten Server mit „unauthorized", wie erwartet, bis der neue Server läuft.
- Repository sauber für die Veröffentlichung: keine Geheimnisse, Server-Adresse nur in `tools/host.txt` (nicht committet), interne Pläne ausgelagert, `README.md`, `SECURITY.md`, `CHANGELOG.md`, `LICENSE`, `THIRD-PARTY-NOTICES.txt`.

## Offen, braucht dich
- [x] SSH-Zugang: mit deinem Einverständnis (Server ist deployt, `python tools/deploy.py --key <Schlüsselpfad>`).
- [x] DuckDNS `redbars.duckdns.org` eingerichtet, Caddy + Zertifikat + gehärtete systemd-Unit auf der VPS, `wss://redbars.duckdns.org/ws` getestet (101 Switching Protocols). Pakete in dist/ zeigen darauf.
- [~] Erster Sim-Lauf 2026-12-09 (MSFS 2024, EDDM): Pilot fand den Sim, las 27 Rollhalte, setzte 21 von 31 Stopbars darauf, Snapshot 31/31 an. Dabei Fehler gefunden und behoben (Flughäfen ohne Stopbars beendeten die Suche, `15a3951`). Sichtprüfung der Lampen (sichtbar, rot, Richtung) steht noch aus.
- [x] **Blocker 2026-12-09 (gelöst, Nutzer bestätigt: `--debug-here` zeigt 4 Lichter im Sim):** Im echten MSFS 2024 sind weder die Münchner Stopbars noch die vier `--debug-here`-Lampen sichtbar, obwohl SimConnect die Objekte anlegt (4/4 vorhanden) und das Paket im Community-Ordner vollständig und identisch ist. Kein Absturz (Nutzer hat MSFS selbst beendet). **Ursache gefunden und im Sim bestätigt (2026-12-09):** Das eingecheckte Paket war nie vom MSFS-Builder verarbeitet; das von Hand erzeugte glTF hatte kein `ASOBO_asset_optimized`/MSFS-Vertexformat. Zusätzlich stand `PackageOrderHint` an der falschen Stelle in `PackageDefinitions/stopbars-lights.xml` (muss direkt unter `AssetPackage`), der Builder brach bei der Validierung ab, und `Day`/`Bright` fehlten in der Definition. Behoben: Definition korrigiert, mit `fspackagetool` gebaut (Validierung ok, alle 4 Objekte), Builder-Ausgabe ins Repo übernommen und in den Community-Ordner kopiert. **Offen: Nutzer startet MSFS, lädt EDDM, `RedBar Pilot.exe --debug-here`; sind die Lampen jetzt sichtbar? Falls nicht: `--debug-here-plane` als Gegenprobe.** Beim Ändern der Modelle künftig neu bauen (`fspackagetool -nopause -rebuild stopbars-lights.xml` in `msfs-package`) und `Packages\stopbars-lights` übernehmen.
- [x] Mittellinien-Positionierung (2026-12-10): Reihen werden auf die Taxiway-Mittellinie der Szenerie gesetzt; EDDM (Simwings) braucht +3 m, im Simulator als passend bestätigt und fest hinterlegt. Für andere Airports im Pilot fenster per "Shift rows" in 0,1-m-Schritten einstellbar, pro Airport in `airportOffsetsM` gespeichert.
- [x] München-Test komplett vom Nutzer durchgeführt (2026-12-11): Lampen, Schalten im Controller, Relight, Filter; Versatz +3 m für EDDM fest hinterlegt.
- [x] Test mit echtem Aurora: vom Nutzer am 2026-12-11 bestätigt ("funktioniert"); Screenshot nicht abgelegt.
- [x] Test des automatischen Karten-Imports (2026-12-11, LIMC): Server baute die Karte in ca. 85 s, Nutzer: "sieht anständig aus"; Zweitstart ohne neuen Import, Login in 2 s.
- [~] X-Plane 12 und MSFS 2020: zurückgestellt, nicht in Version 1 (2026-12-08).
- [x] IVAO: Nutzung von Aurora und öffentlicher Liste in Ordnung (Nutzer). Der Name IVAO soll nicht im Produktnamen/Paket auftauchen (entfernt; nur sachliche Hinweise bleiben).
- [x] Kontakt: support@lineupandwait.de plus GitHub Issues, in README, SECURITY und allen Anleitungen.
- [x] Repository privat auf GitHub (Mauro331144/RedBars), erster Push erledigt; öffentlich stellen entscheidest du.

## Erledigt von mir
- [x] Rollhalt-Auslese im echten MSFS 2024 bestätigt (27 Rollhalte in München gelesen, 21 von 31 Stopbars darauf gesetzt).
- [x] Lampen-Ausrichtung als Einstellung (`lampHeadingOffset`, Standard 180 = zum Piloten, nicht zur Piste) und Helligkeit nach Sonnenstand (`lampBrightness`: auto/night/day/bright).
- [x] Autostart mit Windows (`startWithWindows`).
- [x] Automatischer Karten-Import aus OpenStreetMap, einmal pro Flughafen, danach für alle (Server + Controller + Pilot).
- [x] Alle Stopbar-Flughäfen Europas importiert, soweit OSM Rollhalte hat (Import läuft, siehe `data/airports/_index.json`, Quellen in `docs/STOPBARS-EUROPE.md`).
- [x] X-Plane-Plugin auf Stand der MSFS-Version: 400-m-Filter, Gehäuse plus rotes Licht, Lampen-Ausrichtung, automatischer Download neuer Flughäfen, Statusfenster, `wss://` über WinHTTP. Getestet mit Prüfstand gegen den echten Server.
- [x] MSFS 2020: Installer findet die 2020-Community-Ordner (Steam und Store), gleiche Pakete und SimConnect-Weg. Ungetestet.
- [x] Server-Härtung: systemd-Unit mit Sandbox (`deploy/redbar.service`), Caddy-Vorlage (`deploy/Caddyfile.template`), `tools/setup_tls.py` mit Rollback (am 2026-12-04 auf der VPS eingespielt: Caddy valid, beide Hosts 200).
- [x] Missbrauchsschutz: max. 40 Verbindungen pro Adresse, max. 50 Nachrichten pro Sekunde, ein neuer Flughafen pro Adresse alle 30 s, Nachrichten max. 16 KB.
- [x] Logdateien neben den Programmen (`RedBar-Pilot.log`, `RedBar-Controller.log`), Versionsprüfung beim Start (`/api/version`).
- [x] Anleitungen (Pilot, Controller, X-Plane, Server), MIT-Lizenz, Drittanbieter-Hinweise (inkl. OpenStreetMap ODbL), Haftungs- und Datenschutzhinweise in den Anleitungen.
- [x] Fehlerprotokoll/Stopbar-Liste Europa: `docs/STOPBARS-EUROPE.md`.

## Offen, kann ich später tun
- [~] Stopbar-Positionen gegen die AIP-Karten: **nicht geprüft**, nur als bekannte Einschränkung akzeptiert (Entscheidung des Nutzers 2026-12-11: Rückmeldungen von Nutzern abwarten; Einzelpositionen stehen nur als Bild auf den Rollkarten). In den Release-Notes und im Listing-Text als "nicht gegen die AIP geprüft" genannt.
- [ ] Erkennung „Flugzeug hat die Stopbar passiert" statt des 20-s-Timers.
- [ ] Hold-Point-Auslese für X-Plane (nur aus Standard-Szenerie möglich; Payware-Szenerien sind tabu).
- [ ] Italien/Griechenland/weitere Länder in der Stopbar-Liste (AIP-PDFs verschlüsselt).
- [ ] Update-Mechanismus, der Programme selbst ersetzt (aktuell nur Hinweis „neue Version").

## AIP-Stichprobe (2026-11-28): EDDF, EDDM, EDDH, EGLL, LFPG, EHAM
- AIP-Aussage (docs/STOPBARS-EUROPE.md): Stopbars laut AIP an Rollhalten bei EDDF, EDDM, EGLL, LFPG, EHAM. **EDDH: laut AIP nur am Vorfeld (apron 4), keine Piste genannt.** Die 24 EDDH-Stopbars sind eine Annahme (`_index.json`: "assumed") und sollten im Sim geprüft oder entfernt werden.
- Struktur der Dateien: keine doppelten IDs, alle Stopbars mit mindestens 3 Lampen, alle Typ "runway". Pistenzuordnung unbekannt ("?") bei EDDH 8, EGLL 4, LFPG 6, EHAM 8 von je 24-62 Stopbars (funktioniert, nur die Anzeige im Controller ist dort ohne Pistenname).
- Nicht prüfbar ohne Sim/Karten: einzelne Positionen (Rollkarten sind Bilder).

## Abgleich mit der Realität (2026-11-28)
- Entfernt (AIP nennt keine Pistenstopbars): EDDH (nur Vorfeld 4), EDDL (nur Checkpoint 1/2 auf TWY M und Vorfeld B), EDDV, EDDG, EDDR, EDJA, EDLP. Die Dateien bleiben mit leerer Stopbar-Liste bestehen, damit der Server sie nicht erneut aus OSM erzeugt. Server deployt, Tests grün.
- Behalten: EDDB (AIP nennt CAT-III-Rollhalte, kein NIL), EDDW/EDLV (AIP erwähnt Verfahren bei Ausfall von Stopbars).
- Nicht möglich ohne Karten/Sim: Vorfeld-Stopbars (EDDH Apron 4, EDDL Checkpoints) und die genaue Lage/Anzahl einzelner Stopbars an den übrigen Flughäfen.

## Code-Review (2026-11-30): 7 unabhängige Prüfungen
Geprüft mit C#-, Sicherheits-, Silent-Failure-, C++-, Python-, Veröffentlichungs- und Test-Lücken-Review. Funde wurden einzeln im Code bestätigt.
- [x] **Behoben (Plugin):** JSON-Parser las über das Pufferende und war nicht gegen tiefe Verschachtelung geschützt; Empfangs-Timeout trennte ruhige Verbindungen; ungedeckelte Nachrichtenwarteschlange; Flughafendaten ohne Wertebereichsprüfung; nicht-atomares Schreiben des Caches (jetzt Temp-Datei + Umbenennen, kaputte Dateien werden neu geladen). Prüfstand mit abgeschnittenen Dateien und 100.000 Klammern bestanden.
- [x] **Behoben (Server/Clients):** undefinierter Stopbar-Zustand (`state: 5`) wurde gesendet; OSM-Breite ≤ 0 erzeugte Stopbars ohne Lampen (jetzt mindestens 6 m, also ≥ 3 Lampen); OSM-`ref` als ID jetzt bereinigt und auf 16 Zeichen begrenzt; heruntergeladene Flughafendateien werden strukturell geprüft (Lampen, eindeutige IDs, Koordinaten) und können Clients nicht mehr beim Start zum Absturz bringen; Nachrichten über 64 KB wurden still abgeschnitten (Puffer 256 KB, größere Nachrichten beenden die Sitzung); Controller-Schleifen endeten bei unerwarteten Fehlern lautlos; teilweise erzeugte Lampen blieben hängen (jetzt alles oder nichts, mit Aufräumen); IVAO-Abruf und 30-s-Sweep enden nicht mehr bei einem Fehler; Erstellungs-Limit vor der Warteschlange, IPv6 als /64 gezählt, Tabellen werden bereinigt; Importfehler geben keine Interna mehr preis.
- [x] **Behoben (Werkzeuge):** `deploy.py` sichert die alte Version, prüft den Dienst nach dem Start und stellt sie bei Fehlern wieder her (Zip-Alter wird geprüft); `import_germany.py` überschreibt vorhandene, geprüfte Dateien nicht mehr ohne `--force`; Windows-Server-Paket enthält nie ein Token.
- [x] Veröffentlichungs-Scan: keine Geheimnisse, keine IP, keine persönlichen Daten in Dateien und Git-Verlauf (PASS mit Hinweisen).
- 136 automatische Tests grün (neu: Dateiprüfung, Zustandsprüfung, Breiten-Grenzfälle). Server mit dem neuen Rollback-Deploy eingespielt.
- [ ] **Offen, bewusst:** Rufzeichen-Fälschung (siehe Hinweise unten); Zeitgeber im Hub können kurz vor dem Abbruch noch feuern (schmales Zeitfenster); Plugin: `XPLMDebugString` aus Hintergrund-Threads, ANSI-Pfade bei Umlauten im X-Plane-Ordner, Herunterfahren kann bis zu einer Minute dauern, nur im echten X-Plane prüfbar; Server: Caddy-Block für `ws://` (Übergangszeit) und Härtung der systemd-Unit (`UMask`, Syscall-Filter); Testlücken `Hub.Reevaluate`, Grenzen der WebSocket-Größe, Snap-to-Scenery-Grenzfälle; X-Plane und MSFS 2020 weiterhin ungetestet im Sim.
- [x] Name entschieden (2026-12-11): Produkt und Repo heißen `RedBars`; Anzeige, Pakete, Dokumentation umbenannt (MSFS-Paket-Titel "RedBar Lights" und Dienst `redbar.service` bleiben bewusst). `stopbars-lights.xml.user` aus dem Tracking genommen und in `.gitignore`.
- [x] Feature-Request-Adresse `featurerequest@lineupandwait.de` eingetragen (README, Anleitungen, Tester-Guide); Support bleibt `support@lineupandwait.de` und GitHub Issues. Repo vor dem Öffentlichmachen auf Geheimnisse geprüft (Dateien und Verlauf: nichts gefunden), Entscheidung öffentlich: ja (2026-12-11).

## Oberflächen-Prüfung (2026-11-30)
- [x] **Statusseite (Web):** gerendert bei 1440x900 und 390x844, dunkel und hell. Suche nach ICAO, Filter „nur mit Lotse", Legende, Ladezustand, leerer Zustand, Offline-Zustand mit Zeitstempel der letzten Daten, Tastaturfokus sichtbar, Kontraste 5,0 bis 6,5, kein seitliches Scrollen. Flughäfen ohne Lotse zeigen neutral „off" statt eines vollen grünen Balkens.
- [x] **Controller:** gerendert (Windows-Screenshot, ohne Aurora). Leerer Zustand erklärt, warum nichts angezeigt wird (kein Rufzeichen, Server nicht erreichbar, Flughafen ohne Stopbars); Kacheln per Tastatur bedienbar (Enter/Leertaste, sichtbarer Fokus, Name für Screenreader); Mindestbreite 960 gegen Überlappung.
- [x] **Pilot-Fenster (2026-12-04, gerendert im Diagnose-Modus mit umgeleitetem Community-Ordner):** Mängel behoben (leere Zähler, fehlender Erklärtext, irreführende Boden-Pille, abgeschnittene Logzeilen). Die Zustände "Simulator verbunden", "kein Flughafen" und "verbunden" hat der Nutzer am 2026-12-11 im echten Sim bestätigt ("im Simulator geht es").
- [x] **Virenscanner (2026-12-11):** Die Variante mit Komprimierung hatte 1 von 68 Treffern (Tamiza, `ML:Win64/Generic.T5`, Fehlalarm). Die Pakete ohne Komprimierung (`publish.py --no-compress`) sind laut Nutzer bei VirusTotal sauber und ersetzen die Assets von Release v0.2.0 (Hashes verglichen).
- [x] **Frankfurt (2026-12-11):** Stopbars L1 und L3 ergänzt (untypisierte OSM-Haltepunkte, Piste 07C/25C), 107 statt 105 Stopbars; auf dem Server eingespielt. Nicht gegen die AIP geprüft.
- [x] **Controller (2026-12-04, gerendert mit Aurora-Mock EDDM_TWR):** Karte mit 31 Stopbars, Zähler, Filter und Statuspillen korrekt. Kleiner Mangel: Umschalter Map/List sieht wie Standard-Radiobuttons aus.
- [x] **Statusseite (2026-12-04, live auf Desktop 1440 px und Handy 390 px):** keine Konsolenfehler, kein horizontales Scrollen, Suche, Filter und Leerzustände funktionieren.

## Hinweise
- **Wichtig, Lizenz:** Die Bibliothek *SimConnect.NET* (Verbindung zu MSFS) stammt vom BARS-Projekt (MIT-Lizenz, „Copyright 2025 BARS"). Es ist eine eigenständige, frei lizenzierte Bibliothek, kein BARS-Programmcode, aber ihr Lizenztext muss mit ausgeliefert werden (steht in `THIRD-PARTY-NOTICES.txt`). Wenn du das nicht möchtest, ersetze ich sie durch eigene SimConnect-Aufrufe (Aufwand: ein paar Stunden).
- **Projekt-E-Mail:** Eine Adresse wie `support@redbar.com` geht nur mit einer eigenen Domain (ca. 1-3 EUR/Monat; dann kostenlose Weiterleitung, z. B. über den Domainanbieter oder Cloudflare Email Routing). Kostenlos ohne eigene Domain geht eine Adresse bei Proton Mail (z. B. `redbar-support@proton.me`) oder bei GitHub nur „Issues". Für die DuckDNS-Phase empfehle ich GitHub Issues oder eine Proton-Adresse.
- **Fälschungsrisiko:** Die IVAO-Liste zeigt nur Rufzeichen. Wer ein online gemeldetes Rufzeichen kennt, könnte sich als dieser Lotse ausgeben. Folge: er könnte Stopbars in der Simulation schalten, mehr nicht. Eine Gegenmaßnahme wäre die IVAO-Kennung (VID) aus Aurora; ich kann prüfen, ob Aurora sie liefert.
