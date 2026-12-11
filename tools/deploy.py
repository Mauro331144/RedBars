"""Updates the stopbar server on the VPS: uploads dist/RedBars-Server-Linux.zip and restarts the service.
Settings on the server (stopbars-server.json, including the token) are kept; program and airport data are replaced.

    python tools/deploy.py [--host root@SERVER_IP] [--key ~/.ssh/stopbars_deploy]

Build the zip first: python tools/publish.py --linux-server --server <address> --token <the existing token> (dist/_token.txt)."""
import argparse, os, subprocess, sys, time

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
# Safe update: the new zip is unpacked and checked first, the old version is backed up (outside /opt/stopbars, mode 700),
# and if the service does not come up healthy the backup is restored. Only the newest 3 backups are kept.
REMOTE = r"""set -eu
umask 077
WORK=$(mktemp -d /tmp/redbar.XXXXXX)
BACKUP=/opt/stopbars-backup-$(date +%Y%m%d%H%M%S)
trap 'rm -rf "$WORK" /tmp/RedBars-Server-Linux.zip' EXIT
unzip -o -q /tmp/RedBars-Server-Linux.zip -d "$WORK"
test -f "$WORK/RedBars-Server-Linux/Stopbars.Server"
cp -a /opt/stopbars "$BACKUP" && chmod 700 "$BACKUP"
rollback() { echo "DEPLOY FAILED - restoring the previous version" >&2; systemctl stop stopbars || true; rm -rf /opt/stopbars; cp -a "$BACKUP" /opt/stopbars; systemctl start stopbars || true; }
trap 'rollback' ERR
systemctl stop stopbars
rm -rf /opt/stopbars/data
cp -r "$WORK"/RedBars-Server-Linux/* /opt/stopbars/
cp "$BACKUP/stopbars-server.json" /opt/stopbars/stopbars-server.json
chmod +x /opt/stopbars/Stopbars.Server && chown -R stopbars:stopbars /opt/stopbars
systemctl start stopbars
sleep 6
systemctl is-active --quiet stopbars
curl -fsS http://127.0.0.1:5080/api/version > /dev/null
trap - ERR
ls -dt /opt/stopbars-backup-* | tail -n +4 | xargs -r rm -rf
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
    ap.add_argument("--allow-old", action="store_true", help="deploy a zip older than 24 hours")
    a = ap.parse_args()
    zip_path = os.path.join(ROOT, "dist", "RedBars-Server-Linux.zip")
    if not os.path.exists(zip_path):
        sys.exit("dist/RedBars-Server-Linux.zip not found. Run tools/publish.py --linux-server first.")
    age_h = (time.time() - os.path.getmtime(zip_path)) / 3600
    if age_h > 24 and not a.allow_old:
        sys.exit(f"dist/RedBars-Server-Linux.zip is {age_h:.0f} h old. Rebuild it with tools/publish.py --linux-server (or pass --allow-old).")
    ssh = ["ssh", "-i", a.key, "-o", "BatchMode=yes", a.host]
    run(["scp", "-i", a.key, "-o", "BatchMode=yes", zip_path, f"{a.host}:/tmp/"])
    run(ssh + [REMOTE.replace("\r", "")])


if __name__ == "__main__":
    main()
