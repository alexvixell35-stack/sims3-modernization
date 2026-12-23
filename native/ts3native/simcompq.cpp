// [SimCompQueue] (2026-12-22): a fixed time budget for the background work on the main thread. Included by ts3native.cpp after
// rigbudget.cpp.
//
// Four services build things in slices on the thread that draws: SimService (Sim bodies and outfits), JobManager, ResourceSystem and
// TextureCompositor (Sim textures). [Timeslices] in Sims3.ini gives each four budgets in ms, one per game speed; 0xEC6CA0 hands the
// one for the current speed ([0x11CDDB4], 0-3) to the services at every speed change. The stock numbers grow with the speed (10, 10,
// 25, 50), so at ultra a frame may spend 25-50 ms per service. [measured, Icopolis 1222p, ultra: 1,879 frames of 12 ms and more in
// TextureCompositor, 25 ms on average, 47 s in 28 minutes; SimService 562 frames, 28 ms on average]
// Fix: no budget above its cap, at any speed. The work is the same, spread over more frames; a service always finishes the step it
// is in, so it always gets on. CAS turns the slicing of SimService off itself (+0x139) and stays as it was.
// Also: the read-back texture was locked without D3DLOCK_READONLY (0x5FDCB2: flags 0), although the job only reads it (0x5FD420). A
// renderer in another process (the RTX Remix bridge) then sends the whole texture back at unlock.
// Storing the finished textures, reading the tiles back and the tile size: texlate.cpp.
// Runtime switch scqMode (+0x4EEC, --ab simcompqueue). Log "sim comp queue:" every 10 s with work: ms by step of a texture job
// (state +0x74) and by call of SimService's texture step 0x5EBC50.
static const DWORD SCQ_APPLYSITE = TS3A(0x00EC6D7F), SCQ_APPLY = TS3A(0x00EC6CA0), SCQ_STEPSITE = TS3A(0x006082F8), SCQ_STEP = TS3A(0x005FDEF0),
                   SCQ_RUNSITE = TS3A(0x0060864E), SCQ_RUNSITE2 = TS3A(0x00608661), SCQ_RUN = TS3A(0x00608270), SCQ_LOCKSITE = TS3A(0x005FDCB2), SCQ_LOCK = TS3A(0x00618DF0);
typedef void(__fastcall* ScqApplyFn)(u8* app);
typedef int(__fastcall* ScqStepFn)(u8* job, void*, void* key);
typedef void(__fastcall* ScqRunFn)(u8* queue, void*, LONG ms);
typedef void*(__fastcall* ScqLockFn)(u8* tex, void*, void* out, DWORD level, DWORD flags);
static ScqApplyFn g_scqApply;
static ScqStepFn g_scqStep;
static ScqRunFn g_scqRun;
static ScqLockFn g_scqLock;
static LONG g_scqCap[4] = {8, 10, 10, 5};  // ms, in the order of the table: SimService, JobManager, ResourceSystem, TextureCompositor
static u8* g_scqApp;                       // the object that holds the table (+4: 4 services x 4 speeds), known from the first speed change on
static LONG g_scqApplied = -1;

struct ScqTime { LONG n, us, maxUs; };
static ScqTime g_scqT[17];  // 0-8 job state, 9 the whole queue run, 10 readback lock, 11-16 calls of 0x5EBC50
static const char* const kScqName[17] = {"s0", "s1", "s2", "s3", "s4", "s5", "s6", "s7", "s8", "queue", "lock", "begin", "drop", "enqueue", "take", "cache key", "cache write"};
static DWORD g_scqLogAt;
struct ScqTimer {
    int i; LARGE_INTEGER t0;
    explicit ScqTimer(int k) : i(k) { QueryPerformanceCounter(&t0); }
    ~ScqTimer() { const LONG us = UsSince(t0); ScqTime& t = g_scqT[i]; t.n++, t.us += us; if (us > t.maxUs) t.maxUs = us; }
};

// textures stored so far, and how many of them had been stored before (the cache did not help)
static u64 g_scqKey[4096];
static LONG g_scqKeys, g_scqAgain;
static void ScqSeen(const DWORD* key) {
    const u64 k = (u64)key[1] << 32 | key[0];
    u64& slot = g_scqKey[(key[0] ^ key[0] >> 12 ^ key[1]) & 4095];  // shortcut: one slot per hash, a pushed-out key counts as new
    g_scqKeys++;
    if (slot == k) g_scqAgain++;
    slot = k;
}

