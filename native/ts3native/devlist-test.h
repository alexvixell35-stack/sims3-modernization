// TestDevList ([EaCrashFixes] DeviceListLock, devlist.cpp, docs/51 §847). Included by selftest.cpp; also builds alone, for the mutants
// (markers in devlist.cpp): cl /EHsc /O2 /MT /DDEVLIST_STANDALONE /Tp devlist-test.h || echo COMPILE FAIL
// No /WX there: a mutant that only leaves a parameter unused would count as killed by the compiler.
// The game's add / remove are stand-ins with the same order of loads and stores and a thread switch between the steps.
#ifdef DEVLIST_STANDALONE
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <assert.h>
#include <stdarg.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef unsigned char u8;
#define TS3A(x) (x)
#define TS3A_PICK(steam, ea, retail) steam
static void (*g_logTap)(const char*);
static void Log(const char* fmt, ...) {
    char b[2048];
    va_list ap;
    va_start(ap, fmt);
    _vsnprintf_s(b, sizeof b, _TRUNCATE, fmt, ap);
    va_end(ap);
    if (g_logTap) g_logTap(b);
}
static bool Readable(const void* p, size_t n) {
    MEMORY_BASIC_INFORMATION m;
    return VirtualQuery(p, &m, sizeof m) && m.State == MEM_COMMIT && !(m.Protect & (PAGE_NOACCESS | PAGE_GUARD)) &&
           (const u8*)p + n <= (const u8*)m.BaseAddress + m.RegionSize;
}
static bool Matches(const void* p, const u8* b, size_t n) { return Readable(p, n) && !memcmp(p, b, n); }
static DWORD CrSimTid() { return 0; }
template <class F> static void* InstallDetour(const char*, DWORD, const u8*, size_t, void*, F*) { return NULL; }
#include "devlist.cpp"
#endif

struct DltNode { DWORD vt, next, prev; };
static u8 g_dltDev[0xF0];
static DltNode g_dltN[5];
static DWORD g_dltVt;
static bool g_dltYield;
static DWORD* DltHead() { return (DWORD*)(g_dltDev + 0xE4); }
static DWORD DltLink(int i) { return (DWORD)(uintptr_t)&g_dltN[i].next; }
static void DltStep() { if (g_dltYield) SwitchToThread(); }
static bool DltFind(DWORD* head, DWORD link) {
    for (DWORD p = head[0]; p != (DWORD)(uintptr_t)head; p = *(volatile DWORD*)(uintptr_t)p)
        if (p == link) return true;
    return false;
}
static DWORD __fastcall DltAdd(u8* device, void*, DWORD* node) {
    volatile DWORD* const head = (DWORD*)(device + 0xE4);
    const DWORD link = (DWORD)(uintptr_t)(node + 1), h = (DWORD)(uintptr_t)head;
    if (DltFind((DWORD*)head, link)) return 0;
    DltStep();
    const DWORD tail = head[1];
    DltStep();
    node[1] = h, node[2] = tail;
    DltStep();
    *(volatile DWORD*)(uintptr_t)tail = link;
    DltStep();
    head[1] = link;
    return 1;
}
static DWORD __fastcall DltRemove(u8* device, void*, DWORD* node) {
    const DWORD link = (DWORD)(uintptr_t)(node + 1);
    if (!DltFind((DWORD*)(device + 0xE4), link)) return 0;  // the game skips a node it does not find, without a word
    DltStep();
    const DWORD next = node[1];
    DltStep();
    const DWORD prev = node[2];
    DltStep();
    *(volatile DWORD*)(uintptr_t)prev = next;
    DltStep();
    ((volatile DWORD*)(uintptr_t)next)[1] = prev;
    return 1;
}
// the list holds exactly nodes `want` (digits), in that order, in both directions
static bool DltIs(const char* want) {
    DWORD* const head = DltHead();
    DWORD last = (DWORD)(uintptr_t)head, p = head[0];
    for (; *want; want++) {
        if (p != DltLink(*want - '0') || ((DWORD*)(uintptr_t)p)[1] != last) return false;
        last = p, p = *(DWORD*)(uintptr_t)p;
    }
    return p == (DWORD)(uintptr_t)head && head[1] == last;
}
static void DltReset(int n) {
    DWORD* const head = DltHead();
    const DWORD h = (DWORD)(uintptr_t)head;
    memset(g_dltN, 0, sizeof g_dltN);
    for (int i = 0; i < 5; i++) g_dltN[i].vt = (DWORD)(uintptr_t)&g_dltVt;
    for (int i = 0; i < n; i++) g_dltN[i].next = i + 1 < n ? DltLink(i + 1) : h, g_dltN[i].prev = i ? DltLink(i - 1) : h;
    head[0] = n ? DltLink(0) : h, head[1] = n ? DltLink(n - 1) : h;
}

