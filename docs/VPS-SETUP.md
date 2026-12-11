# Setting up the RedBars server on a Linux VPS (Ubuntu 24.04)

A 1 vCPU / 1 GB VPS is plenty. This guide assumes SSH access as root with a key (password logins should be off).

## 1. Basics
```
apt update && apt -y upgrade
apt -y install unzip ufw caddy
ufw allow OpenSSH && ufw allow 80/tcp && ufw allow 443/tcp && ufw --force enable
adduser --system --group --home /opt/stopbars stopbars
```
(If `caddy` is not in the package list, add the official Caddy repository first, see caddyserver.com/docs/install.)
Also open TCP 80 and 443 in the provider's firewall (for IONOS: Cloud Panel > Network > Firewall policies).

## 2. First installation of the server
On your PC: `python tools/publish.py --linux-server --server wss://<name>/ws` (creates `dist/RedBars-Server-Linux.zip`). Then:
```
scp dist/RedBars-Server-Linux.zip root@SERVER_IP:/tmp/
ssh root@SERVER_IP
cd /opt/stopbars && unzip -o /tmp/RedBars-Server-Linux.zip && cp -r RedBars-Server-Linux/* . && rm -r RedBars-Server-Linux
chmod +x Stopbars.Server && chown -R stopbars:stopbars /opt/stopbars
```
The settings are in `/opt/stopbars/stopbars-server.json` (see `docs/README-Server.txt`). Leave `controllerToken` empty in operation.

## 3. Service, HTTPS and hardening (one command from your PC)
`python tools/setup_tls.py <name> [more names]` installs the hardened systemd unit (`deploy/redbar.service`), writes `/etc/caddy/sites/redbar.caddy`
(`deploy/Caddyfile.template`), adds the line `import /etc/caddy/sites/*.caddy` to the shared Caddyfile if missing (it never overwrites that file, because other projects share the server), reloads Caddy (never restarts it) and starts the server. It rolls back the unit if the server does not start. Prerequisites and
what to do for the name: `docs/ENCRYPTION-SETUP.md`.

## 4. Updates
`python tools/publish.py --linux-server --server wss://<name>/ws` then `python tools/deploy.py`. The settings file and the `generated/`
folder (airports that controllers created) are kept; program and shipped airport data are replaced; the service restarts.

## 5. Checks
- `systemctl status stopbars caddy`, `journalctl -u stopbars -n 50`
- `https://<name>/` shows the status page; `https://<name>/api/version` and `/api/airports` answer.
- Backup: copy `/opt/stopbars/stopbars-server.json` and `/opt/stopbars/generated/` now and then (everything else can be rebuilt).
