// [EaCrashFixes] DeviceListLock (default 1): one lock around EA's device-listener list (docs/handoff/stale-device-listener-1213.md,
// docs/51 §847). Included by ts3native.cpp after cullrace.cpp.
//
// EA bug [verified disassembly, Steam 1.67]: add 0x610500 and remove 0x610550 (both thiscall, ret 4) change the list at device
// wrapper +0xE4 (next) / +0xE8 (prev) without a lock; SimBuilders are added on the sim thread and removed on main. A lost node is
// missing from the forward chain, remove then skips it silently, it is freed as head.prev, and the next add writes into freed memory.
// Node: +0 vtable, +4 next, +8 prev; links point at the neighbour's +4.
//
// Leaf lock: the code under it is DlCheck (plain loads and stores) and EA's two functions, whose only callees are the search
// 0x619B60 and the unlink 0x6104B0 (no further call, allocation or wait in either). Log runs after the unlock.
// The lost / reset walkers (0x610590, 0x610D69) stay as they are: their callbacks are 19 classes of EA code, holding the lock
// during them is not proven free of deadlocks, and a copy of the list could call a listener that was freed meanwhile.
// Renderer bookkeeping only: no Sim state, household rules do not apply.

// Mutants, run with: node tools/harness/run-mutants.ts native/ts3native/devlist.cpp --check "<build and run devlist-test.h alone>"
// mutant: ["no lock", "if (!TryEnterCriticalSection(&g_dlLock)) {", "if (false) {"]
// mutant: ["no check at add", "repaired = DlCheck(", "repaired = !add && DlCheck("]
// mutant: ["no check at remove", "repaired = DlCheck(", "repaired = add && DlCheck("]
// mutant: ["prev damage missed", "if (p[1] != (DWORD)(uintptr_t)last) ok = false;", ""]
// mutant: ["leaving node rescued", "tail - 1 != leaving && ", ""]
// mutant: ["reused tail rescued", "tail[0] == (DWORD)(uintptr_t)head &&", ""]
// mutant: ["unmapped tail read", "Readable(tail - 1, 12) && ", ""]
// mutant: ["tail without vtable rescued", "Readable((const void*)(uintptr_t)tail[-1], 4)", "true"]
// mutant: ["prev not rebuilt", " p[1] = (DWORD)(uintptr_t)last;", ";"]
// mutant: ["tail not rebuilt", "head[1] = (DWORD)(uintptr_t)last;", ""]
// mutant: ["armed on 1.69", "if (!verified)", "if (false)"]
// mutant: ["every repair logged", "InterlockedIncrement(&k.repairs) == 1", "InterlockedIncrement(&k.repairs) >= 1"]
// mutant: ["totals line at every call", "(at && now - at < 60000) ||", ""]

static const DWORD DL_ADD = TS3A(0x00610500), DL_REMOVE = TS3A(0x00610550);
// The one place to switch the hook on for EA 1.69 (second value): only after both functions are compared with a decrypted 1.69 image.
static volatile bool g_dlVerified = TS3A_PICK(true, false, true);
static const u8 kDlAddPrologue[6] = {0x56, 0x57, 0x8B, 0x7C, 0x24, 0x0C};  // push esi; push edi; mov edi,[esp+0xC]
static const u8 kDlRemovePrologue[5] = {0x8B, 0x44, 0x24, 0x04, 0x56};     // mov eax,[esp+4]; push esi

typedef DWORD(__fastcall* DlFn)(u8* device, void* edx, DWORD* node);
static DlFn g_dlAddOrig, g_dlRemoveOrig;
static CRITICAL_SECTION g_dlLock;  // set up by ApplyDevList before the hooks go live
static DWORD g_dlAddTid, g_dlRemoveTid;  // last add / remove, under the lock
struct DlTotals { volatile LONG adds, addsSim, removes, removesSim, waits, repairs, rescued; };
static DlTotals g_dl;  // for the "devlist:" log lines and the selftest
static volatile LONG g_dlLogAt;

struct DlBad { LONG forward; DWORD tail, last, addTid, removeTid; bool rescued; };