// Two threads at once, per round: remove the tail (node 1) and add node 2. Whole result: 0, 2.
static volatile LONG g_dltGo, g_dltDone;
static DlFn g_dltAddFn;
static DWORD WINAPI DltAdder(void*) {
    for (LONG seen = 0;;) {
        while (g_dltGo == seen) SwitchToThread();
        if ((seen = g_dltGo) < 0) return 0;
        g_dltAddFn(g_dltDev, NULL, &g_dltN[2].vt);
        InterlockedExchange(&g_dltDone, seen);
    }
}
static int DltRace(DlFn add, DlFn remove, LONG rounds, bool stopAtFirst) {
    int broken = 0;
    g_dltAddFn = add, g_dltGo = g_dltDone = 0, g_dltYield = true;
    HANDLE t = CreateThread(NULL, 0, DltAdder, NULL, 0, NULL);
    assert(t);
    for (LONG i = 1; i <= rounds && !(broken && stopAtFirst); i++) {
        DltReset(2);
        InterlockedExchange(&g_dltGo, i);
        remove(g_dltDev, NULL, &g_dltN[1].vt);
        while (g_dltDone != i) SwitchToThread();
        if (!DltIs("02")) broken++;
    }
    InterlockedExchange(&g_dltGo, -1);
    WaitForSingleObject(t, INFINITE);
    CloseHandle(t);
    g_dltYield = false;
    return broken;
}

static int g_dltLines, g_dltRepaired, g_dltSkip;
static void DltTap(const char* s) {
    if (strstr(s, "devlist: adds")) g_dltLines++;
    if (strstr(s, "devlist: REPAIRED")) g_dltRepaired++;
    if (strstr(s, "SKIP devlist") && strstr(s, "1.69 not verified")) g_dltSkip++;
}

