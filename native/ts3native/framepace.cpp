// docs/2053: [FramePace] even spacing of the frames on the screen. Included by ts3native.cpp after savewrite.cpp (PatchCalls).
//
// The frame limiter of Sims3SettingsSetter (S3SS, "Smooth Patch Precise") runs at 0xEC9FBA, right AFTER Present, and ends on a fixed grid
// (every 16.7 ms at 60 fps). So each frame's work STARTS on the grid and Present comes when the work is done: a 6 ms frame is shown at
// grid + 6, a 16 ms frame after it at grid + 16, 26 ms later, although no frame was too slow.
// Fix: S3SS's own wait runs right BEFORE Present (after EndScene, so the graphics side works meanwhile) and is left out after it. Rate,
// inactive window and on/off stay S3SS's; without its limiter nothing changes. A picture is shown up to one wait later than before.
// Export ts3native_framepace: first LONG = runtime switch (--ab framepace). Log "frame pace:" every 60 s, Present to Present by mode.
static const DWORD FP_SITE = TS3A(0x00EC9FB5), FP_LIMIT = FP_SITE + 5;  // `mov ecx, esi; call 0x611760`, then S3SS's place
struct FpStat { LONG frames, n20, n25, n33, jumps; LONGLONG us, changeUs, waitUs; };
struct FramePaceCounters { volatile LONG mode; FpStat s[2]; };
extern "C" __declspec(dllexport) FramePaceCounters ts3native_framepace = {};
typedef void(__stdcall* FpLimitFn)(u8* device);
typedef void(__fastcall* FpPresentFn)(u8* device);
// 0x611680, called by 0x611760: the end-of-scene callback (+0xEC), then EndScene when the scene is open (+0x8C) and the device not lost
static const u8 kFpEnd[] = {0x83, 0xEC, 0x20, 0x56, 0x8B, 0xF1, 0x8B, 0x86, 0xEC, 0, 0, 0, 0x85, 0xC0, 0x74, 0x15, 0x80, 0xBE, 0x8D, 0, 0, 0, 0, 0x75,
                            0x0C, 0x8B, 0x8E, 0xF0, 0, 0, 0, 0x51, 0xFF, 0xD0, 0x83, 0xC4, 0x04, 0x80, 0xBE, 0x8C, 0, 0, 0, 0, 0x74, 0x15, 0x8B, 0x46,
                            0x0C, 0xC6, 0x86, 0x8C, 0, 0, 0, 0, 0x8B, 0x10, 0x50, 0x8B, 0x82, 0xA8, 0, 0, 0, 0xFF, 0xD0};
static FpLimitFn g_fpLimit;  // S3SS's wait, NULL = not there
static FpPresentFn g_fpPresent;
static u8* g_fpSite = (u8*)(uintptr_t)FP_LIMIT;
static bool g_fpDone, g_fpEnd;  // the wait ran before this Present; the scene may be ended here
static LARGE_INTEGER g_fpShown;
static LONG g_fpLastUs;
static DWORD g_fpLogAt;

static void FpWait(u8* device) {
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    g_fpLimit(device);
    ts3native_framepace.s[ts3native_framepace.mode == 1].waitUs += UsSince(t0);
}
static void __stdcall FpAfter(u8* device) {  // in S3SS's place after Present
    if (g_fpDone) g_fpDone = false;
    else if (g_fpLimit) FpWait(device);
}
// S3SS writes `ds: push esi; call <wait>; pop esi; jmp` over the game's compare, and the game's bytes back when it is switched off.
// Main thread, the only one that runs that code.
static void FpTake() {
    u8* const p = g_fpSite;
    if (p[0] != 0x3E || p[1] != 0x56 || p[2] != 0xE8 || p[7] != 0x5E || p[8] != 0xEB) { g_fpLimit = NULL; return; }
    const uintptr_t to = (uintptr_t)(p + 7) + *(LONG*)(p + 3);
    if (to == (uintptr_t)FpAfter) return;
    const LONG rel = (LONG)((uintptr_t)FpAfter - (uintptr_t)(p + 7));
    g_fpLimit = (FpLimitFn)to;
    if (!Write(p + 3, &rel, 4)) g_fpLimit = NULL;
    else Log("frame pace: the limiter of Sims3SettingsSetter (0x%08lX) now waits before Present", (DWORD)to);
}

