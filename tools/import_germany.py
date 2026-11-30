"""Imports stopbar drafts for airports (German list built in, ANY other ICAO code works too) from OpenStreetMap into data/airports (one airport at a time, failures do not stop the run).

    python tools/import_germany.py             all candidates
    python tools/import_germany.py EDDH EDDL   only these
    python tools/import_germany.py LOWW LSZH   any airport worldwide that is mapped in OpenStreetMap

Result: data/airports/<ICAO>.json and data/airports/_index.json (status per airport).
'verified' = stopbars are mentioned for this airport in public sources; 'assumed' = large airport with CAT II/III operations,
where stopbars are normal, but no public source was found. Review with the AIP before real use."""
import json, os, subprocess, sys, time

VERIFIED = {  # airport -> source
    "EDDF": "VATSIM Germany knowledge base (secondary source): stopbars in use",
    "EDDM": "Munich Airport aerodrome documentation: stopbars at CAT II/III holding positions",
    "EDDB": "BER airline safety briefing: movements are controlled by stopbars",
    "EDDN": "AIP Germany extract 2018: lighted stopbars at CAT II/III holding points A, B, F, J",
    "EDDE": "AIP Germany extract: stopbars at CAT II/III holding positions",
}
ASSUMED = ["EDDH", "EDDL", "EDDK", "EDDS", "EDDV", "EDDW", "EDDP", "EDDC", "EDDG", "EDLW", "EDLP", "EDFH"]


def main(only, force=False):
    os.chdir(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
    os.makedirs("data/airports", exist_ok=True)
    index_path = "data/airports/_index.json"
    index = json.load(open(index_path, encoding="utf-8")) if os.path.exists(index_path) else {}
    for icao in only or (list(VERIFIED) + ASSUMED):
        if os.path.exists(f"data/airports/{icao}.json") and not force:
            print(f"== {icao}: file exists (reviewed data is never overwritten; use --force to re-import)", flush=True)
            continue
        started = time.time()
        print(f"== {icao}", flush=True)
        try:
            r = subprocess.run([sys.executable, "tools/osm_import.py", icao, "--live"], capture_output=True, text=True, timeout=3600)
            ok = r.returncode == 0 and os.path.exists(f"data/airports/{icao}.json")
            msg = (r.stdout.strip().splitlines() or [""])[-1] if ok else (r.stderr.strip().splitlines() or ["failed"])[-1]
        except subprocess.TimeoutExpired:
            ok, msg = False, "timeout"
        bars = 0
        if ok:
            bars = len(json.load(open(f"data/airports/{icao}.json", encoding="utf-8"))["stopbars"])
            if bars == 0:                                   # nothing usable in OSM: do not ship an empty airport
                os.remove(f"data/airports/{icao}.json")
                ok, msg = False, "no runway holding positions in OSM"
        index[icao] = {"status": "ok" if ok else "failed", "stopbars": bars, "stopbarsMentionedInSources": icao in VERIFIED,
                       "source": VERIFIED.get(icao, "assumed: CAT II/III airport, no public source found" if icao in ASSUMED else "imported on request from OpenStreetMap, stopbar use not checked"), "note": msg,
                       "seconds": int(time.time() - started)}
        json.dump(index, open(index_path, "w", encoding="utf-8"), indent=2, ensure_ascii=False)
        print(f"   {index[icao]['status']}: {bars} stopbars ({msg})", flush=True)


if __name__ == "__main__":
    main([a.upper() for a in sys.argv[1:] if a != "--force"], force="--force" in sys.argv[1:])
