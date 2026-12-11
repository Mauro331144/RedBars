"""Draft stopbar data for any airport from OpenStreetMap (Overpass API). Python 3 standard library only.

    python tools/osm_import.py EDDF            -> data/airports-draft/EDDF.draft.json
    python tools/osm_import.py EDDF --live     -> data/airports/EDDF.json (what the server and the clients load)

For every runway holding position (aeroway=holding_position, holding_position:type=runway) it finds the taxiway it sits on, takes
the taxiway direction (pointing toward the nearest runway), and places lamps across the taxiway, 3 m apart, OFFSET_M before the OSM
point (on the approach side). Output is a DRAFT: positions must be checked against the AIP chart before it moves to data/airports.
The file also carries a simplified runway/taxiway layout for the controller map.
Data (c) OpenStreetMap contributors, ODbL. Do not use data from payware scenery."""
import json, math, sys, time, urllib.parse, urllib.request

ENDPOINTS = ["https://overpass-api.de/api/interpreter", "https://overpass.private.coffee/api/interpreter", "https://overpass.kumi.systems/api/interpreter"]
SPACING_M, DEFAULT_WIDTH_M, MAX_WIDTH_M, OFFSET_M, RADIUS_M = 3.0, 18.0, 27.0, 3.0, 4500


def overpass(query):
    last = None
    for attempt in range(5):
        for url in ENDPOINTS:
            try:
                req = urllib.request.Request(url + "?" + urllib.parse.urlencode({"data": query}), headers={"User-Agent": "redbar-import/0.1"})
                print(f'  querying {url.split("/")[2]} ...', file=sys.stderr, flush=True)
                with urllib.request.urlopen(req, timeout=240) as r:
                    return json.load(r)
            except Exception as e:      # busy server, timeout, bad JSON: try the next one
                last = e
                print(f'    failed: {e}', file=sys.stderr, flush=True)
        time.sleep(10 * (attempt + 1))
    raise RuntimeError(f"Overpass not reachable: {last}")


def to_xy(lat, lon, lat0, lon0):
    return ((lon - lon0) * 111320 * math.cos(math.radians(lat0)), (lat - lat0) * 110540)


def to_ll(x, y, lat0, lon0):
    return (lat0 + y / 110540, lon0 + x / (111320 * math.cos(math.radians(lat0))))


def nearest_on_polyline(p, pts):
    """returns (distance, point, unit direction of the nearest segment)"""
    best = None
    for a, b in zip(pts, pts[1:]):
        dx, dy = b[0] - a[0], b[1] - a[1]
        L2 = dx * dx + dy * dy
        if L2 == 0:
            continue
        t = max(0, min(1, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / L2))
        q = (a[0] + t * dx, a[1] + t * dy)
        d = math.hypot(p[0] - q[0], p[1] - q[1])
        if best is None or d < best[0]:
            L = math.sqrt(L2)
            best = (d, q, (dx / L, dy / L))
    return best


def simplify(pts, tol):
    """Douglas-Peucker on a list of (x, y) in metres"""
    if len(pts) < 3:
        return pts
    a, b = pts[0], pts[-1]
    dx, dy = b[0] - a[0], b[1] - a[1]
    L = math.hypot(dx, dy) or 1e-9
    idx, dmax = 0, 0.0
    for i in range(1, len(pts) - 1):
        d = abs(dy * pts[i][0] - dx * pts[i][1] + b[0] * a[1] - b[1] * a[0]) / L
        if d > dmax:
            idx, dmax = i, d
    if dmax <= tol:
        return [a, b]
    return simplify(pts[:idx + 1], tol)[:-1] + simplify(pts[idx:], tol)


