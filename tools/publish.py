"""Builds the tester package: single-file .exe programs plus data, zipped.

    python tools/publish.py [--server ws://host:5080/ws] [--token SECRET]

Result in dist/:
    RedBars-Controller.zip   for controllers (RedBars Controller.exe, stopbars.json with the server address, airport data)
    RedBars-Pilot.zip        for pilots (RedBars Pilot.exe, stopbars.json with server, airport data, lamp package for MSFS 2024/2020)
    RedBars-Server.zip       for the host (RedBars Server.exe, stopbars-server.json, airport data)
The controller package carries no token: controllers are checked against IVAO's public online list. A test token (server owner only) can be given with --token; it is never put into the distributed packages."""
import argparse, json, os, secrets, shutil, subprocess, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
DIST = os.path.join(ROOT, "dist")


COMPRESS = "true"   # "false" with --no-compress: larger files, but a packed single file looks more suspicious to heuristic virus scanners


def publish(project, name, rid="win-x64"):
    out = os.path.join(DIST, "_build", name)
    shutil.rmtree(out, ignore_errors=True)
    cmd = ["dotnet", "publish", os.path.join(ROOT, "src", project), "-c", "Release", "-r", rid, "--self-contained", "true",
           "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true", f"-p:EnableCompressionInSingleFile={COMPRESS}",
           "-p:DebugType=none", "-p:DebugSymbols=false", "-o", out]
    print(">", " ".join(cmd[:4]), flush=True)
    subprocess.run(cmd, check=True)
    return out


def data_into(folder):
    dst = os.path.join(folder, "data", "airports")
    os.makedirs(dst, exist_ok=True)
    for f in os.listdir(os.path.join(ROOT, "data", "airports")):
        if f.endswith(".json") and not f.startswith("_"):
            shutil.copy(os.path.join(ROOT, "data", "airports", f), dst)
    return len(os.listdir(dst))


def assemble(build, exe_in, exe_out, folder, settings_name, settings):
    shutil.rmtree(folder, ignore_errors=True)
    os.makedirs(folder)
    shutil.copy(os.path.join(build, exe_in), os.path.join(folder, exe_out))
    json.dump(settings, open(os.path.join(folder, settings_name), "w"), indent=2)
    n = data_into(folder)
    return n


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--server", default="ws://127.0.0.1:5080/ws", help="address the clients connect to")
    ap.add_argument("--token", default=None, help="test token for the server owner (default: none; never written into the client packages)")
    ap.add_argument("--linux-server", action="store_true", help="also build the server for Linux (VPS) as dist/RedBars-Server-Linux.zip")
    ap.add_argument("--no-compress", action="store_true", help="do not compress the single-file executables (fewer false positives from heuristic virus scanners)")
    a = ap.parse_args()
    global COMPRESS
    if a.no_compress: COMPRESS = "false"
    token = a.token or ""
    os.makedirs(DIST, exist_ok=True)

    controller = publish("Stopbars.Controller", "controller")
    pilot = publish("Stopbars.Pilot.Msfs", "pilot")
    server = publish("Stopbars.Server", "server")

    stage = os.path.join(DIST, "_stage")
    shutil.rmtree(stage, ignore_errors=True)
    n = assemble(controller, "Stopbars.Controller.exe", "RedBars Controller.exe", os.path.join(stage, "RedBars-Controller"),
                 "stopbars.json", {"server": a.server, "token": "", "auroraPort": 1130, "visibleRadiusM": 400, "dataDir": ""})
    assemble(pilot, "Stopbars.Pilot.Msfs.exe", "RedBars Pilot.exe", os.path.join(stage, "RedBars-Pilot"),
             "stopbars.json", {"server": a.server, "token": "", "auroraPort": 1130, "visibleRadiusM": 400, "dataDir": ""})
    package = os.path.join(ROOT, "msfs-package", "Packages", "stopbars-lights")
    if os.path.isdir(package):
        shutil.copytree(package, os.path.join(stage, "RedBars-Pilot", "package", "stopbars-lights"))
    assemble(server, "Stopbars.Server.exe", "RedBars Server.exe", os.path.join(stage, "RedBars-Server"),
             "stopbars-server.json", {"url": "http://0.0.0.0:5080", "controllerToken": "", "graceSeconds": 30, "relightSeconds": 20, "dataDir": ""})
    if a.linux_server:
        lin = publish("Stopbars.Server", "server-linux", "linux-x64")
        folder = os.path.join(stage, "RedBars-Server-Linux")
        shutil.rmtree(folder, ignore_errors=True)
        os.makedirs(folder)
        shutil.copy(os.path.join(lin, "Stopbars.Server"), os.path.join(folder, "Stopbars.Server"))
        json.dump({"url": "http://127.0.0.1:5080", "controllerToken": token, "graceSeconds": 30, "relightSeconds": 20, "dataDir": ""},
                  open(os.path.join(folder, "stopbars-server.json"), "w"), indent=2)
        data_into(folder)
        z = shutil.make_archive(os.path.join(DIST, "RedBars-Server-Linux"), "zip", stage, "RedBars-Server-Linux")
        print(f"{os.path.basename(z)}: {os.path.getsize(z) // 1024 // 1024} MB (Linux, behind a TLS proxy, see docs/HOSTING.md)")
    xp = os.path.join(ROOT, "xplane-plugin", "out", "Stopbars")
    if os.path.exists(os.path.join(xp, "64", "win.xpl")):       # X-Plane 12 plugin (built with xplane-plugin/compile_here.cmd)
        folder = os.path.join(stage, "RedBars-XPlane", "RedBars")
        shutil.rmtree(os.path.join(stage, "RedBars-XPlane"), ignore_errors=True)
        shutil.copytree(xp, folder, ignore=shutil.ignore_patterns("*.lib", "*.exp", "airports"))
        os.makedirs(os.path.join(folder, "airports"))
        for f in os.listdir(os.path.join(ROOT, "data", "airports")):
            if f.endswith(".json") and not f.startswith("_"):
                shutil.copy(os.path.join(ROOT, "data", "airports", f), os.path.join(folder, "airports"))
        with open(os.path.join(folder, "stopbars.cfg"), "w") as cfg:
            cfg.write("\n".join(["server=" + a.server, "visible_radius_m=400", "lamp_heading_offset=0", "show_window=0", "sync=1"]) + "\n")
    for role in ("Controller", "Pilot", "Server", "XPlane"):
        readme = os.path.join(ROOT, "docs", f"README-{role}.txt")
        if not os.path.isdir(os.path.join(stage, f"RedBars-{role}")):
            continue
        for extra in ("LICENSE", "THIRD-PARTY-NOTICES.txt"):
            if os.path.exists(os.path.join(ROOT, extra)):
                shutil.copy(os.path.join(ROOT, extra), os.path.join(stage, f"RedBars-{role}", extra))
        if os.path.exists(readme):
            shutil.copy(readme, os.path.join(stage, f"RedBars-{role}", "README.txt"))
        z = shutil.make_archive(os.path.join(DIST, f"RedBars-{role}"), "zip", stage, f"RedBars-{role}")
        print(f"{os.path.basename(z)}: {os.path.getsize(z) // 1024 // 1024} MB")
    print(f"{n} airport files included. Server address in the clients: {a.server}")


if __name__ == "__main__":
    sys.exit(main())
