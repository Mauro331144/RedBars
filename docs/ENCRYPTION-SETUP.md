# Encryption (wss://) for the RedBars server

Why: until now the clients talk to `ws://<server IP>/ws` unencrypted. Browsers and many networks warn about that, and callsigns and
airport names travel in plain text. With a name for the server and a free certificate everything goes over `wss://` (HTTPS).

How it works: the server stays on port 5080 on the VPS; **Caddy** (already installed) takes ports 80 and 443, gets a free Let's Encrypt
certificate for the server's name by itself, renews it, and forwards to the server. Clients simply use `wss://name/ws`.

## What you do once (about 10 minutes)

### 1. A name for the server (DuckDNS, free)
1. Open https://www.duckdns.org and sign in (Google, GitHub, ... any option).
2. Under "domains" type a name, for example `redbar` (it becomes `redbar.duckdns.org`) and click "add domain". The name must be free.
3. In the line of your new domain enter the IP address of your VPS in the "current ip" field and click "update ip".
4. Tell me the full name. Keep the page's "token" private; I do not need it.

### 2. Ports 80 and 443
Both ports are open on the VPS (a TCP test on 2026-11-27 connected to 443; a browser or `curl` over HTTPS to the bare IP address still fails because
no certificate exists for an IP, that is expected). Nothing to do unless a test of `https://name/` fails later; then check the provider's firewall
(for IONOS: Cloud Panel > Network > Firewall policies, inbound TCP 80 and 443).

### 3. Give me SSH access again (only if I ask)
The deploy key on this PC was gone, so I created a new one. The public part of it must be added once on the server: log in at the IONOS
web console (VNC/KVM console of the server) as root and run the single line I give you in the chat. It contains only the public key.

## What I do after that
- Write the Caddy configuration for your name (HTTPS, WebSocket, automatic certificate), reload Caddy and test `wss://name/ws`.
- Rebuild all programs with `wss://name/ws` as the server address (pilot, controller, X-Plane plugin) and publish new zips.
- Keep the plain `ws://IP/ws` address working for a transition period, so existing testers are not locked out.

## Moving to your own domain later
Easy and does not break anything: add an A record `yourdomain -> <server IP>`, tell me the name, and I add it to Caddy next to the
DuckDNS name (both work at the same time). New releases then carry the new address; old releases keep working through the DuckDNS name
for as long as you keep it. The address lives only in `stopbars.json` (clients) and `stopbars.cfg` (X-Plane), so no rebuild is needed
to change it by hand.

## Check that it works
Open `https://name/` in a browser: the status page appears with a padlock. `https://name/api/version` returns a short JSON text.
