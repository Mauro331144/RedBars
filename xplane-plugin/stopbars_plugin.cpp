// RedBars - X-Plane 12 pilot plugin (Windows).
// Mirrors the stopbar state of the nearest airport (server protocol v1) into the sim as object instances: a dark fixture for every
// stopbar near the aircraft (always, once the server connection is up) and a red light on top of it while the bar is on.
// Status: compiled against the XPLM SDK 4.1.1 and tested with the stub harness (harness/) against the real server; NOT yet run in X-Plane.
//
// Layout next to the plugin DLL (<X-Plane>/Resources/plugins/Stopbars/64/win.xpl):
//   ../stopbars.cfg                 server=ws://host/ws  (wss:// works too)   visible_radius_m=400   lamp_heading_offset=0   show_window=0   sync=1
//   ../stopbar_light.obj            red light object (shown while the bar is on)
//   ../stopbar_base.obj             fixture object (shown while the bar is near the aircraft)
//   ../airports/EDDF.json           airport files; missing ones are downloaded from the server (sync=1), same files as data/airports in the repo
#define NOMINMAX
#include <windows.h>
#include <winhttp.h>
#include <atomic>
#include <chrono>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <map>
#include <mutex>
#include <set>
#include <sstream>
#include <string>
#include <thread>
#include <vector>
#include "XPLMDataAccess.h"
#include "XPLMDisplay.h"
#include "XPLMGraphics.h"
#include "XPLMInstance.h"
#include "XPLMMenus.h"
#include "XPLMPlugin.h"
#include "XPLMProcessing.h"
#include "XPLMScenery.h"
#include "XPLMUtilities.h"

#pragma comment(lib, "winhttp.lib")
namespace fs = std::filesystem;

// ---------------------------------------------------------------- minimal JSON (objects, arrays, strings, numbers, bool, null)
struct J {
    enum T { Null, Bool, Num, Str, Arr, Obj } t = Null;
    bool b = false; double d = 0; std::string s; std::vector<J> a; std::map<std::string, J> o;
    const J& operator[](const std::string& k) const { static const J nul; auto i = o.find(k); return i == o.end() ? nul : i->second; }
};
static void ws(const char*& p) { while (*p == ' ' || *p == '\n' || *p == '\r' || *p == '\t') ++p; }
static std::string pstr(const char*& p) {
    std::string r; ++p;
    while (*p && *p != '"') {
        if (*p == '\\' && p[1]) { ++p; r += (*p == 'n') ? '\n' : (*p == 't') ? '\t' : *p; }
        else r += *p;
        ++p;
    }
    if (*p == '"') ++p;
    return r;
}
static J pval(const char*& p, int depth = 0) {
    J j; ws(p);
    if (!*p) return j;                                   // truncated input: never step past the terminator
    if (depth > 32) { while (*p) ++p; return j; }        // absurd nesting (hostile input): stop parsing
    if (*p == '{') {
        j.t = J::Obj; ++p; ws(p);
        while (*p && *p != '}') { ws(p); std::string k = pstr(p); ws(p); if (*p == ':') ++p; j.o[k] = pval(p, depth + 1); ws(p); if (*p == ',') ++p; ws(p); }
        if (*p == '}') ++p;
    } else if (*p == '[') {
        j.t = J::Arr; ++p; ws(p);
        while (*p && *p != ']') { j.a.push_back(pval(p, depth + 1)); ws(p); if (*p == ',') ++p; ws(p); }
        if (*p == ']') ++p;
    } else if (*p == '"') { j.t = J::Str; j.s = pstr(p); }
    else if (!strncmp(p, "true", 4)) { j.t = J::Bool; j.b = true; p += 4; }
    else if (!strncmp(p, "false", 5)) { j.t = J::Bool; p += 5; }
    else if (!strncmp(p, "null", 4)) { p += 4; }
    else { char* e; j.d = strtod(p, &e); j.t = J::Num; p = (e == p) ? p + 1 : e; }
    return j;
}
static J parseJson(const std::string& s) { const char* p = s.c_str(); return pval(p); }

// ---------------------------------------------------------------- data
struct Light { double lat, lon; };
struct Bar { std::string id; double heading = 0; std::vector<Light> lights; double cLat = 0, cLon = 0, halfWidthM = 0; };
struct Airport { std::string icao; int dataVersion = 1; std::vector<Bar> bars; double lat = 0, lon = 0; };