// Under the lock. Compares both directions; on damage makes every prev pointer and the tail follow the forward chain, so that no
// reachable pointer names a node the forward chain does not have. A tail lost by an earlier race is linked in again when it is
// not `leaving` and still looks like a listener that ends the list. Only writes to nodes the forward chain reaches, the head and
// that tail, never through a node's own (possibly stale) links. Returns true when something was repaired.
static bool DlCheck(u8* device, const DWORD* leaving, DlBad* bad) {
    DWORD* const head = (DWORD*)(device + 0xE4);  // head[0] next, head[1] prev; a node's link pair has the same shape
    if (!head[0]) return false;  // list not built yet
    bool ok = true, tailSeen = false;
    DWORD* last = head;
    LONG n = 0;
    for (DWORD* p = (DWORD*)(uintptr_t)head[0]; p != head; last = p, p = (DWORD*)(uintptr_t)p[0], n++) {
        if (p[1] != (DWORD)(uintptr_t)last) ok = false;
        if ((DWORD)(uintptr_t)p == head[1]) tailSeen = true;
    }
    if (ok && head[1] == (DWORD)(uintptr_t)last) return false;
    *bad = {n, head[1], (DWORD)(uintptr_t)last, g_dlAddTid, g_dlRemoveTid, false};
    DWORD* const tail = (DWORD*)(uintptr_t)head[1];
    if (!tailSeen && tail != head && Readable(tail - 1, 12) && tail - 1 != leaving && tail[0] == (DWORD)(uintptr_t)head &&
        Readable((const void*)(uintptr_t)tail[-1], 4)) {
        last[0] = (DWORD)(uintptr_t)tail;
        bad->rescued = true;
    }
    last = head;
    for (DWORD* p = (DWORD*)(uintptr_t)head[0]; p != head; last = p, p = (DWORD*)(uintptr_t)p[0]) p[1] = (DWORD)(uintptr_t)last;
    head[1] = (DWORD)(uintptr_t)last;
    return true;
}

// At most one line a minute, written by the add / remove that finds the minute over (the first one writes at once).
static void DlSummary() {
    const LONG at = g_dlLogAt, now = (LONG)(GetTickCount() | 1);  // 0 = no line yet
    if ((at && now - at < 60000) || InterlockedCompareExchange(&g_dlLogAt, now, at) != at) return;
    Log("devlist: adds %ld (sim %ld), removes %ld (sim %ld), waits %ld, repairs %ld, rescued %ld", g_dl.adds, g_dl.addsSim, g_dl.removes, g_dl.removesSim,
        g_dl.waits, g_dl.repairs, g_dl.rescued);
}

static DWORD DlRun(u8* device, void* edx, DWORD* node, bool add) {
    DlTotals& k = g_dl;
    const DWORD self = GetCurrentThreadId();
    DlBad bad = {};
    bool repaired = false;
    DWORD rv = 0;
    if (!TryEnterCriticalSection(&g_dlLock)) {
        InterlockedIncrement(&k.waits);
        EnterCriticalSection(&g_dlLock);
    }
    __try {
        repaired = DlCheck(device, add ? NULL : node, &bad);
        rv = (add ? g_dlAddOrig : g_dlRemoveOrig)(device, edx, node);
        (add ? g_dlAddTid : g_dlRemoveTid) = self;
    } __finally {
        LeaveCriticalSection(&g_dlLock);
    }
    InterlockedIncrement(add ? &k.adds : &k.removes);
    if (self == CrSimTid()) InterlockedIncrement(add ? &k.addsSim : &k.removesSim);
    if (repaired) {
        if (bad.rescued) InterlockedIncrement(&k.rescued);
        if (InterlockedIncrement(&k.repairs) == 1)  // once: later ones only count
            Log("devlist: REPAIRED the device listener list at %s of node %p (vtable 0x%08lX) on tid %lu: tail 0x%08lX, last of %ld forward 0x%08lX, "
                "lost tail %s; last add tid %lu, last remove tid %lu, sim tid %lu",
                add ? "add" : "remove", node, node[0], self, bad.tail, bad.forward, bad.last, bad.rescued ? "linked again" : "dropped", bad.addTid,
                bad.removeTid, CrSimTid());
    }
    DlSummary();
    return rv;
}
static DWORD __fastcall DlAddHook(u8* device, void* edx, DWORD* node) { return DlRun(device, edx, node, true); }
static DWORD __fastcall DlRemoveHook(u8* device, void* edx, DWORD* node) { return DlRun(device, edx, node, false); }

static bool DlArm(bool verified) {
    if (!verified) { Log("SKIP devlist: device listener lock off: 1.69 not verified"); return false; }
    // both or none: a lock on one side only protects nothing, so the second prologue is checked before the first jmp goes in
    if (!Matches((const u8*)(uintptr_t)DL_REMOVE, kDlRemovePrologue, sizeof kDlRemovePrologue)) {
        Log("SKIP devlist: remove 0x%08X bytes differ", DL_REMOVE);
        return false;
    }
    InitializeCriticalSection(&g_dlLock);
    return InstallDetour("device listener add", DL_ADD, kDlAddPrologue, sizeof kDlAddPrologue, (void*)DlAddHook, &g_dlAddOrig) &&
           InstallDetour("device listener remove", DL_REMOVE, kDlRemovePrologue, sizeof kDlRemovePrologue, (void*)DlRemoveHook, &g_dlRemoveOrig);
}
static bool ApplyDevList(const wchar_t* ini) {
    if (GetPrivateProfileIntW(L"EaCrashFixes", L"DeviceListLock", 1, ini) != 1 || !DlArm(g_dlVerified)) return false;
    Log("OK   devlist: device listener add / remove run under one lock");
    return true;
}