static void ScqLog() {
    const DWORD now = GetTickCount();
    if (now - g_scqLogAt < 10000) return;
    g_scqLogAt = now;
    char s[1200];
    int at = 0;
    for (int i = 0; i < 17; i++) {
        const ScqTime& t = g_scqT[i];
        if (t.us < 100) continue;
        const int w = _snprintf_s(s + at, sizeof(s) - at, _TRUNCATE, ", %s %ld in %ld ms max %ld.%ld", kScqName[i], t.n, t.us / 1000, t.maxUs / 1000, t.maxUs / 100 % 10);
        if (w < 0) break;
        at += w;
    }
    memset(g_scqT, 0, sizeof(g_scqT));
    if (at) TxlLog(s + at, sizeof(s) - at);
    if (at) Log("sim comp queue: mode %ld, speed %ld%s; textures cached %ld, seen before %ld", ts3native_counters.scqMode, *(LONG*)TS3A(0x011CDDB4), s, g_scqKeys, g_scqAgain);
}

static void ScqGive(u8* app) {
    LONG* const t = (LONG*)(app + 4);
    LONG keep[16];
    memcpy(keep, t, sizeof(keep));
    const LONG mode = ts3native_counters.scqMode;
    if (mode)
        for (int i = 0; i < 16; i++) if (t[i] > g_scqCap[i / 4]) t[i] = g_scqCap[i / 4];
    g_scqApply(app);
    memcpy(t, keep, sizeof(keep));
    if (g_scqApplied != mode) Log("sim comp queue: budgets per frame at speed 3: SimService %ld JobManager %ld ResourceSystem %ld TextureCompositor %ld ms, caps %s", t[3], t[7], t[11], t[15], mode ? "on" : "off");
    g_scqApplied = mode;
}
static void __fastcall ScqApplyHook(u8* app) { g_scqApp = app; ScqGive(app); }

static void __fastcall ScqRunHook(u8* queue, void*, LONG ms) {  // main thread, every frame
    if (g_scqApp && g_scqApplied != ts3native_counters.scqMode) ScqGive(g_scqApp);
    { ScqTimer t(9); g_scqRun(queue, NULL, ts3native_counters.scqMode && ms > g_scqCap[3] ? g_scqCap[3] : ms); }
    TxlFrame();
    ScqLog();
}

static int __fastcall ScqStepHook(u8* job, void*, void* key) {
    const DWORD s = *(DWORD*)(job + 0x74);
    ScqTimer t(s < 8 ? (int)s : 8);
    return TxlStep(job, key, g_scqStep, true);
}
static int __fastcall TxlStepNow(u8* job, void*, void* ctx) { return TxlStep(job, ctx, g_scqStep, false); }  // 0x5FE0FB: a job built at once

static void* __fastcall ScqLockHook(u8* tex, void*, void* out, DWORD level, DWORD flags) {
    ScqTimer t(10);
    return g_scqLock(tex, NULL, out, level, ts3native_counters.scqMode ? flags | 2 : flags);  // 2 = D3DLOCK_READONLY (0x618E3D)
}

// the calls of 0x5EBC50 that can take long
static const DWORD SCQ_BEGIN = TS3A(0x005FB890), SCQ_DROP = TS3A(0x005F7D70), SCQ_ENQ = TS3A(0x005FD3E0), SCQ_TAKE = TS3A(0x005F7DE0), SCQ_FIND = TS3A(0x005BBFF0), SCQ_WRITE = TS3A(0x005BB970);
static DWORD __fastcall ScqBegin(u8* o, void*, DWORD a, DWORD b, DWORD c) { ScqTimer t(11); return ((DWORD(__fastcall*)(u8*, void*, DWORD, DWORD, DWORD))(uintptr_t)SCQ_BEGIN)(o, NULL, a, b, c); }
static DWORD __fastcall ScqDrop(u8* o, void*, DWORD a) { ScqTimer t(12); return ((DWORD(__fastcall*)(u8*, void*, DWORD))(uintptr_t)SCQ_DROP)(o, NULL, a); }
static DWORD __fastcall ScqEnq(u8* o, void*, DWORD a, DWORD b, DWORD c, DWORD d, DWORD e, DWORD f, DWORD g) {
    ScqTimer t(13);
    return ((DWORD(__fastcall*)(u8*, void*, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD))(uintptr_t)SCQ_ENQ)(o, NULL, a, b, c, d, e, f, g);
}
static DWORD __fastcall ScqTake(u8* o) { ScqTimer t(14); return ((DWORD(__fastcall*)(u8*))(uintptr_t)SCQ_TAKE)(o); }
static DWORD __fastcall ScqFind(u8* o, void*, DWORD a, DWORD b, DWORD c, DWORD d, DWORD e, DWORD f, DWORD g) {
    ScqTimer t(15);
    if (a) ScqSeen((const DWORD*)(uintptr_t)a);
    return ((DWORD(__fastcall*)(u8*, void*, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD))(uintptr_t)SCQ_FIND)(o, NULL, a, b, c, d, e, f, g);
}
static DWORD __fastcall ScqWrite(u8* o, void*, DWORD a, DWORD b, DWORD c, DWORD d, DWORD e) {
    ScqTimer t(16);
    TxlWrite w(o, a);
    return ((DWORD(__fastcall*)(u8*, void*, DWORD, DWORD, DWORD, DWORD, DWORD))(uintptr_t)SCQ_WRITE)(o, NULL, a, b, c, d, e);
}