static std::string g_dir, g_server = "ws://127.0.0.1:5080/ws";
static double g_radiusM = 400, g_headingOffset = 0;
static bool g_sync = true, g_showWindow = false;
static std::map<std::string, Airport> g_airports;          // main thread only
static void logmsg(const std::string& m) { XPLMDebugString(("[RedBars] " + m + "\n").c_str()); }

static double distNm(double la1, double lo1, double la2, double lo2) {
    auto r = [](double d) { return d * 3.14159265358979 / 180; };
    double a = std::pow(std::sin(r(la2 - la1) / 2), 2) + std::cos(r(la1)) * std::cos(r(la2)) * std::pow(std::sin(r(lo2 - lo1) / 2), 2);
    return 2 * 3440.065 * std::asin(std::sqrt(a));
}

static bool okCoord(double la, double lo) { return std::isfinite(la) && std::isfinite(lo) && std::fabs(la) <= 90 && std::fabs(lo) <= 180; }
static bool parseAirport(const std::string& text, Airport& a) {
    J j = parseJson(text);
    a = Airport(); a.icao = j["icao"].s;
    double dv = j["dataVersion"].d; a.dataVersion = (std::isfinite(dv) && std::fabs(dv) < 1e9) ? (int)dv : 0;
    double sl = 0, so = 0; int n = 0;
    if (j["stopbars"].a.size() > 2000) return false;     // sanity limits against hostile or corrupt data
    for (auto& sb : j["stopbars"].a) {
        Bar b; b.id = sb["id"].s; b.heading = std::isfinite(sb["heading"].d) ? sb["heading"].d : 0;
        double bl = 0, bo = 0;
        if (sb["lights"].a.size() > 200) return false;
        for (auto& l : sb["lights"].a) { if (!okCoord(l["lat"].d, l["lon"].d)) return false; b.lights.push_back({ l["lat"].d, l["lon"].d }); bl += l["lat"].d; bo += l["lon"].d; sl += l["lat"].d; so += l["lon"].d; ++n; }
        if (!b.lights.empty()) {
            b.cLat = bl / b.lights.size(); b.cLon = bo / b.lights.size();
            for (auto& l : b.lights) b.halfWidthM = std::max(b.halfWidthM, distNm(b.cLat, b.cLon, l.lat, l.lon) * 1852);
        }
        a.bars.push_back(b);
    }
    if (!n || a.icao.size() != 4) return false;
    a.lat = sl / n; a.lon = so / n;
    return true;
}

static void loadAirports() {
    std::error_code ec;
    for (auto& f : fs::directory_iterator(fs::path(g_dir) / "airports", ec)) {
        if (f.path().extension() != ".json") continue;
        std::ifstream in(f.path()); std::stringstream ss; ss << in.rdbuf();
        std::string stem = f.path().stem().string();
        if (stem.size() != 4) continue;                  // e.g. _index.json
        Airport a;
        if (parseAirport(ss.str(), a)) g_airports[a.icao] = a;
        else if (a.icao.size() != 4) {                   // no valid airport at all (truncated or corrupt cache): the sync thread downloads it again
            logmsg("Removing unreadable airport file " + f.path().filename().string()); in.close(); std::error_code rc; fs::remove(f.path(), rc);
        }                                                // (a valid airport with no stopbars is simply not used)
    }
    logmsg("Loaded " + std::to_string(g_airports.size()) + " airports");
}

