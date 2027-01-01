// [CondemnedCount] Enabled=1 (docs/12740 §2, default 0): a count, nothing is changed.
// The render system [0x11D1530] keeps a vector "CondemnedResources" (+0x228 begin, +0x22C end, +0x230 capacity): models, vertex and index buffers
// whose last reference went away off the main thread. The push 0x6E3BF0 (its only callers are the last-release slots 0x6D8BA0, 0x6D8FE0, 0x6D9130
// and 0x6D92E0) answers false on the main thread, else it appends with no lock; the drain 0x6E3540 walks and shrinks the vector on the main thread
// every frame (0x6E36AA) and empties it in two flushes (argument 1: 0x6E3764, 0x6E3A0F), no lock either [verified disassembly]. Whether anything in
// the game really gives up a last reference off the main thread is not known from the code. This counts it, with who did it and the largest vector
// a drain found. No push in a long session = the missing lock does not matter.
// Included by ts3native.cpp after crashfx.cpp (FxThr, FxIsCode).
struct CondemnedCounters { volatile LONG on, mainAsks, pushSim, pushOther, drains, flushes, drainOff, maxDrain, maxFlush, fromFull; };
// Own export block (docs/registry.md)
extern "C" __declspec(dllexport) CondemnedCounters ts3native_condemned = {0, 0, 0, 0, 0, 0, 0, 0, 0, 0};
static const DWORD kCdPush = TS3A(0x006E3BF0), kCdDrain = TS3A(0x006E3540);  // EA 1.69 and retail 1.67: row 0 (SKIP below)
// All four slots are called by the engine's shared Release 0x731D40 (vtable +4 of their classes, in three of them through the jmp at 0x5B07A0): this is
// where its call at 0x731D89 comes back to. Same for every push, so the caller to name is the one above it.
static const DWORD kCdRelRet = TS3A(0x00731D8B);
static const u8 kCdPushPro[] = {0x56, 0x57, 0x8B, 0xF1, 0xFF, 0x15, 0x58, 0x51, 0xF9, 0x00};  // push esi ; push edi ; mov esi,ecx ; call [GetCurrentThreadId]
static const u8 kCdDrainPro[] = {0x80, 0x7C, 0x24, 0x04, 0x00};                                // cmp byte [esp+4],0
typedef DWORD(__fastcall* CdPushFn)(u8* self, void* edx, const DWORD* res);  // thiscall, ret 4, al = taken over
typedef void(__fastcall* CdDrainFn)(u8* self, void* edx, DWORD flush);       // thiscall, ret 4
static CdPushFn g_cdPush;
static CdDrainFn g_cdDrain;
struct CdFrom { DWORD slot, rel, up; LONG n; };  // the last-release slot, who gave up the reference, the next code word on the stack above
static CdFrom g_cdFrom[16];
static SRWLOCK g_cdLock = SRWLOCK_INIT;
static volatile LONG g_cdSaid;
static const LONG kCdLines = 20;

