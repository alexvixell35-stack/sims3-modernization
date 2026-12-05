// [SacsReentry] (docs/971 §5, default off): log-only probe for the SACS driver reset running inside its own driver's update.
// Included by ts3native.cpp after sacsre-core.h. Nothing here changes what the game does: both detours count, maybe log, and
// run the game's function unchanged.
//
// docs/971 §3: the driver update 0x804580 (thiscall(driver), callers 0x7FD496, 0x94E9FD) reads the end of the driver's walker
// vector (+0x10 .. +0x14) once and updates each walker; the driver reset 0x8047E0 (thiscall(driver, graph), ret 4; callers
// 0x804B70, 0x805098, 0x80510F, reached from the SACS_AcquireDriver* script calls) deletes every walker and empties that
// vector. A reset of a driver while its update is on the stack would leave the update walking freed walkers: the inferred
// shape of three B5 crash sites (0x4E5200, 0x7F56A2, 0x800AD0). This probe tells whether that happens.
// Per thread (TLS, sacsre-core.h): the drivers whose update is on the stack. At each reset: the kind (plain / inside another
// driver's update / inside its own) is counted; the own kind logs one line (first 32) with the driver, graph change, walker
// count, depth and up to 12 TS3W.exe addresses from the stack; the other kind and a nested update of the same driver log the
// first 8 lines each. Counter line at exit. Steam 1.67 only (EA / retail rows are 0 = SKIP).
static const DWORD SRE_UPDATE = TS3A(0x00804580), SRE_RESET = TS3A(0x008047E0);
// push ecx; push esi; mov esi,ecx; cmp byte ptr [esi+147h],0  (11 bytes, no relative operand, no branch into them)
static const u8 kSreUpdPro[] = {0x51, 0x56, 0x8B, 0xF1, 0x80, 0xBE, 0x47, 0x01, 0x00, 0x00, 0x00};
// sub esp,24h; push ebx; push esi  (5 bytes)
static const u8 kSreResetPro[] = {0x83, 0xEC, 0x24, 0x53, 0x56};
enum { SRE_OWN_LINES = 32, SRE_OTHER_LINES = 8, SRE_NEST_LINES = 8, SRE_REFS = 12, SRE_SCAN = 256 };

typedef void(__fastcall* SreUpdFn)(u8* drv, void* edx);
typedef void(__fastcall* SreResetFn)(u8* drv, void* edx, void* graph);
static SreUpdFn g_sreUpdOrig;
static SreResetFn g_sreResetOrig;
static __declspec(thread) SreThread t_sre;
// on: both detours live; updates: update calls; nested: updates of a driver already in update on the thread; resets[kind];
// maxN: deepest update stack seen on any thread; over: levels past SRE_DEPTH; lines[3]: own / other / nested lines written
static struct SreCounters { LONG on, updates, nested, resets[SRE_KINDS], maxN, over, lines[3]; } g_srek;
static DWORD g_sreLo, g_sreHi;  // TS3W.exe image

static void SreStack(char* out, size_t cap) {
    const unsigned long* sp = (const unsigned long*)_AddressOfReturnAddress();
    const unsigned long* top = (const unsigned long*)((NT_TIB*)NtCurrentTeb())->StackBase;
    const int words = (int)(top > sp ? (top - sp < SRE_SCAN ? top - sp : SRE_SCAN) : 0);
    unsigned long refs[SRE_REFS];
    const int n = SreRefs(sp, words, g_sreLo, g_sreHi, refs, SRE_REFS);
    size_t o = 0;
    out[0] = 0;
    for (int i = 0; i < n && o + 10 < cap; i++) o += (size_t)SFmt(out + o, cap - o, " %08lX", refs[i]);
}

static void __fastcall SreUpdHook(u8* drv, void* edx) {
    InterlockedIncrement(&g_srek.updates);
    SreThread* t = &t_sre;
    if (SreNested(t, (unsigned long)(uintptr_t)drv)) {
        InterlockedIncrement(&g_srek.nested);
        if (InterlockedIncrement(&g_srek.lines[2]) <= SRE_NEST_LINES) {
            char st[SRE_REFS * 9 + 8];
            SreStack(st, sizeof(st));
            Log("sacs reentry: driver 0x%08lX update entered again inside its own update (thread %lu, depth %ld); stack:%s",
                (DWORD)(uintptr_t)drv, GetCurrentThreadId(), t->n, st);
        }
    }
    const LONG over = t->over;
    SreEnter(t, (unsigned long)(uintptr_t)drv);
    if (t->over != over) InterlockedIncrement(&g_srek.over);
    for (LONG m = g_srek.maxN; t->n > m && InterlockedCompareExchange(&g_srek.maxN, t->n, m) != m; m = g_srek.maxN) {}
    g_sreUpdOrig(drv, edx);
    SreLeave(t);
}

