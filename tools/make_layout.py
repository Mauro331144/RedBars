"""Regenerates layout.json (and total_package_size in manifest.json) of the MSFS lamp package after its files changed.
    python tools/make_layout.py        (run after msfs-package/make_model.py)
MSFS lists every package file with size and date in layout.json; the pilot client also compares layout.json to decide whether to re-install."""
import json, os

PKG = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "msfs-package", "Packages", "stopbars-lights")
files = []
for dp, _, fn in os.walk(PKG):
    for f in fn:
        rel = os.path.relpath(os.path.join(dp, f), PKG).replace("\\", "/")
        if rel not in ("layout.json", "manifest.json"):
            files.append(rel)
content = []
for rel in sorted(files):
    st = os.stat(os.path.join(PKG, rel))
    content.append({"path": rel, "size": st.st_size, "date": int((st.st_mtime + 11644473600) * 10_000_000)})   # Windows FILETIME
json.dump({"content": content}, open(os.path.join(PKG, "layout.json"), "w"), indent=2)
mpath = os.path.join(PKG, "manifest.json")
m = json.load(open(mpath))
m["total_package_size"] = str(sum(c["size"] for c in content)).zfill(20)
json.dump(m, open(mpath, "w"), indent=2)
print(len(content), "files listed in layout.json")