// ---------------------------------------------------------------- WinHTTP: URL, plain GET, WebSocket (TLS is handled by Windows, so wss:// works)
struct Url { bool tls = false; std::wstring host; INTERNET_PORT port = 80; std::wstring path = L"/"; };
static bool parseUrl(const std::string& u, Url& o) {
    size_t p = u.find("://"); if (p == std::string::npos) return false;
    std::string scheme = u.substr(0, p), rest = u.substr(p + 3);
    o.tls = scheme == "wss" || scheme == "https";
    if (!o.tls && scheme != "ws" && scheme != "http") return false;
    size_t sl = rest.find('/'); std::string hp = rest.substr(0, sl);
    o.path = sl == std::string::npos ? L"/" : std::wstring(rest.begin() + sl, rest.end());
    size_t c = hp.find(':');
    std::string host = hp.substr(0, c);
    o.port = c == std::string::npos ? (o.tls ? 443 : 80) : (INTERNET_PORT)atoi(hp.substr(c + 1).c_str());
    o.host = std::wstring(host.begin(), host.end());
    return !host.empty();
}
// ws://h/ws -> http://h/ ; wss://h/ws -> https://h/
static std::string httpBase() {
    Url u; if (!parseUrl(g_server, u)) return "";
    std::string host(u.host.begin(), u.host.end());
    return std::string(u.tls ? "https://" : "http://") + host + ":" + std::to_string(u.port) + "/";
}
static int httpGet(const std::string& url, std::string& body) {
    Url u; if (!parseUrl(url, u)) return 0;
    int status = 0;
    HINTERNET s = WinHttpOpen(L"redbar-xplane", WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, nullptr, nullptr, 0);
    if (!s) return 0;
    WinHttpSetTimeouts(s, 10000, 10000, 30000, 60000);
    HINTERNET c = WinHttpConnect(s, u.host.c_str(), u.port, 0);
    HINTERNET r = c ? WinHttpOpenRequest(c, L"GET", u.path.c_str(), nullptr, nullptr, nullptr, u.tls ? WINHTTP_FLAG_SECURE : 0) : nullptr;
    if (r && WinHttpSendRequest(r, nullptr, 0, nullptr, 0, 0, 0) && WinHttpReceiveResponse(r, nullptr)) {
        DWORD sc = 0, sz = sizeof sc;
        WinHttpQueryHeaders(r, WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER, nullptr, &sc, &sz, nullptr);
        status = (int)sc;
        char buf[8192]; DWORD n = 0;
        while (WinHttpReadData(r, buf, sizeof buf, &n) && n) { body.append(buf, n); if (body.size() > (8u << 20)) { status = 0; break; } }
    }
    if (r) WinHttpCloseHandle(r);
    if (c) WinHttpCloseHandle(c);
    WinHttpCloseHandle(s);
    return status;
}

class WsClient {
    HINTERNET ses = nullptr, con = nullptr;
    std::atomic<HINTERNET> sock{ nullptr };
public:
    bool connectTo(const std::string& url) {
        Url u; if (!parseUrl(url, u)) return false;
        ses = WinHttpOpen(L"redbar-xplane", WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, nullptr, nullptr, 0);
        if (!ses) return false;
        WinHttpSetTimeouts(ses, 10000, 10000, 10000, 0);   // no receive timeout: an idle but healthy socket must not be treated as lost (abort() ends the wait)
        con = WinHttpConnect(ses, u.host.c_str(), u.port, 0);
        HINTERNET req = con ? WinHttpOpenRequest(con, L"GET", u.path.c_str(), nullptr, nullptr, nullptr, u.tls ? WINHTTP_FLAG_SECURE : 0) : nullptr;
        bool ok = req && WinHttpSetOption(req, WINHTTP_OPTION_UPGRADE_TO_WEB_SOCKET, nullptr, 0)
            && WinHttpSendRequest(req, nullptr, 0, nullptr, 0, 0, 0) && WinHttpReceiveResponse(req, nullptr);
        if (ok) sock = WinHttpWebSocketCompleteUpgrade(req, 0);
        if (req) WinHttpCloseHandle(req);
        if (!sock) { close(); return false; }
        return true;
    }
    bool sendText(const std::string& t) {
        HINTERNET h = sock.load();
        return h && WinHttpWebSocketSend(h, WINHTTP_WEB_SOCKET_UTF8_MESSAGE_BUFFER_TYPE, (PVOID)t.data(), (DWORD)t.size()) == ERROR_SUCCESS;
    }
    // 1 = message, -1 = closed/error (blocks until a message arrives; abort() from another thread ends the wait)
    int recvText(std::string& out) {
        out.clear(); std::vector<char> buf(16384);
        for (;;) {
            HINTERNET h = sock.load(); if (!h) return -1;
            DWORD n = 0; WINHTTP_WEB_SOCKET_BUFFER_TYPE t;
            if (WinHttpWebSocketReceive(h, buf.data(), (DWORD)buf.size(), &n, &t) != ERROR_SUCCESS) return -1;
            if (t == WINHTTP_WEB_SOCKET_CLOSE_BUFFER_TYPE) return -1;
            out.append(buf.data(), n);
            if (out.size() > (1u << 20)) return -1;
            if (t == WINHTTP_WEB_SOCKET_UTF8_MESSAGE_BUFFER_TYPE) return 1;
        }
    }
    void abort() { HINTERNET h = sock.exchange(nullptr); if (h) WinHttpCloseHandle(h); }
    void close() { abort(); if (con) WinHttpCloseHandle(con); if (ses) WinHttpCloseHandle(ses); con = ses = nullptr; }
};

