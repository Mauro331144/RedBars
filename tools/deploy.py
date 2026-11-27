"""Updates the stopbar server on the VPS: uploads dist/RedBar-Server-Linux.zip and restarts the service.
Settings on the server (stopbars-server.json, including the token) are kept; program and airport data are replaced.

    python tools/deploy.py [--host root@SERVER_IP] [--key ~/.ssh/stopbars_deploy]

Build the zip first: python tools/publish.py --linux-server --server <address> --token <the existing token> (dist/_token.txt)."""
import argparse, os, subprocess, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
REMOTE = r"""set -e
rm -rf /tmp/sb && mkdir /tmp/sb && unzip -o -q /tmp/RedBar-Server-Linux.zip -d /tmp/sb
systemctl stop stopbars
cp /opt/stopbars/stopbars-server.json /tmp/stopbars-server.json.keep
rm -rf /opt/stopbars/data
cp -r /tmp/sb/RedBar-Server-Linux/* /opt/stopbars/
cp /tmp/stopbars-server.json.keep /opt/stopbars/stopbars-server.json
chmod +x /opt/stopbars/Stopbars.Server && chown -R stopbars:stopbars /opt/stopbars
rm -rf /tmp/sb
systemctl start stopbars
sleep 3
systemctl is-active stopbars
journalctl -u stopbars -n 6 --no-pager | cut -c1-200
"""


def run(cmd):
    print(">", " ".join(cmd[:3]), "...", flush=True)
    subprocess.run(cmd, check=True)


def default_host():
    """The server to deploy to is not part of the repository: REDBAR_HOST or tools/host.txt (git-ignored)."""
    if os.environ.get("REDBAR_HOST"):
        return os.environ["REDBAR_HOST"]
    path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "host.txt")
    return open(path, encoding="utf-8").readline().strip() if os.path.exists(path) else None


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--host", default=default_host(), required=default_host() is None, help="user@server; default: environment REDBAR_HOST or the first line of tools/host.txt (not committed)")
    ap.add_argument("--key", default=os.path.join(os.path.expanduser("~"), ".ssh", "stopbars_deploy"))
    a = ap.parse_args()
    zip_path = os.path.join(ROOT, "dist", "RedBar-Server-Linux.zip")
    if not os.path.exists(zip_path):
        sys.exit("dist/RedBar-Server-Linux.zip not found. Run tools/publish.py --linux-server first.")
    ssh = ["ssh", "-i", a.key, "-o", "BatchMode=yes", a.host]
    run(["scp", "-i", a.key, "-o", "BatchMode=yes", zip_path, f"{a.host}:/tmp/"])
    run(ssh + [REMOTE.replace("\r", "")])


if __name__ == "__main__":
    main()