static void InstallSimCompQueue(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"SimCompQueue", L"Enabled", 1, ini);  // 1 = on, 2 = installed with the switch off
    if (!on) return;
    static const wchar_t* const kKey[4] = {L"SimServiceMs", L"JobManagerMs", L"ResourceSystemMs", L"TextureCompositorMs"};
    for (int i = 0; i < 4; i++) g_scqCap[i] = Clamp(GetPrivateProfileIntW(L"SimCompQueue", kKey[i], g_scqCap[i], ini), 1, 1000);
    g_scqApply = (ScqApplyFn)(uintptr_t)SCQ_APPLY, g_scqStep = (ScqStepFn)(uintptr_t)SCQ_STEP, g_scqRun = (ScqRunFn)(uintptr_t)SCQ_RUN, g_scqLock = (ScqLockFn)(uintptr_t)SCQ_LOCK;
    const CallSite sites[] = {{SCQ_APPLYSITE, SCQ_APPLY, (void*)ScqApplyHook}, {SCQ_RUNSITE, SCQ_RUN, (void*)ScqRunHook}, {SCQ_RUNSITE2, SCQ_RUN, (void*)ScqRunHook},
                              {SCQ_STEPSITE, SCQ_STEP, (void*)ScqStepHook}, {SCQ_LOCKSITE, SCQ_LOCK, (void*)ScqLockHook}};
    if (!SCQ_APPLYSITE || !SCQ_RUNSITE || !SCQ_STEPSITE || !SCQ_LOCKSITE || !PatchCalls("sim comp queue", sites, 5)) return;
    const CallSite probe[] = {{TS3A(0x005EBC8A), SCQ_BEGIN, (void*)ScqBegin}, {TS3A(0x005EBC9F), SCQ_DROP, (void*)ScqDrop}, {TS3A(0x005EBD32), SCQ_ENQ, (void*)ScqEnq}, {TS3A(0x005EBD6B), SCQ_TAKE, (void*)ScqTake},
                              {TS3A(0x005EBEAF), SCQ_FIND, (void*)ScqFind}, {TS3A(0x005EBF7E), SCQ_FIND, (void*)ScqFind}, {TS3A(0x005EBECF), SCQ_WRITE, (void*)ScqWrite}, {TS3A(0x005EBF9E), SCQ_WRITE, (void*)ScqWrite},
                              // the other writers: smaller sizes of a texture, skin, objects
                              {TS3A(0x005BC1A5), SCQ_WRITE, (void*)ScqWrite}, {TS3A(0x005BC3D9), SCQ_WRITE, (void*)ScqWrite}, {TS3A(0x005E083C), SCQ_WRITE, (void*)ScqWrite},
                              {TS3A(0x005E094E), SCQ_WRITE, (void*)ScqWrite}, {TS3A(0x006CD2D8), SCQ_WRITE, (void*)ScqWrite}};
    const bool calls = SCQ_BEGIN && PatchCalls("sim comp queue calls", probe, 13);
    if (!calls) Log("sim comp queue: no timers for the calls of SimService, textures are packed at once");
    InstallTexLate(ini, calls);
    ts3native_counters.scqMode = on == 1 ? 1 : 0;
    Log("sim comp queue: caps SimService %ld JobManager %ld ResourceSystem %ld TextureCompositor %ld ms (switch %ld)", g_scqCap[0], g_scqCap[1], g_scqCap[2], g_scqCap[3], ts3native_counters.scqMode);
}