// ---------------------------------------------------------------- worker threads: server connection + airport sync
static std::mutex g_mx;                      // target, inbox, pending airports
static std::mutex g_cm;                      // guards g_cur
static WsClient* g_cur = nullptr;
static std::string g_target;                 // airport to subscribe to ("" = none)
static std::vector<std::string> g_inbox;     // raw server messages
static std::vector<Airport> g_pending;       // airports downloaded by the sync thread
static std::atomic<bool> g_run{ false }, g_connected{ false };
static std::atomic<int> g_epoch{ 0 };        // bumped on every (re)connect, so the main loop can reset its state
static std::thread g_thread, g_syncThread;

static void abortConnection() { std::lock_guard<std::mutex> l(g_cm); if (g_cur) g_cur->abort(); }

static std::string utcNow() {
    SYSTEMTIME t; GetSystemTime(&t); char b[40];
    snprintf(b, sizeof b, "%04d-%02d-%02dT%02d:%02d:%02dZ", t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute, t.wSecond);
    return b;
}
static std::string msg(const std::string& type, const std::string& airport, const std::string& extra) {
    return "{\"v\":1,\"type\":\"" + type + "\",\"airport\":\"" + airport + "\"," + extra + "\"ts\":\"" + utcNow() + "\"}";
}
static void worker() {
    while (g_run) {
        std::string target; { std::lock_guard<std::mutex> l(g_mx); target = g_target; }
        if (target.empty()) { Sleep(500); continue; }
        WsClient c;
        if (!c.connectTo(g_server)) { c.close(); Sleep(2000); continue; }
        { std::lock_guard<std::mutex> l(g_cm); g_cur = &c; }
        logmsg("Connected to server, subscribing " + target);
        c.sendText(msg("hello", target, "\"role\":\"pilot\",\"clientVersion\":\"0.1\","));
        c.sendText(msg("subscribe", target, ""));
        g_connected = true; ++g_epoch;
        while (g_run) {
            { std::lock_guard<std::mutex> l(g_mx); if (g_target != target) break; }
            std::string m; int r = c.recvText(m);
            if (r < 0) break;
            std::lock_guard<std::mutex> l(g_mx);
            if (g_inbox.size() >= 1000) { g_inbox.clear(); break; }   // flood: drop everything and reconnect for a fresh snapshot
            g_inbox.push_back(m);
        }
        { std::lock_guard<std::mutex> l(g_cm); g_cur = nullptr; }
        g_connected = false; ++g_epoch; c.close();
        logmsg("Disconnected from server");
        Sleep(1000);
    }
}

// Airports that lotses created on the server after this plugin was built are downloaded (at start, then every 10 minutes).
static void syncWorker() {
    for (int i = 0; i < 10 && g_run; ++i) Sleep(500);
    while (g_run) {
        std::string base = httpBase(), list;
        if (g_sync && !base.empty() && httpGet(base + "api/airports", list) == 200) {
            J j = parseJson(list);
            for (auto& e : j.a) {
                if (!g_run) break;
                std::string icao = e["icao"].s;
                bool valid = icao.size() == 4; for (char ch : icao) valid = valid && ch >= 'A' && ch <= 'Z';   // also keeps the file name safe
                fs::path file = fs::path(g_dir) / "airports" / (icao + ".json");
                if (!valid || fs::exists(file)) continue;
                std::string body; Airport a;
                if (httpGet(base + "api/airports/" + icao, body) != 200 || !parseAirport(body, a) || a.icao != icao) continue;
                std::error_code ec; fs::create_directories(file.parent_path(), ec);
                {   // write to a temp file first so a crash never leaves a truncated airport file
                    fs::path tmp = file; tmp += ".tmp";
                    { std::ofstream out(tmp, std::ios::binary); out << body; }
                    fs::rename(tmp, file, ec); if (ec) { fs::remove(tmp, ec); continue; }
                }
                { std::lock_guard<std::mutex> l(g_mx); g_pending.push_back(a); }
                logmsg("New airport from the server: " + icao);
            }
        }
        for (int i = 0; i < 1200 && g_run; ++i) Sleep(500);
    }
}

