// docs/2065: [ScriptSlice] the script stage of a simulation step keeps to a time limit at every game speed. Included by ts3native.cpp.
//
// ScriptHost_ThreadedObjects 0xD7F8B0 runs the script tasks that are due, looks at the clock between two of them and leaves the rest
// for the next step (cursor host+0x1700) once its limit has passed. The limit is 5 ms x max(1, game time scale [0x11CDDB0]).
// [measured, Icopolis] the scale is 20 at ultra speed: a limit of 100 ms, so one step ran every due task while no Sim moved.
//
// The script stage is the last of a step, so the time the others took is known: what is left of PassMs is the limit, between MinMs and
// MaxMs. A step that marked garbage or ran a long object task then runs few Sims, and the next one goes on where it stopped.
static const DWORD SLC_SITE = TS3A(0x00D7F922);  // fld [esi]; fmul [5000.0]: the limit in us
static const DWORD SLC_PASS_CALL = TS3A(0x00D81948), SLC_TASKOBJECTS = TS3A(0x00D7FC60);  // first stage of a step, after the idle wait
struct ScriptSliceCounters { volatile LONG mode; LONG maxUs, steps[2], capped[2], passUs, minUs, late[2]; };
static LARGE_INTEGER g_slcPass;  // start of this step, 0 = not known
typedef void(__fastcall* SlcStageFn)(void* host, void* edx);
static SlcStageFn g_slcTaskObjects = (SlcStageFn)(uintptr_t)SLC_TASKOBJECTS;
extern "C" __declspec(dllexport) ScriptSliceCounters ts3native_scriptslice = {};

static float __cdecl SlcLimit(const float* scale) {
    ScriptSliceCounters& c = ts3native_scriptslice;
    const int m = c.mode == 1;
    const float us = *scale * 5000.0f;
    LONG cap = c.maxUs;
    if (c.passUs && g_slcPass.QuadPart) {
        const LONG left = c.passUs - UsSince(g_slcPass);
        if (left < cap) cap = left < c.minUs ? c.minUs : left, c.late[m]++;
        g_slcPass.QuadPart = 0;
    }
    const float most = (float)cap;
    c.steps[m]++;
    if (us > most) c.capped[m]++;
    static DWORD at;
    const DWORD now = GetTickCount();
    if (now - at >= 60000) {
        at = now;
        Log("script slice: mode %d, limit %ld us of %ld us; steps with mode 0 %ld (over the limit %ld, less time left %ld), with mode 1 %ld (cut to it %ld, less time left %ld)", m,
            (LONG)(m && us > most ? most : us), (LONG)us, c.steps[0], c.capped[0], c.late[0], c.steps[1], c.capped[1], c.late[1]);
    }
    return m && us > most ? most : us;
}
static __declspec(naked) void SlcStub() {  // eax, ecx, edx and the xmm registers are written before their next read
    __asm {
        push esi
        call SlcLimit
        add esp, 4
        ret
    }
}
static void __fastcall SlcPassHook(void* host, void* edx) {
    QueryPerformanceCounter(&g_slcPass);
    g_slcTaskObjects(host, edx);
}
static void InstallScriptSlice(const wchar_t* ini) {
    static const u8 kWas[8] = {0xD9, 0x06, 0xD8, 0x0D, 0x94, 0x04, 0x02, 0x01};
    const int on = GetPrivateProfileIntW(L"ScriptSlice", L"Enabled", 1, ini);  // 2 = installed, switch off
    if (!on || !SLC_SITE) return;
    if (!Matches((void*)(uintptr_t)SLC_SITE, kWas, 8)) { Log("SKIP script slice: 0x%08lX differs", SLC_SITE); return; }
    ScriptSliceCounters& c = ts3native_scriptslice;
    c.maxUs = Clamp(GetPrivateProfileIntW(L"ScriptSlice", L"MaxMs", 16, ini), 5, 100) * 1000;
    c.minUs = Clamp(GetPrivateProfileIntW(L"ScriptSlice", L"MinMs", 5, ini), 1, 100) * 1000;
    const CallSite pass = {SLC_PASS_CALL, SLC_TASKOBJECTS, (void*)SlcPassHook};
    c.passUs = GetPrivateProfileIntW(L"ScriptSlice", L"PassMs", 30, ini) * 1000;
    if (c.passUs && (!SLC_PASS_CALL || !SLC_TASKOBJECTS || !PatchCalls("script slice: step start", &pass, 1))) c.passUs = 0;
    c.mode = on == 1 ? 1 : 0;
    u8 j[8] = {0xE8, 0, 0, 0, 0, 0x90, 0x90, 0x90};
    const LONG rel = (LONG)((uintptr_t)SlcStub - (SLC_SITE + 5));
    memcpy(j + 1, &rel, 4);
    Log("%s script slice: script stage limit at most %ld us a step, or what is left of %ld us but %ld us at least (0x%08lX), switch %ld", Write((void*)(uintptr_t)SLC_SITE, j, 8) ? "OK  " : "FAIL",
        c.maxUs, c.passUs, c.minUs, SLC_SITE, c.mode);
}
