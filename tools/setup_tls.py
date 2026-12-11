"""Sets up HTTPS/WSS on the VPS: writes /etc/caddy/sites/redbar.caddy for the given name(s) (the shared main Caddyfile is only
given one import line, never overwritten), installs the hardened systemd unit, reloads both (Caddy: reload, never restart).

    python tools/setup_tls.py redbars.duckdns.org [other.name ...] [--host root@SERVER_IP] [--key ~/.ssh/stopbars_deploy] [--dry-run]

Prerequisites (see docs/ENCRYPTION-SETUP.md): the name points to the VPS, ports 80 and 443 are open, SSH key access works.
--dry-run prints what would be uploaded and changes nothing."""
import argparse, os, re, subprocess, sys, tempfile

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
NAME = re.compile(r"^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$")


def run(cmd):
    print(">", " ".join(cmd[:4]), "...", flush=True)
    subprocess.run(cmd, check=True)


def default_host():
    """The server to deploy to is not part of the repository: REDBAR_HOST or tools/host.txt (git-ignored)."""
    if os.environ.get("REDBAR_HOST"):
        return os.environ["REDBAR_HOST"]
    path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "host.txt")
    return open(path, encoding="utf-8").readline().strip() if os.path.exists(path) else None


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("names", nargs="+", help="server name(s), e.g. redbars.duckdns.org")
    ap.add_argument("--host", default=default_host(), required=default_host() is None, help="user@server; default: environment REDBAR_HOST or the first line of tools/host.txt (not committed)")
    ap.add_argument("--key", default=os.path.join(os.path.expanduser("~"), ".ssh", "stopbars_deploy"))
    ap.add_argument("--dry-run", action="store_true")
    a = ap.parse_args()
    names = [n.lower() for n in a.names]
    bad = [n for n in names if not NAME.match(n)]
    if bad:
        sys.exit(f"not a valid host name: {', '.join(bad)}")   # the name ends up in a config file: only plain host names are accepted
    caddy = open(os.path.join(ROOT, "deploy", "Caddyfile.template"), encoding="utf-8").read().replace("{NAMES}", ", ".join(names))
    unit = open(os.path.join(ROOT, "deploy", "redbar.service"), encoding="utf-8").read()
    if a.dry_run:
        print("--- /etc/caddy/sites/redbar.caddy ---\n" + caddy + "\n--- /etc/systemd/system/stopbars.service ---\n" + unit)
        return
    ssh = ["ssh", "-i", a.key, "-o", "BatchMode=yes", a.host]
    with tempfile.TemporaryDirectory() as tmp:
        open(os.path.join(tmp, "Caddyfile"), "w", newline="\n", encoding="utf-8").write(caddy)
        open(os.path.join(tmp, "stopbars.service"), "w", newline="\n", encoding="utf-8").write(unit)
        run(["scp", "-i", a.key, "-o", "BatchMode=yes", os.path.join(tmp, "Caddyfile"), os.path.join(tmp, "stopbars.service"), f"{a.host}:/tmp/"])
    # The server is shared with another project: /etc/caddy/Caddyfile is never overwritten. Only our own file
    # /etc/caddy/sites/redbar.caddy is written, and the line "import /etc/caddy/sites/*.caddy" is appended to the main file if missing.
    remote = r"""set -u
IMPORT='import /etc/caddy/sites/*.caddy'
MAIN=/etc/caddy/Caddyfile
SITE=/etc/caddy/sites/redbar.caddy
mkdir -p /etc/caddy/sites
cp "$MAIN" "$MAIN.redbar-bak" 2>/dev/null || true
cp "$SITE" "$SITE.bak" 2>/dev/null || true
cp /etc/systemd/system/stopbars.service /etc/systemd/system/stopbars.service.bak 2>/dev/null || true
restore_caddy() {
  [ -f "$SITE.bak" ] && cp "$SITE.bak" "$SITE" || rm -f "$SITE"
  [ -f "$MAIN.redbar-bak" ] && cp "$MAIN.redbar-bak" "$MAIN"
}
# Validate a copy first: nothing live is touched until the complete configuration (main file + all site files) is valid.
T=$(mktemp -d); trap 'rm -rf "$T"' EXIT
mkdir "$T/sites"
for f in /etc/caddy/sites/*.caddy; do [ -f "$f" ] && [ "$f" != "$SITE" ] && cp "$f" "$T/sites/"; done
cp /tmp/Caddyfile "$T/sites/redbar.caddy"
sed "s|/etc/caddy/sites/|$T/sites/|g" "$MAIN" > "$T/Caddyfile"
grep -qxF "import $T/sites/*.caddy" "$T/Caddyfile" || printf '\nimport %s/sites/*.caddy\n' "$T" >> "$T/Caddyfile"
if ! caddy validate --config "$T/Caddyfile" --adapter caddyfile; then
  echo "Caddy configuration invalid (is the old RedBars block still inside $MAIN? then move it out first): nothing changed"
  exit 1
fi
cp /tmp/Caddyfile "$SITE"
grep -qxF "$IMPORT" "$MAIN" || printf '\n%s\n' "$IMPORT" >> "$MAIN"
mkdir -p /opt/stopbars/.net && chown stopbars:stopbars /opt/stopbars/.net
cp /tmp/stopbars.service /etc/systemd/system/stopbars.service
systemctl daemon-reload
systemctl restart stopbars
sleep 3
if ! systemctl is-active --quiet stopbars; then
  echo "server did not start with the hardened unit: rolling back"
  cp /etc/systemd/system/stopbars.service.bak /etc/systemd/system/stopbars.service
  systemctl daemon-reload && systemctl restart stopbars
  journalctl -u stopbars -n 15 --no-pager | cut -c1-200
  exit 1
fi
if ! systemctl reload caddy; then   # never "restart": it would drop the other project's site as well
  echo "caddy reload failed: restoring the previous Caddy files"
  restore_caddy
  systemctl reload caddy || true
  exit 1
fi
sleep 2
systemctl is-active stopbars caddy
echo "check the other project's site too after every change to the shared Caddy configuration"
"""
    run(ssh + [remote.replace(chr(13), "")])
    for n in names:
        print(f"check: https://{n}/api/version")


if __name__ == "__main__":
    main()