// ---------------------------------------------------------------- sim side: instances
static XPLMObjectRef g_obj = nullptr, g_baseObj = nullptr;
static XPLMProbeRef g_probe = nullptr;
static XPLMDataRef g_lat, g_lon, g_ground;
struct Inst { std::vector<XPLMInstanceRef> base, lit; };
static std::map<std::string, Inst> g_inst;           // bar id -> instances
static std::map<std::string, bool> g_state;          // bar id -> on (from the server)
static std::string g_activeAirport;
static long long g_seq = -1;
static int g_lastEpoch = 0;
static bool g_haveSnapshot = false;
static int g_near = 0, g_lit = 0;
static XPLMWindowID g_win = nullptr;

static void destroyList(std::vector<XPLMInstanceRef>& v) { for (auto i : v) XPLMDestroyInstance(i); v.clear(); }
static void removeAll() { for (auto& [id, in] : g_inst) { destroyList(in.base); destroyList(in.lit); } g_inst.clear(); g_near = g_lit = 0; }
static void place(const Bar& b, XPLMObjectRef obj, std::vector<XPLMInstanceRef>& out) {
    if (!obj) return;
    for (auto& l : b.lights) {
        double x, y, z; XPLMWorldToLocal(l.lat, l.lon, 0, &x, &y, &z);
        XPLMProbeInfo_t info{}; info.structSize = sizeof info;
        if (XPLMProbeTerrainXYZ(g_probe, (float)x, (float)y, (float)z, &info) == xplm_ProbeHitTerrain) y = info.locationY;
        const char* none[1] = { nullptr };
        XPLMInstanceRef inst = XPLMCreateInstance(obj, none);
        if (!inst) continue;
        XPLMDrawInfo_t d{}; d.structSize = sizeof d; d.x = (float)x; d.y = (float)y; d.z = (float)z;
        d.heading = (float)std::fmod(b.heading + g_headingOffset + 360, 360);
        XPLMInstanceSetPosition(inst, &d, nullptr);
        out.push_back(inst);
    }
}
// Only stopbars within visible_radius_m of the aircraft exist in the sim; the fixture shows as soon as the server is connected, the red light while the bar is on.
static void reconcile(double la, double lo) {
    auto a = g_airports.find(g_activeAirport);
    if (a == g_airports.end() || !g_haveSnapshot) { removeAll(); return; }
    int nearCount = 0, litCount = 0;
    for (auto& b : a->second.bars) {
        bool vis = distNm(la, lo, b.cLat, b.cLon) * 1852 - b.halfWidthM <= g_radiusM;
        auto it = g_inst.find(b.id);
        if (!vis) { if (it != g_inst.end()) { destroyList(it->second.base); destroyList(it->second.lit); g_inst.erase(it); } continue; }
        ++nearCount;
        Inst& in = g_inst[b.id];
        if (in.base.empty()) place(b, g_baseObj, in.base);
        bool on = g_state.count(b.id) && g_state[b.id];
        if (on && in.lit.empty()) place(b, g_obj, in.lit);
        if (!on) destroyList(in.lit);
        if (on) ++litCount;
    }
    g_near = nearCount; g_lit = litCount;
}
static void handle(const std::string& raw) {
    J j = parseJson(raw); const std::string& type = j["type"].s;
    if (type == "snapshot") {
        g_state.clear();
        for (auto& e : j["stopbars"].a) g_state[e["id"].s] = e["state"].s == "on";
        double sq = j["seq"].d; if (!std::isfinite(sq) || std::fabs(sq) > 9e15) return;
        g_seq = (long long)sq; g_haveSnapshot = true;
    } else if (type == "stopbar_state") {
        double sq = j["seq"].d; if (!std::isfinite(sq) || std::fabs(sq) > 9e15) return;
        long long q = (long long)sq; if (q <= g_seq) return;   // stale
        g_seq = q; g_state[j["stopbarId"].s] = j["state"].s == "on";
    } else if (type == "error") logmsg("Server error: " + j["code"].s + " " + j["text"].s);
}

