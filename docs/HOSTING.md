# Hosting the RedBars server

The server is one small program (`RedBars Server.exe` on Windows, `Stopbars.Server` on Linux) with a text settings file
(`stopbars-server.json`). It needs almost no CPU or memory (a few MB for hundreds of pilots), one open port and, for the controller check and
for building new airports, outgoing HTTPS access to `api.ivao.aero` and the Overpass servers.

## Test at home
1. Start `RedBars Server.exe`: it listens on port 5080 and prints the airports it loaded.
2. For a test without IVAO, put a `controllerToken` into `stopbars-server.json` and a matching `"token"` into the controller's `stopbars.json`
   (test token, bypasses the IVAO check, never distribute it). Normal operation needs no token.
3. Clients connect to `ws://<address>:5080/ws`.

## Operation (recommended): a small Linux VPS with HTTPS
Step by step: `docs/VPS-SETUP.md`. Encryption (`wss://`) with a free certificate: `docs/ENCRYPTION-SETUP.md` and `tools/setup_tls.py`.
Updates: `python tools/publish.py --linux-server --server wss://<name>/ws`, then `python tools/deploy.py`.

## Settings
See `docs/README-Server.txt`. Keep `ivaoCheck` on in operation so that only online controllers can switch.
