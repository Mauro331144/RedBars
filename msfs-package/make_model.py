"""Generates the two stopbar SimObjects (glTF + bin + cfg).  Usage: python make_model.py <.../SimObjects/GroundVehicles>

Stopbars_Lamp_Base : the fixture. Low roll-over wedge (24 x 11 cm, 12 mm high, ramps on all sides), sloped front face with a dark
                     lens window. Always present while an airport is active, so a switched-off bar still shows its fixtures.
Stopbars_Light_Red : overlay for the lit state. Emissive red lens (1 mm above the dark window), a staircase of cone lights
                     (the engine gives every light a hard range, so several lights with growing range approximate the 1/r^2
                     fall-off along the pavement). No flare. Spawned on top of the base when the bar is on, removed when off.

Both face +Z of the model: the lens window is on the +Z side. The cone lights start 11 cm behind the lens so that the beam is already
as wide as the lens where it leaves it (a real beam is at least as wide as its source)."""
import json, math, os, struct, sys

root = sys.argv[1]
H = 0.012
B = [(-0.12, 0, -0.060), (0.12, 0, -0.060), (0.12, 0, 0.050), (-0.12, 0, 0.050)]
T = [(-0.10, H, -0.035), (0.10, H, -0.035), (0.10, H, 0.020), (-0.10, H, 0.020)]


def prim():
    return {"pos": [], "nor": [], "uv": [], "idx": []}


def face(p, pts):
    """planar polygon; flat normal; winding fixed so the normal points away from the body centre"""
    ux, uy, uz = (pts[1][k] - pts[0][k] for k in range(3))
    vx, vy, vz = (pts[2][k] - pts[0][k] for k in range(3))
    n = (uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx)
    ln = math.sqrt(sum(c * c for c in n))
    n = tuple(c / ln for c in n)
    cx = sum(q[0] for q in pts) / len(pts)
    cy = sum(q[1] for q in pts) / len(pts)
    cz = sum(q[2] for q in pts) / len(pts)
    if n[0] * cx + n[1] * (cy - 0.004) + n[2] * (cz + 0.005) < 0:
        pts = pts[::-1]
        n = tuple(-c for c in n)
    b = len(p["pos"])
    for q in pts:
        p["pos"].append(q)
        p["nor"].append(n)
        p["uv"].append((0, 0))
    for k in range(1, len(pts) - 1):
        p["idx"] += [b, b + k, b + k + 1]


def on_front_slope(x, t, lift):               # t = 0 top edge ... 1 bottom edge of the sloped front face
    y = H * (1 - t)
    z = 0.020 + 0.030 * t
    n = (0, 0.030, H)
    ln = math.hypot(n[1], n[2])
    return (x, y + lift * n[1] / ln, z + lift * n[2] / ln)


def window(lift):
    return [on_front_slope(-0.065, 0.15, lift), on_front_slope(0.065, 0.15, lift),
            on_front_slope(0.070, 0.80, lift), on_front_slope(-0.070, 0.80, lift)]


def street(cone, intensity, flare):
    return {"ASOBO_street_light": {"color": [1, 0, 0], "cone_angle": cone, "day_night_cycle": False, "flare_enabled": flare,
            "flare_only": flare, "flash_duration": 0.2, "flash_frequency": 0, "flash_phase": 0, "has_symmetry": False,
            "intensity": intensity, "random_phase": True, "rotation_phase": 0, "rotation_speed": 0}}