static float flightLoop(float, float, int, void*) {
    { std::lock_guard<std::mutex> l(g_mx); for (auto& a : g_pending) g_airports[a.icao] = a; g_pending.clear(); }
    double la = XPLMGetDatad(g_lat), lo = XPLMGetDatad(g_lon); bool onGround = XPLMGetDatai(g_ground) != 0;
    std::string target; double best = 10.0;       // 10 NM radius, on the ground only
    if (onGround) for (auto& [icao, a] : g_airports) { double d = distNm(la, lo, a.lat, a.lon); if (d <= best) { best = d; target = icao; } }
    bool changed = false;
    { std::lock_guard<std::mutex> l(g_mx); if (g_target != target) { g_target = target; g_activeAirport = target; g_inbox.clear(); changed = true; } }
    if (changed) { removeAll(); g_state.clear(); g_seq = -1; g_haveSnapshot = false; abortConnection(); }
    if (g_epoch != g_lastEpoch) { g_lastEpoch = g_epoch; removeAll(); g_state.clear(); g_seq = -1; g_haveSnapshot = false; }   // (re)connect or loss: wait for a fresh snapshot
    std::vector<std::string> in; { std::lock_guard<std::mutex> l(g_mx); in.swap(g_inbox); }
    for (auto& m : in) handle(m);
    reconcile(la, lo);
    return 0.5f;
}

// ---------------------------------------------------------------- status window (menu Plugins > RedBars > Show status window)
static void drawWin(XPLMWindowID w, void*) {
    int l, t, r, b; XPLMGetWindowGeometry(w, &l, &t, &r, &b);
    XPLMDrawTranslucentDarkBox(l, t, r, b);
    float white[3] = { 1.f, 1.f, 1.f }, red[3] = { 1.f, 0.35f, 0.3f }, green[3] = { 0.3f, 0.9f, 0.5f };
    char line[160]; int y = t - 18;
    XPLMDrawString(white, l + 10, y, "RedBars", nullptr, xplmFont_Proportional); y -= 18;
    bool conn = g_connected;
    snprintf(line, sizeof line, "Server: %s", conn ? "connected" : (g_activeAirport.empty() ? "idle (not near an airport on the ground)" : "connecting..."));
    XPLMDrawString(conn ? green : white, l + 10, y, line, nullptr, xplmFont_Proportional); y -= 14;
    snprintf(line, sizeof line, "Airport: %s   (%d known)", g_activeAirport.empty() ? "-" : g_activeAirport.c_str(), (int)g_airports.size());
    XPLMDrawString(white, l + 10, y, line, nullptr, xplmFont_Proportional); y -= 14;
    snprintf(line, sizeof line, "Stopbars within %d m: %d    on (red): %d", (int)g_radiusM, g_near, g_lit);
    XPLMDrawString(g_lit ? red : white, l + 10, y, line, nullptr, xplmFont_Proportional); y -= 14;
    XPLMDrawString(white, l + 10, y, "Positions: stored data (X-Plane cannot report scenery hold points)", nullptr, xplmFont_Proportional);
}
static int winClick(XPLMWindowID, int, int, XPLMMouseStatus, void*) { return 1; }
static void winKey(XPLMWindowID, char, XPLMKeyFlags, char, void*, int) {}
static XPLMCursorStatus winCursor(XPLMWindowID, int, int, void*) { return xplm_CursorDefault; }
static int winWheel(XPLMWindowID, int, int, int, int, void*) { return 1; }
static void menuHandler(void*, void*) {
    if (!g_win) return;
    XPLMSetWindowIsVisible(g_win, !XPLMGetWindowIsVisible(g_win));
}
static XPLMMenuID g_menu = nullptr;
static void createUi() {
    XPLMCreateWindow_t p{}; p.structSize = sizeof p;
    int l, t, r, b; XPLMGetScreenBoundsGlobal(&l, &t, &r, &b);
    p.left = l + 40; p.right = l + 40 + 420; p.top = t - 80; p.bottom = t - 80 - 100;
    p.visible = g_showWindow ? 1 : 0; p.drawWindowFunc = drawWin; p.handleMouseClickFunc = winClick; p.handleKeyFunc = winKey;
    p.handleCursorFunc = winCursor; p.handleMouseWheelFunc = winWheel; p.refcon = nullptr; p.decorateAsFloatingWindow = xplm_WindowDecorationRoundRectangle;
    p.layer = xplm_WindowLayerFloatingWindows; p.handleRightClickFunc = winClick;
    g_win = XPLMCreateWindowEx(&p);
    int item = XPLMAppendMenuItem(XPLMFindPluginsMenu(), "RedBars", nullptr, 1);
    g_menu = XPLMCreateMenu("RedBars", XPLMFindPluginsMenu(), item, menuHandler, nullptr);
    XPLMAppendMenuItem(g_menu, "Show / hide status window", nullptr, 1);
}