static void TestDevList() {
    void (*const tap)(const char*) = g_logTap;
    const DlFn add0 = g_dlAddOrig, remove0 = g_dlRemoveOrig;
    g_logTap = DltTap, g_dltLines = g_dltRepaired = g_dltSkip = 0;

    // 1.69: the SKIP line names the reason, nothing is hooked
    assert(!DlArm(false) && g_dltSkip == 1 && g_dlAddOrig == add0 && g_dlRemoveOrig == remove0);

    InitializeCriticalSection(&g_dlLock);
    g_dlAddOrig = DltAdd, g_dlRemoveOrig = DltRemove, g_dlLogAt = 0;
    memset((void*)&g_dl, 0, sizeof g_dl);

    // list not built yet: no walk
    memset(g_dltDev, 0, sizeof g_dltDev);
    DlBad bad = {};
    assert(!DlCheck(g_dltDev, NULL, &bad));

    // healthy list: the game's own result and return value, no repair
    DltReset(0);
    assert(DlAddHook(g_dltDev, NULL, &g_dltN[0].vt) == 1 && DltIs("0") && DlAddHook(g_dltDev, NULL, &g_dltN[0].vt) == 0 && DltIs("0"));
    assert(DlAddHook(g_dltDev, NULL, &g_dltN[1].vt) == 1 && DltIs("01"));
    assert(DlRemoveHook(g_dltDev, NULL, &g_dltN[0].vt) == 1 && DltIs("1") && DlRemoveHook(g_dltDev, NULL, &g_dltN[0].vt) == 0 && DltIs("1"));
    assert(g_dl.adds == 3 && g_dl.removes == 2 && !g_dl.addsSim && !g_dl.repairs && !g_dl.waits && g_dltLines == 1);  // one line a minute

    // lost tail (node 1: head.prev names it, the forward chain does not), then
    auto lose = [](int n) { DltReset(n), g_dltN[n - 2].next = (DWORD)(uintptr_t)DltHead(); };
    // it is removed: dropped, the tail moves back (it is freed after this call)
    lose(2), assert(DlRemoveHook(g_dltDev, NULL, &g_dltN[1].vt) == 0 && DltIs("0") && g_dl.repairs == 1 && !g_dl.rescued);
    // another node is added or removed: the lost tail is linked in again
    lose(2), assert(DlAddHook(g_dltDev, NULL, &g_dltN[2].vt) == 1 && DltIs("012") && g_dl.repairs == 2 && g_dl.rescued == 1);
    lose(3), assert(DlRemoveHook(g_dltDev, NULL, &g_dltN[0].vt) == 1 && DltIs("12") && g_dl.repairs == 3 && g_dl.rescued == 2);
    // node 1 lost with node 2 linked behind it; node 1 is removed: node 2 stays, nothing names node 1
    DltReset(3), g_dltN[0].next = (DWORD)(uintptr_t)DltHead();
    assert(DlRemoveHook(g_dltDev, NULL, &g_dltN[1].vt) == 0 && DltIs("02") && g_dl.rescued == 3);
    // a tail that is freed memory is not linked in: reused (does not end the list), unmapped, or without a vtable
    lose(2), g_dltN[1].next = 0x1234, assert(DlAddHook(g_dltDev, NULL, &g_dltN[2].vt) == 1 && DltIs("02"));
    lose(2), DltHead()[1] = 0x14, assert(DlAddHook(g_dltDev, NULL, &g_dltN[2].vt) == 1 && DltIs("02"));
    lose(2), g_dltN[1].vt = 0, assert(DlAddHook(g_dltDev, NULL, &g_dltN[2].vt) == 1 && DltIs("02") && g_dl.rescued == 3);
    // only a prev pointer is damaged
    DltReset(3), g_dltN[1].prev = 0x1234;
    assert(DlAddHook(g_dltDev, NULL, &g_dltN[3].vt) == 1 && DltIs("0123") && g_dl.repairs == 8 && g_dl.rescued == 3);
    assert(g_dltRepaired == 1);  // logged once, counted always

    // the race itself: without the lock it loses a node, with it never
    const int raw = DltRace(DltAdd, DltRemove, 200000, true);
    assert(raw > 0);
    const int locked = DltRace(DlAddHook, DlRemoveHook, 3000, false);
    assert(locked == 0 && g_dl.repairs == 8 && g_dl.waits > 0);
    printf("ok   devlist: race broke the list without the lock, 0 of 3000 rounds with it (%ld waits)\n", g_dl.waits);

    DeleteCriticalSection(&g_dlLock);
    g_dlAddOrig = add0, g_dlRemoveOrig = remove0, g_logTap = tap;
}
#ifdef DEVLIST_STANDALONE
// a mutant can leave a list that never ends
static DWORD WINAPI DltWatchdog(void*) {
    Sleep(10000);
    fputs("devlist-test: TIMEOUT\n", stderr);
    TerminateProcess(GetCurrentProcess(), 3);
    return 0;
}
int main() {
    CloseHandle(CreateThread(NULL, 0, DltWatchdog, NULL, 0, NULL));
    _set_error_mode(_OUT_TO_STDERR), _set_abort_behavior(0, _WRITE_ABORT_MSG | _CALL_REPORTFAULT);
    const int raw = DltRace(DltAdd, DltRemove, 3000, false);
    printf("without the lock: %d of 3000 rounds broken\n", raw);
    TestDevList();
    return 0;
}
#endif