static void FpLog() {
    for (int m = 0; m < 2; m++) {
        const FpStat& s = ts3native_framepace.s[m];
        if (s.frames) Log("frame pace: with mode %d %ld frames in %ld s: 20 ms and more %ld, 25 ms and more %ld, 33 ms and more %ld; from one frame to the next %ld us on average, over 8 ms %ld; waited %ld s",
                          m, s.frames, (LONG)(s.us / 1000000), s.n20, s.n25, s.n33, (LONG)(s.changeUs / s.frames), s.jumps, (LONG)(s.waitUs / 1000000));
    }
}
static void __fastcall FpPresentHook(u8* device) {
    FramePaceCounters& c = ts3native_framepace;
    const int m = c.mode == 1;
    FpTake();
    g_fpDone = false;
    if (m && g_fpLimit && !device[0x8D]) {  // +0x8D: device lost
        if (g_fpEnd && device[0x8C] && !*(DWORD*)(device + 0xEC)) {
            u8* const d3d = *(u8**)(device + 0xC);
            device[0x8C] = 0;
            ((long(__stdcall*)(u8*))(uintptr_t)(*(DWORD**)d3d)[0xA8 / 4])(d3d);
        }
        FpWait(device);
        g_fpDone = true;
    }
    const LONGLONG last = g_fpShown.QuadPart;
    QueryPerformanceCounter(&g_fpShown);
    const LONGLONG ticks = last ? g_fpShown.QuadPart - last : 0;
    const LONG us = ticks < g_qpf.QuadPart * 2 / 5 ? (LONG)(ticks * 1000000 / g_qpf.QuadPart) : 0;  // longer: a load
    if (us) {
        FpStat& s = c.s[m];
        const LONG change = abs(us - g_fpLastUs);
        s.frames++, s.us += us, s.n20 += us >= 20000, s.n25 += us >= 25000, s.n33 += us >= 33000;
        if (g_fpLastUs) s.changeUs += change, s.jumps += change >= 8000;
    }
    g_fpLastUs = us;
    g_fpPresent(device);
    const DWORD tick = GetTickCount();
    if (tick - g_fpLogAt >= 60000) { if (g_fpLogAt) FpLog(); g_fpLogAt = tick; }
}

static void InstallFramePace(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"FramePace", L"Enabled", 1, ini);  // 2 = installed, switch off
    if (!on || !FP_SITE) return;
    const u8* const p = (const u8*)(uintptr_t)FP_SITE;
    if (!Readable(p - 2, 7) || p[-2] != 0x8B || p[-1] != 0xCE || p[0] != 0xE8) { Log("SKIP frame pace: 0x%08lX is not the call of Present", FP_SITE); return; }
    const u8* const show = p + 5 + *(const LONG*)(p + 1);
    static const u8 kShow[7] = {0x6A, 0, 0x6A, 0, 0x6A, 0, 0xE8};
    if (!Matches(show, kShow, 7)) { Log("SKIP frame pace: 0x%08lX calls something else than the game's Present", FP_SITE); return; }
    g_fpPresent = (FpPresentFn)(uintptr_t)show;
    g_fpEnd = Matches(show + 11 + *(const LONG*)(show + 7), kFpEnd, sizeof(kFpEnd));
    const CallSite s = {FP_SITE, (DWORD)(uintptr_t)show, (void*)FpPresentHook};
    if (!PatchCalls("frame pace", &s, 1)) return;
    ts3native_framepace.mode = on == 1;
}