static void __fastcall SreResetHook(u8* drv, void* edx, void* graph) {
    const SreThread* t = &t_sre;
    const int kind = SreResetKind(t, (unsigned long)(uintptr_t)drv);
    InterlockedIncrement(&g_srek.resets[kind]);
    if (kind != SRE_RESET_PLAIN &&
        InterlockedIncrement(&g_srek.lines[kind == SRE_RESET_OWN ? 0 : 1]) <= (kind == SRE_RESET_OWN ? SRE_OWN_LINES : SRE_OTHER_LINES)) {
        // the driver is the game's live `this`: its graph (+0xC) and walker vector (+0x10 .. +0x14) are read as the reset reads them
        const DWORD oldGraph = *(const DWORD*)(drv + 0xC), wb = *(const DWORD*)(drv + 0x10), we = *(const DWORD*)(drv + 0x14);
        char st[SRE_REFS * 9 + 8];
        SreStack(st, sizeof(st));
        Log("sacs reentry: driver 0x%08lX reset (graph 0x%08lX -> 0x%08lX, %ld walkers) %s (thread %lu, own depth %d, update depth %ld); "
            "stack:%s", (DWORD)(uintptr_t)drv, oldGraph, (DWORD)(uintptr_t)graph, we >= wb ? (long)((we - wb) / 8) : -1L,
            kind == SRE_RESET_OWN ? "INSIDE ITS OWN UPDATE" : "inside another driver's update", GetCurrentThreadId(),
            SreDepthOf(t, (unsigned long)(uintptr_t)drv), t->n, st);
    }
    g_sreResetOrig(drv, edx, graph);
}

static void InstallSacsReentry(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"SacsReentry", L"Enabled", 0, ini)) return;
#ifdef TS3A_TABLE
    if (ts3a_noaddr) { Log("SKIP sacs reentry probe: no address on this build, docs/971"); return; }
#endif
    // both prologues first: nothing is written unless both match (a half-installed probe would count resets with no updates)
    if (!Matches((const void*)(uintptr_t)SRE_UPDATE, kSreUpdPro, sizeof(kSreUpdPro)) ||
        !Matches((const void*)(uintptr_t)SRE_RESET, kSreResetPro, sizeof(kSreResetPro))) {
        Log("SKIP sacs reentry probe: SACS driver update 0x%08lX / reset 0x%08lX differ (another build or mod), nothing written",
            SRE_UPDATE, SRE_RESET);
        return;
    }
    const u8* img = (const u8*)GetModuleHandleW(NULL);
    g_sreLo = (DWORD)(uintptr_t)img;
    g_sreHi = g_sreLo + ((const IMAGE_NT_HEADERS*)(img + ((const IMAGE_DOS_HEADER*)img)->e_lfanew))->OptionalHeader.SizeOfImage;
    // the update first: a reset seen before the update hook is live would only be counted as plain
    if (!InstallDetour("sacs reentry: driver update 0x804580", SRE_UPDATE, kSreUpdPro, sizeof(kSreUpdPro), (void*)SreUpdHook, &g_sreUpdOrig))
        return;
    if (!InstallDetour("sacs reentry: driver reset 0x8047E0", SRE_RESET, kSreResetPro, sizeof(kSreResetPro), (void*)SreResetHook, &g_sreResetOrig)) {
        Log("sacs reentry: reset detour failed; the update detour stays (count only, no reset lines)");
        return;
    }
    g_srek.on = 1;
    Log("OK   sacs reentry probe: SACS driver update 0x%08lX and reset 0x%08lX (log only: a reset inside its own driver's update "
        "is logged with a stack; docs/971)", SRE_UPDATE, SRE_RESET);
}

static void SreLogCounters() {
    if (!g_srek.on) return;
    Log("sacs reentry: updates %ld (nested same driver %ld, deepest %ld, past %d levels %ld); resets %ld plain, %ld inside another "
        "driver's update, %ld INSIDE ITS OWN UPDATE", g_srek.updates, g_srek.nested, g_srek.maxN, SRE_DEPTH, g_srek.over,
        g_srek.resets[SRE_RESET_PLAIN], g_srek.resets[SRE_RESET_OTHER], g_srek.resets[SRE_RESET_OWN]);
}