// ---------------------------------------------------------------- plugin entry points
PLUGIN_API int XPluginStart(char* name, char* sig, char* desc) {
    strcpy(name, "RedBars"); strcpy(sig, "redbar.pilot"); strcpy(desc, "Mirrors stopbar state from the Stopbars server.");
    char path[512]; XPLMGetPluginInfo(XPLMGetMyID(), nullptr, path, nullptr, nullptr);
    g_dir = fs::path(path).parent_path().parent_path().string();   // .../Stopbars/64/win.xpl -> .../Stopbars
    std::ifstream cfg(fs::path(g_dir) / "stopbars.cfg"); std::string line;
    while (std::getline(cfg, line)) {
        while (!line.empty() && (line.back() == '\r' || line.back() == ' ')) line.pop_back();
        if (line.rfind("server=", 0) == 0) g_server = line.substr(7);
        else if (line.rfind("visible_radius_m=", 0) == 0) g_radiusM = atof(line.c_str() + 17);
        else if (line.rfind("lamp_heading_offset=", 0) == 0) g_headingOffset = atof(line.c_str() + 20);
        else if (line.rfind("show_window=", 0) == 0) g_showWindow = atoi(line.c_str() + 12) != 0;
        else if (line.rfind("sync=", 0) == 0) g_sync = atoi(line.c_str() + 5) != 0;
    }
    loadAirports();
    g_lat = XPLMFindDataRef("sim/flightmodel/position/latitude");
    g_lon = XPLMFindDataRef("sim/flightmodel/position/longitude");
    g_ground = XPLMFindDataRef("sim/flightmodel/failures/onground_any");
    g_probe = XPLMCreateProbe(xplm_ProbeY);
    createUi();
    return 1;
}
PLUGIN_API void XPluginStop() {
    if (g_win) { XPLMDestroyWindow(g_win); g_win = nullptr; }
    if (g_menu) { XPLMDestroyMenu(g_menu); g_menu = nullptr; }
    XPLMDestroyProbe(g_probe);
}
PLUGIN_API int XPluginEnable() {
    g_obj = XPLMLoadObject((fs::path(g_dir) / "stopbar_light.obj").string().c_str());
    g_baseObj = XPLMLoadObject((fs::path(g_dir) / "stopbar_base.obj").string().c_str());
    if (!g_obj) logmsg("Could not load stopbar_light.obj");
    if (!g_baseObj) logmsg("Could not load stopbar_base.obj");
    g_run = true; g_thread = std::thread(worker); g_syncThread = std::thread(syncWorker);
    XPLMRegisterFlightLoopCallback(flightLoop, 1.0f, nullptr);
    return 1;
}
PLUGIN_API void XPluginDisable() {
    XPLMUnregisterFlightLoopCallback(flightLoop, nullptr);
    g_run = false; abortConnection();
    if (g_thread.joinable()) g_thread.join();
    if (g_syncThread.joinable()) g_syncThread.join();
    removeAll();
    if (g_obj) { XPLMUnloadObject(g_obj); g_obj = nullptr; }
    if (g_baseObj) { XPLMUnloadObject(g_baseObj); g_baseObj = nullptr; }
}
PLUGIN_API void XPluginReceiveMessage(XPLMPluginID, int, void*) {}