def main(icao):
    centre = overpass(f'[out:json][timeout:60];nwr["aeroway"="aerodrome"]["icao"="{icao}"];out center 1;')["elements"]
    if not centre:
        sys.exit(f"No aerodrome with icao={icao} in OSM.")
    c = centre[0]
    lat0, lon0 = (c["lat"], c["lon"]) if "lat" in c else (c["center"]["lat"], c["center"]["lon"])
    dlat, dlon = RADIUS_M / 110540, RADIUS_M / (111320 * math.cos(math.radians(lat0)))
    around = f"({lat0 - dlat:.5f},{lon0 - dlon:.5f},{lat0 + dlat:.5f},{lon0 + dlon:.5f})"    # bounding box: much cheaper for Overpass than "around"
    # --extra-refs=L1,L3: also take UNTYPED holding points with these refs (OSM sometimes lacks holding_position:type=runway on a real runway hold)
    extra = {r.strip() for a in sys.argv if a.startswith("--extra-refs=") for r in a.split("=", 1)[1].split(",") if r.strip()}
    data = overpass(f'[out:json][timeout:240];(node["aeroway"="holding_position"]{around};'
                    f'way["aeroway"="taxiway"]{around};way["aeroway"="runway"]{around};);out geom qt;')["elements"]
    holds = [e for e in data if e["type"] == "node" and (e["tags"].get("holding_position:type") == "runway"
                                                         or (e["tags"].get("ref") in extra and "holding_position:type" not in e["tags"]))]
    taxiways = [[to_xy(p["lat"], p["lon"], lat0, lon0) for p in e["geometry"]] for e in data if e["type"] == "way" and e["tags"].get("aeroway") == "taxiway"]
    taxi_tags = [e["tags"] for e in data if e["type"] == "way" and e["tags"].get("aeroway") == "taxiway"]
    runways = [(e["tags"].get("ref", "?"), [to_xy(p["lat"], p["lon"], lat0, lon0) for p in e["geometry"]]) for e in data if e["type"] == "way" and e["tags"].get("aeroway") == "runway"]
    stopbars, skipped, used = [], 0, set()
    for h in holds:
        p = to_xy(h["lat"], h["lon"], lat0, lon0)
        cand = [(nearest_on_polyline(p, t), tg) for t, tg in zip(taxiways, taxi_tags)]
        cand = [(r, tg) for r, tg in cand if r and r[0] < 25]
        rw = [(nearest_on_polyline(p, pts), ref) for ref, pts in runways]
        rw = [(r, ref) for r, ref in rw if r]
        if not cand or not rw:
            skipped += 1
            continue
        (d, q, u), tag = min(cand, key=lambda x: x[0][0])
        (rd, rq, _), rref = min(rw, key=lambda x: x[0][0])
        # direction of the stopbar heading = taxiway direction that points toward the runway
        if (rq[0] - p[0]) * u[0] + (rq[1] - p[1]) * u[1] < 0:
            u = (-u[0], -u[1])
        width = float(str(tag.get("width", DEFAULT_WIDTH_M)).split()[0].replace(",", ".")) if tag.get("width") else DEFAULT_WIDTH_M
        width = min(width, MAX_WIDTH_M)     # OSM width tags are sometimes wrong (60 m taxiways); a real stopbar spans at most ~27 m
        n = int(width // SPACING_M)
        base = (p[0] - u[0] * OFFSET_M, p[1] - u[1] * OFFSET_M)            # OFFSET_M before the holding point, away from the runway
        side = (-u[1], u[0])
        lights = []
        for i in range(-(n // 2), n // 2 + 1):
            lat, lon = to_ll(base[0] + side[0] * i * SPACING_M, base[1] + side[1] * i * SPACING_M, lat0, lon0)
            lights.append({"lat": round(lat, 7), "lon": round(lon, 7)})
        base = str(h["tags"].get("ref") or tag.get("ref") or f"HP{h['id']}")
        ident, n = base, 1
        while ident in used:                                                # several holding points can share a ref: L10, L10-2, ...
            n += 1
            ident = f"{base}-{n}"
        used.add(ident)
        stopbars.append({"id": ident, "runway": rref, "type": "runway", "heading": round(math.degrees(math.atan2(u[0], u[1])) % 360, 1), "lights": lights,
                         "osm": h["id"]})
    def line(pts):
        return [[round(la, 6), round(lo, 6)] for la, lo in (to_ll(x, y, lat0, lon0) for x, y in simplify(pts, 2.0))]
    layout = {"runways": [{"ref": ref, "points": line(pts)} for ref, pts in runways],
              "taxiways": [{"ref": tg.get("ref", ""), "points": line(t)} for t, tg in zip(taxiways, taxi_tags)]}
    out = {"icao": icao, "dataVersion": 1,
           "source": f"OpenStreetMap (ODbL), {time.strftime('%Y-%m-%d')}, automatic import, NOT checked against the AIP. Lamps {SPACING_M} m apart, {OFFSET_M} m before the OSM holding point.",
           "layout": layout,
           "stopbars": sorted(stopbars, key=lambda s: s["id"])}
    import os
    folder, suffix = ("data/airports", "") if "--live" in sys.argv else ("data/airports-draft", ".draft")
    os.makedirs(folder, exist_ok=True)
    path = f"{folder}/{icao}{suffix}.json"
    json.dump(out, open(path, "w", encoding="utf-8"), indent=2)
    print(f"{icao}: {len(stopbars)} stopbars drafted, {skipped} holding points skipped (no taxiway/runway nearby) -> {path}")


if __name__ == "__main__":
    main(sys.argv[1].upper())   # first argument = ICAO; flag --live writes straight to data/airports
