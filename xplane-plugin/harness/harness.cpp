// Test harness: runs stopbars_plugin.cpp outside X-Plane with stubbed XPLM functions.
// Fake aircraft sits on the ground at EDDF. Prints "instances=N" whenever the number of live light instances changes.
#include "../stopbars_plugin.cpp"
#include <iostream>

static double g_fakeLat = 50.0366, g_fakeLon = 8.5554; static int g_fakeGround = 1;
static std::string g_pluginPath; static XPLMFlightLoop_f g_cb = nullptr; static int g_instances = 0, g_next = 1;
static void report() { std::cout << "instances=" << g_instances << std::endl; }

void XPLMDebugString(const char* s) { std::cout << s << std::flush; }
void XPLMGetPluginInfo(XPLMPluginID, char*, char* path, char*, char*) { strcpy(path, g_pluginPath.c_str()); }
XPLMPluginID XPLMGetMyID() { return 1; }
XPLMDataRef XPLMFindDataRef(const char* n) { std::string s = n; if (s.find("latitude") != std::string::npos) return (XPLMDataRef)&g_fakeLat;
    if (s.find("longitude") != std::string::npos) return (XPLMDataRef)&g_fakeLon;
    return (XPLMDataRef)&g_fakeGround; }
double XPLMGetDatad(XPLMDataRef r) { return *(double*)r; }
int XPLMGetDatai(XPLMDataRef r) { return *(int*)r; }
XPLMProbeRef XPLMCreateProbe(XPLMProbeType) { return (XPLMProbeRef)1; }
void XPLMDestroyProbe(XPLMProbeRef) {}
XPLMProbeResult XPLMProbeTerrainXYZ(XPLMProbeRef, float, float, float, XPLMProbeInfo_t* i) { i->locationY = 100; return xplm_ProbeHitTerrain; }
void XPLMWorldToLocal(double la, double lo, double e, double* x, double* y, double* z) { *x = lo; *y = e; *z = la; }
XPLMObjectRef XPLMLoadObject(const char*) { return (XPLMObjectRef)1; }
void XPLMUnloadObject(XPLMObjectRef) {}
void XPLMRegisterFlightLoopCallback(XPLMFlightLoop_f f, float, void*) { g_cb = f; }
void XPLMUnregisterFlightLoopCallback(XPLMFlightLoop_f, void*) { g_cb = nullptr; }
XPLMInstanceRef XPLMCreateInstance(XPLMObjectRef, const char**) { ++g_instances; report(); return (XPLMInstanceRef)(intptr_t)g_next++; }
void XPLMDestroyInstance(XPLMInstanceRef) { --g_instances; report(); }
void XPLMInstanceSetPosition(XPLMInstanceRef, const XPLMDrawInfo_t*, const float*) {}
XPLMWindowID XPLMCreateWindowEx(XPLMCreateWindow_t*) { return (XPLMWindowID)1; }
void XPLMDestroyWindow(XPLMWindowID) {}
void XPLMGetWindowGeometry(XPLMWindowID, int* l, int* t, int* r, int* b) { *l = 0; *t = 100; *r = 400; *b = 0; }
int XPLMGetWindowIsVisible(XPLMWindowID) { return 0; }
void XPLMSetWindowIsVisible(XPLMWindowID, int) {}
void XPLMGetScreenBoundsGlobal(int* l, int* t, int* r, int* b) { *l = 0; *t = 1080; *r = 1920; *b = 0; }
void XPLMDrawTranslucentDarkBox(int, int, int, int) {}
void XPLMDrawString(float*, int, int, const char*, int*, XPLMFontID) {}
XPLMMenuID XPLMFindPluginsMenu() { return (XPLMMenuID)1; }
XPLMMenuID XPLMCreateMenu(const char*, XPLMMenuID, int, XPLMMenuHandler_f, void*) { return (XPLMMenuID)2; }
int XPLMAppendMenuItem(XPLMMenuID, const char*, void*, int) { return 0; }
void XPLMDestroyMenu(XPLMMenuID) {}

int main(int argc, char** argv) {
    int seconds = argc > 1 ? atoi(argv[1]) : 20; g_pluginPath = argc > 2 ? argv[2] : "";
    char n[256], s[256], d[256];
    XPluginStart(n, s, d); XPluginEnable();
    for (int i = 0; i < seconds * 4; ++i) {
        if (g_cb) g_cb(0, 0, i, nullptr);
        Sleep(250);
        if (i == seconds * 3) { g_fakeGround = 0; std::cout << "aircraft airborne" << std::endl; }   // takeoff in the last quarter
    }
    XPluginDisable(); XPluginStop();
    std::cout << "end instances=" << g_instances << std::endl;
}