def write_object(name, parts, materials, nodes, guid):
    d = f"{root}/{name}"
    os.makedirs(f"{d}/model", exist_ok=True)
    blob = b""
    views, accessors, prims = [], [], []

    def add_view(data, target):
        nonlocal blob
        while len(blob) % 4:
            blob += b"\0"
        off = len(blob)
        blob += data
        views.append({"buffer": 0, "byteOffset": off, "byteLength": len(data), "target": target})
        return len(views) - 1

    for p, mat in parts:
        cnt = len(p["pos"])
        mins = [min(v[k] for v in p["pos"]) for k in range(3)]
        maxs = [max(v[k] for v in p["pos"]) for k in range(3)]
        a = len(accessors)
        accessors += [
            {"bufferView": add_view(b"".join(struct.pack("<fff", *v) for v in p["pos"]), 34962), "componentType": 5126, "count": cnt, "type": "VEC3", "min": mins, "max": maxs},
            {"bufferView": add_view(b"".join(struct.pack("<fff", *v) for v in p["nor"]), 34962), "componentType": 5126, "count": cnt, "type": "VEC3"},
            {"bufferView": add_view(b"".join(struct.pack("<ff", *v) for v in p["uv"]), 34962), "componentType": 5126, "count": cnt, "type": "VEC2"},
            {"bufferView": add_view(b"".join(struct.pack("<H", i) for i in p["idx"]), 34963), "componentType": 5123, "count": len(p["idx"]), "type": "SCALAR"}]
        prims.append({"attributes": {"POSITION": a, "NORMAL": a + 1, "TEXCOORD_0": a + 2}, "indices": a + 3, "material": mat})
    g = {"asset": {"version": "2.0", "generator": "ivao-stopbars"}, "scene": 0, "scenes": [{"nodes": [0]}],
         "nodes": nodes, "meshes": [{"primitives": prims}], "materials": materials,
         "accessors": accessors, "bufferViews": views, "buffers": [{"uri": f"{name}.bin", "byteLength": len(blob)}]}
    if any("extensions" in n for n in nodes):
        g["extensionsUsed"] = ["ASOBO_street_light"]
    open(f"{d}/model/{name}.bin", "wb").write(blob)
    json.dump(g, open(f"{d}/model/{name}.gltf", "w"), indent=1)
    open(f"{d}/model/model.CFG", "w").write(f"[models]\nnormal={name}.xml\n")
    open(f"{d}/model/{name}.xml", "w").write(
        f'<?xml version="1.0" encoding="utf-8"?>\n<ModelInfo guid="{{{guid}}}" version="1.1">\n\t<LODS>\n\t\t<LOD minSize="0.0" ModelFile="{name}.gltf"/>\n\t</LODS>\n</ModelInfo>\n')
    open(f"{d}/sim.cfg", "w").write(f"[Version]\nmajor=1\nminor=0\n\n[fltsim.0]\ntitle={name}\nmodel=\ntexture=\n\n[General]\ncategory=StaticObject\n")
    print("wrote", d)


# ---- base: housing + dark lens window
body, window_dark = prim(), prim()
face(body, [T[0], T[1], T[2], T[3]])
face(body, [B[0], B[1], T[1], T[0]])
face(body, [T[0], T[3], B[3], B[0]])
face(body, [T[1], T[2], B[2], B[1]])
face(body, [T[3], T[2], B[2], B[3]])
face(window_dark, window(0.0004))
write_object("Stopbars_Lamp_Base", [(body, 0), (window_dark, 1)],
             [{"name": "Body", "doubleSided": True, "pbrMetallicRoughness": {"baseColorFactor": [0.05, 0.05, 0.055, 1.0], "metallicFactor": 0.5, "roughnessFactor": 0.45}},
              {"name": "LensOff", "pbrMetallicRoughness": {"baseColorFactor": [0.12, 0.01, 0.01, 1.0], "metallicFactor": 0.0, "roughnessFactor": 0.2}}],
             [{"name": "Stopbars_Lamp_Base", "mesh": 0}], "6B1D2C60-7A41-4E58-9C3F-0A52D5E8B1A4")

# ---- overlay: emissive lens + staircase of cone lights
lens = prim()
face(lens, window(0.0014))
# Light pointing: with an identity rotation the cone axis points along the model's +Z (observed in the simulator: the previous
# 180 degree rotation made the beam point to the back). Apex 11 cm behind the lens plane, cone 55 degrees.
APEX_Z = -0.08
rangeset = [(75, "A"), (300, "B"), (1000, "C")]                       # intensity ~ range^2: roughly 0.8 m, 1.7 m, 3.1 m
# Brightness variants: the client picks one from the sun's height (night: as before, day: x4, bright: x16 in emissive and light intensity),
# because a fixed lamp looks too dim in daylight and would dazzle at night.
VARIANTS = [("Stopbars_Light_Red", 1, "3F6C1B52-8A1D-4C7E-9B0A-5D2E7A41C9F3"),
            ("Stopbars_Light_Red_Day", 4, "9A2E4C71-5B3D-4F86-8E1A-6C0D7B2F3A15"),
            ("Stopbars_Light_Red_Bright", 16, "C41B6E08-2D7F-49A3-B5E2-1F8A90D3C467")]
for name, k, guid in VARIANTS:
    nodes = [{"name": name, "mesh": 0, "children": list(range(1, len(rangeset) + 1))}]
    for i, (inten, tag) in enumerate(rangeset):
        nodes.append({"name": f"StopbarBeam_{tag}", "translation": [0, 0.008, APEX_Z], "extensions": street(55, inten * k, False)})
    # no flare node: a flare glows in all directions (also upward and backward), which does not fit a one-directional lamp
    write_object(name, [(lens, 0)],
                 [{"name": "LensOn", "emissiveFactor": [3000.0 * k, 0.0, 0.0], "pbrMetallicRoughness": {"baseColorFactor": [1.0, 0.0, 0.0, 1.0], "roughnessFactor": 0.0}}],
                 nodes, guid)