static DWORD __fastcall CdPushHook(u8* self, void* edx, const DWORD* res) {
    const DWORD* const sp = (const DWORD*)_AddressOfReturnAddress();
    const DWORD vt = res[0];  // read first: once it is in the vector, the main thread may free it
    const DWORD r = g_cdPush(self, edx, res);
    CondemnedCounters& k = ts3native_condemned;
    if (!(r & 0xFF)) { InterlockedIncrement(&k.mainAsks); return r; }
    const DWORD tid = GetCurrentThreadId();
    InterlockedIncrement(tid == *(const volatile DWORD*)g_rtSimTidSlot ? &k.pushSim : &k.pushOther);
    // the slot's frame: our return address, res, its saved esi, its return address; then the shared Release's: saved edi, saved esi, its return address
    const int at = sp[3] == kCdRelRet ? 6 : 3;
    CdFrom f = {sp[0], sp[at], 0, 1};
    const DWORD* const top = (const DWORD*)(uintptr_t)__readfsdword(4);  // the end of this thread's stack
    for (const DWORD* p = sp + at + 1; p < top && p < sp + 64; p++) if (FxIsCode(*p)) { f.up = *p; break; }
    AcquireSRWLockExclusive(&g_cdLock);
    CdFrom* kept = NULL;
    for (CdFrom& e : g_cdFrom) {
        if (!e.n) { e = f, kept = &e; break; }
        if (e.slot == f.slot && e.rel == f.rel && e.up == f.up) { e.n++, kept = &e; break; }
    }
    ReleaseSRWLockExclusive(&g_cdLock);
    if (!kept) InterlockedIncrement(&k.fromFull);
    if (InterlockedIncrement(&g_cdSaid) <= kCdLines)
        Log("condemned: push on thread %lu (%s): resource %p, vtable 0x%08lX, slot 0x%08lX, released from 0x%08lX, above it perhaps 0x%08lX", tid, FxThr(tid), res, vt,
            f.slot, f.rel, f.up);
    return r;
}
static void __fastcall CdDrainHook(u8* self, void* edx, DWORD flush) {
    const DWORD b = *(const volatile DWORD*)(self + 0x228), e = *(const volatile DWORD*)(self + 0x22C);
    const LONG n = e > b ? (LONG)((e - b) >> 2) : 0;
    CondemnedCounters& k = ts3native_condemned;
    const bool all = (flush & 0xFF) != 0;
    InterlockedIncrement(all ? &k.flushes : &k.drains);
    if (GetCurrentThreadId() != g_mainTid) InterlockedIncrement(&k.drainOff);
    volatile LONG& top = all ? k.maxFlush : k.maxDrain;
    if (n > top) top = n;  // one thread drains (drainOff says if not)
    g_cdDrain(self, edx, flush);
}
// world load / quit (userdiag.cpp, sim thread)
static void CdSummary(const char* why) {
    static LONG s_n;
    const CondemnedCounters& k = ts3native_condemned;
    if (!k.on || ++s_n > 50) return;
    Log("condemned: totals at %s: pushes on the sim thread %ld, on other threads %ld (main thread asked %ld times, never pushes); %ld drains, largest vector "
        "%ld; %ld flushes, largest %ld; drains not on the main thread %ld", why, k.pushSim, k.pushOther, k.mainAsks, k.drains, k.maxDrain, k.flushes, k.maxFlush,
        k.drainOff);
    for (int i = 0; i < 16; i++) {
        AcquireSRWLockShared(&g_cdLock);
        const CdFrom f = g_cdFrom[i];
        ReleaseSRWLockShared(&g_cdLock);
        if (!f.n) break;
        Log("condemned:   %ld pushes by slot 0x%08lX, released from 0x%08lX, above it perhaps 0x%08lX", f.n, f.slot, f.rel, f.up);
    }
    if (k.fromFull) Log("condemned:   %ld pushes from further places (16 are kept)", k.fromFull);
}
static bool ApplyCondemnedCount(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"CondemnedCount", L"Enabled", 0, ini)) return false;
    const volatile DWORD at[2] = {kCdPush, kCdDrain};  // volatile: see ApplyPresetTableLock
    if (!at[0] || !at[1]) {
        Log("SKIP condemned count (docs/12740): push and drain are not mapped on " TS3A_HOST_NAME ": not installed");
        return false;
    }
    if (!Matches((const void*)(uintptr_t)at[0], kCdPushPro, sizeof(kCdPushPro)) || !Matches((const void*)(uintptr_t)at[1], kCdDrainPro, sizeof(kCdDrainPro))) {
        Log("SKIP condemned count: the bytes of push or drain differ (another hook owns it): not installed");
        return false;
    }
    const bool push = InstallDetour("condemned count push 0x6E3BF0", at[0], kCdPushPro, sizeof(kCdPushPro), (void*)CdPushHook, &g_cdPush) != NULL;
    const bool drain = InstallDetour("condemned count drain 0x6E3540", at[1], kCdDrainPro, sizeof(kCdDrainPro), (void*)CdDrainHook, &g_cdDrain) != NULL;
    ts3native_condemned.on = push && drain ? 1 : 0;
    Log("%s condemned count (docs/12740): pushes off the main thread and the vector size at each drain are counted, nothing is changed",
        push && drain ? "OK  " : push || drain ? "PART" : "SKIP");
    return push || drain;
}
