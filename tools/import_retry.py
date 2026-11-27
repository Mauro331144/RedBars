"""Imports many airports from OpenStreetMap and keeps retrying the ones that failed because the free Overpass servers were busy.

    python tools/import_retry.py EGLL LFPG ...        (or: python tools/import_retry.py --file list.txt)

Airports that already have a file in data/airports are skipped. Airports OSM has no runway holding positions for are not retried.
Between airports and between passes it waits, to be kind to the Overpass servers. Safe to stop and start again."""
import os, subprocess, sys, time

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))


def main(argv):
    if argv[:1] == ["--file"]:
        icaos = open(argv[1]).read().split()
    else:
        icaos = [a.upper() for a in argv]
    for attempt in range(1, 6):
        todo = [i for i in icaos if not os.path.exists(os.path.join(ROOT, "data", "airports", f"{i}.json"))]
        if not todo:
            break
        print(f"pass {attempt}: {len(todo)} airports left", flush=True)
        for icao in todo:
            if os.path.exists(os.path.join(ROOT, "data", "airports", f"{icao}.json")):
                continue
            subprocess.run([sys.executable, os.path.join(ROOT, "tools", "import_germany.py"), icao], cwd=ROOT)
            time.sleep(20)
        time.sleep(600)   # let the servers recover before the next pass
    left = [i for i in icaos if not os.path.exists(os.path.join(ROOT, "data", "airports", f"{i}.json"))]
    print("done; without file:", " ".join(left), flush=True)


if __name__ == "__main__":
    main(sys.argv[1:])
