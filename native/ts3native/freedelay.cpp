// [FreeDelay] (docs/913): delayed free on EA's main heap, production mode of the [UafCheck] idea (docs/539 §17). Default off.
// Prior art: psycho (a Fallout New Vegas heap replacer) holds every free in a per-thread ring for ~30 frames and reported that
// this ended its IO-thread use-after-free crashes. Here: a free of a plain in-use main-heap block ([0x11CB864], alloc.cpp
// layout) of MinSize..MaxSize user bytes is not handed to EA at once. It goes into the freeing thread's own ring with its free
// tick; the block's bytes are left as they are (no poison, no header change: EA still sees it in use). A stale reader inside
// the hold window therefore reads the old object instead of a reused one or EA's free-list links.
// Release: each push first hands the ring's own entries older than HoldMs back to EA (the real Free, outside our lock); a
// ring whose thread stopped freeing is swept by whichever thread passes the shared 250 ms gate (entries older than HoldMs).
// Caps: MaxMB held bytes in all rings (over it the pushing thread releases its oldest, else the free passes through) and
// 16384 entries a ring (full: the oldest go). Low memory (free 32-bit address space under LowVaMB, checked once a second):
// every ring is drained and holding pauses for 10 s. World quit .. world load (userdiag.cpp lines; ts3native only): drained
// at both ends, nothing held between, so no block is ever held across a world unload / load.
// Locks: one SRW lock a ring, taken by its own thread on every push (uncontended) and by a sweeper with TryAcquire only; the
// real Free (EA's heap CRITICAL_SECTION) is never called while a ring lock is held, so the two lock orders never meet.
// Mode=0: count only (frees, bytes and a size histogram of main-heap frees a minute; nothing held), to size the hold.
// Double frees: a block EA frees twice while held sits in a ring twice; before every real free the block must still be a plain
// in-use chunk, else the release is skipped and counted (fdDup). EA's own double free stays EA's (vanilla frees it twice too).
// Exit: blocks still held when the process ends are never freed (EA's heap shutdown takes its cores back).
// Included by ts3native.cpp after uafcheck.cpp, which calls FdFree from its one EA Free detour (0x4E5920).
typedef void(__fastcall* FdFreeFn)(void* heap, void* edx, void* p);
static const DWORD kFdRingN = 16384;  // entries a ring (12 bytes each, 192 KB, allocated only in Mode=1)
static const LONG kFdRings = 64;
struct FdEnt { DWORD p, ch, tick; };
// Per-thread counters, written by the owner only (plain adds); the minute line sums every ring (racy reads of monotonic counts).
struct FdCnt { ULONGLONG bytes; DWORD frees, held, passSize, passCap, passPause, hist[6]; };
// state: 1 owned by thread tid, 2 its thread ended (FLS callback; drained by the sweeps), 0 empty and free for a new thread.
struct FdRing { SRWLOCK lock; volatile LONG state; DWORD head, n, tid, peakN, maxAge; FdCnt c; FdEnt* e; };
static FdRing* g_fdRing[kFdRings];
static volatile LONG g_fdRingN;
static __declspec(thread) FdRing* t_fdRing;  // (FdRing*)1: no ring left, this thread is not counted and passes through
static DWORD g_fdFls = FLS_OUT_OF_INDEXES;   // its callback hands a ring back when the thread ends
static SRWLOCK g_fdRingLock = SRWLOCK_INIT;  // ring hand-out (once per thread)
static bool g_fdOn;
static int g_fdMode;
static DWORD g_fdHoldMs = 500, g_fdMaxBytes = 16u << 20, g_fdMin = 64, g_fdMax = 65536, g_fdLowVa = 256u << 20;
static void* const* g_fdHeapAt = (void* const*)(uintptr_t)TS3A(0x011CB864);
static FdFreeFn g_fdFree;               // EA's Free (the detour's continuation)
static volatile LONG g_fdBytes;         // held bytes, all rings
static volatile LONG g_fdPause;         // 1 = world quit .. world load, 2 = low memory (until g_fdPauseEnd)
static volatile DWORD g_fdPauseEnd, g_fdSweepAt, g_fdVaAt, g_fdLogAt;
static volatile LONG g_fdDup, g_fdLowVaN, g_fdNoRing, g_fdPeakKb;  // rare events: shared
static FdCnt g_fdLast;                  // the minute line's previous sums (the logging thread only, behind the gate)

static bool FdPlain(DWORD p, DWORD* chunk) {  // plain in-use main-heap chunk (uafcheck.cpp UafWanted's test, no size filter)
    const DWORD hdr = *(const DWORD*)(uintptr_t)(p - 0xC), ch = hdr & 0x7FFFFFF8;
    if ((hdr & 0x80000006) || (ch & 0xF) || ch < 0x20) return false;
    if (!(*(const DWORD*)(uintptr_t)(p - 0x10 + ch + 4) & 1)) return false;
    return *chunk = ch, true;
}
static void FdMax(volatile LONG* v, LONG n) {
    for (LONG o = *v; n > o; o = *v) if (InterlockedCompareExchange(v, n, o) == o) break;
}
static int FdBucket(DWORD user) { return user <= 64 ? 0 : user <= 256 ? 1 : user <= 1024 ? 2 : user <= 4096 ? 3 : user <= 65536 ? 4 : 5; }
static bool FdLock(FdRing* r) {  // never waits long (the owner may be suspended by the GC while pushing)
    for (int i = 0; i < 64; i++) { if (TryAcquireSRWLockExclusive(&r->lock)) return true; YieldProcessor(); }
    return false;
}
// Pops up to `max` entries of `r` (caller holds its lock): those older than `age` ms (all when age == 0) and, with `cap`, the
// oldest while the byte cap (within 64 KB) or a full ring needs room. Returns the count; *bytes = their chunk bytes.
static int FdPop(FdRing* r, FdEnt* out, int max, DWORD now, DWORD age, bool cap, DWORD* bytes) {
    int no = 0;
    DWORD b = 0;
    while (r->n && no < max) {
        const FdEnt& e = r->e[r->head];
        const DWORD a = now - e.tick;
        if (age && a < age && !(cap && ((DWORD)g_fdBytes - b + 0x10000 > g_fdMaxBytes || r->n == kFdRingN))) break;
        if (a > r->maxAge) r->maxAge = a;
        out[no++] = e, b += e.ch;
        r->n--, r->head = r->head + 1 == kFdRingN ? 0 : r->head + 1;
    }
    return *bytes = b, no;
}
static void FdRelease(const FdEnt* e, int n) {  // no ring lock held here
    void* heap = *g_fdHeapAt;
    for (int i = 0; i < n; i++) {
        DWORD ch;
        if (!FdPlain(e[i].p, &ch) || ch != e[i].ch) { InterlockedIncrement(&g_fdDup); continue; }  // freed meanwhile (a double free)
        g_fdFree(heap, NULL, (void*)(uintptr_t)e[i].p);
    }
}
static void FdDrainAll(const char* why, DWORD age) {  // every ring (TryAcquire; a busy ring is left for its own thread)
    FdEnt buf[256];
    LONG total = 0;
    const DWORD now = GetTickCount();
    for (LONG i = 0, n = g_fdRingN < kFdRings ? g_fdRingN : kFdRings; i < n; i++) {
        FdRing* r = g_fdRing[i];
        if (!r || !r->e || !r->state) continue;
        for (int k = 0; k < 256; k++) {
            if (!FdLock(r)) break;
            DWORD b;
            const int no = FdPop(r, buf, 256, now, age, false, &b);
            ReleaseSRWLockExclusive(&r->lock);
            InterlockedExchangeAdd(&g_fdBytes, -(LONG)b);
            FdRelease(buf, no), total += no;
            if (no < 256) break;
        }
        if (r->state == 2 && !r->n && FdLock(r)) {  // its thread ended and it is empty: free for the next new thread
            if (!r->n) InterlockedCompareExchange(&r->state, 0, 2);
            ReleaseSRWLockExclusive(&r->lock);
        }
    }
    if (why) Log("free delay: drained %ld block(s) at %s; held now %ld KB", total, why, (LONG)g_fdBytes >> 10);
}
static void FdSum(FdCnt* t, DWORD* peakN, DWORD* maxAge, LONG* rings) {  // every ring's counters (racy reads, fine for a log)
    memset(t, 0, sizeof(*t));
    *peakN = *maxAge = 0, *rings = 0;
    for (LONG i = 0, n = g_fdRingN < kFdRings ? g_fdRingN : kFdRings; i < n; i++) {
        FdRing* r = g_fdRing[i];
        if (!r) continue;
        const FdCnt& c = r->c;
        t->bytes += c.bytes, t->frees += c.frees, t->held += c.held, t->passSize += c.passSize, t->passCap += c.passCap, t->passPause += c.passPause;
        for (int k = 0; k < 6; k++) t->hist[k] += c.hist[k];
        if (r->peakN > *peakN) *peakN = r->peakN;
        if (r->maxAge > *maxAge) *maxAge = r->maxAge;
        r->maxAge = 0;
        if (c.frees) ++*rings;
    }
}
static void FdMinuteLog(DWORD elapsed) {
    FdCnt t;
    DWORD peakN, maxAge;
    LONG rings;
    FdSum(&t, &peakN, &maxAge, &rings);
    const FdCnt& l = g_fdLast;
    const DWORD secs = elapsed / 1000 ? elapsed / 1000 : 1, fr = t.frees - l.frees, kb = (DWORD)((t.bytes - l.bytes) >> 10);
    Log("free delay (mode %d): last %lu s: %lu frees %lu KB (%lu/s, %lu KB/s) on %ld thread(s); user bytes <=64 %lu, <=256 %lu, <=1K %lu, "
        "<=4K %lu, <=64K %lu, larger %lu; held %lu, passed size %lu cap %lu pause %lu; double-free skips %ld, low-memory drains %ld, untracked "
        "threads %ld; now %ld KB held, peak %ld KB / %lu blocks a ring, longest hold %lu ms",
        g_fdMode, secs, fr, kb, fr / secs, kb / secs, rings, t.hist[0] - l.hist[0], t.hist[1] - l.hist[1], t.hist[2] - l.hist[2], t.hist[3] - l.hist[3],
        t.hist[4] - l.hist[4], t.hist[5] - l.hist[5], t.held - l.held, t.passSize - l.passSize, t.passCap - l.passCap, t.passPause - l.passPause,
        (LONG)g_fdDup, (LONG)g_fdLowVaN, (LONG)g_fdNoRing, (LONG)g_fdBytes >> 10, (LONG)g_fdPeakKb, peakN, maxAge);
    g_fdLast = t;
}
// Once a second by whichever thread frees first after the gate: the address-space check and, each minute, the line.
static void FdHousekeep(DWORD now) {
    const DWORD at = g_fdVaAt;
    if ((LONG)(now - at) < 0 || InterlockedCompareExchange((volatile LONG*)&g_fdVaAt, (LONG)(now + 1000), (LONG)at) != (LONG)at) return;
    if (g_fdMode && g_fdLowVa) {
        MEMORYSTATUSEX ms = {};
        ms.dwLength = sizeof(ms);
        if (GlobalMemoryStatusEx(&ms) && ms.ullAvailVirtual < g_fdLowVa) {
            if (g_fdPause != 2) InterlockedIncrement(&g_fdLowVaN), Log("free delay: low address space (%lu MB free < LowVaMB): draining, holding paused 10 s", (DWORD)(ms.ullAvailVirtual >> 20));
            g_fdPauseEnd = now + 10000, InterlockedExchange(&g_fdPause, 2);
            FdDrainAll(NULL, 0);
        } else if (g_fdPause == 2 && (LONG)(now - g_fdPauseEnd) >= 0) InterlockedCompareExchange(&g_fdPause, 0, 2);
    }
    if ((LONG)(now - g_fdLogAt) >= 60000) {
        const DWORD el = now - g_fdLogAt;
        g_fdLogAt = now, FdMinuteLog(el);
    }
}
static void WINAPI FdThreadGone(void* p) {  // FLS callback on thread exit: no free here (the process may be ending)
    if (p) InterlockedExchange(&((FdRing*)p)->state, 2);
}
static FdRing* FdMyRing() {
    FdRing* r = t_fdRing;
    if (r) return r == (FdRing*)1 ? NULL : r;
    AcquireSRWLockExclusive(&g_fdRingLock);
    const LONG n = g_fdRingN;
    for (LONG i = 0; i < n && !r; i++)  // a ring an ended thread left (empty), else a new one
        if (g_fdRing[i]->state == 0 || (g_fdRing[i]->state == 2 && !g_fdRing[i]->e)) r = g_fdRing[i];  // Mode=0 rings hold nothing
    if (!r && n < kFdRings) {
        r = (FdRing*)VirtualAlloc(NULL, sizeof(FdRing) + (g_fdMode ? kFdRingN * sizeof(FdEnt) : 0), MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
        if (r) {
            InitializeSRWLock(&r->lock);
            r->e = g_fdMode ? (FdEnt*)(r + 1) : NULL;
            g_fdRing[n] = r, InterlockedIncrement(&g_fdRingN);  // published whole: sweepers read g_fdRingN first
        }
    }
    if (r) r->tid = GetCurrentThreadId(), InterlockedExchange(&r->state, 1);  // empty: n is 0 in state 0
    ReleaseSRWLockExclusive(&g_fdRingLock);
    if (!r) return InterlockedIncrement(&g_fdNoRing), t_fdRing = (FdRing*)1, nullptr;
    if (g_fdFls != FLS_OUT_OF_INDEXES) FlsSetValue(g_fdFls, r);
    return t_fdRing = r;
}
// From the EA Free detour (any thread). true = held (EA's Free must not run now).
static bool FdFree(void* heap, void* ptr) {
    const DWORD p = (DWORD)(uintptr_t)ptr;
    DWORD ch;
    if (!p || heap != *g_fdHeapAt || !FdPlain(p, &ch)) return false;
    FdRing* r = FdMyRing();
    if (!r) return false;
    const DWORD now = GetTickCount(), user = ch - 0x10;
    r->c.frees++, r->c.bytes += ch, r->c.hist[FdBucket(user)]++;
    FdHousekeep(now);
    if (!g_fdMode) return false;
    if (user < g_fdMin || user > g_fdMax) return r->c.passSize++, false;
    if (g_fdPause) return r->c.passPause++, false;
    FdEnt out[16];
    int no = 0;
    DWORD outB = 0;
    bool in = false;
    if (FdLock(r)) {
        no = FdPop(r, out, 16, now, g_fdHoldMs, true, &outB);
        if (r->n < kFdRingN && (DWORD)g_fdBytes - outB + ch <= g_fdMaxBytes) {
            DWORD t = r->head + r->n;
            r->e[t >= kFdRingN ? t - kFdRingN : t] = {p, ch, now};
            if (++r->n > r->peakN) r->peakN = r->n;
            in = true;
        }
        ReleaseSRWLockExclusive(&r->lock);
    }
    const LONG held = InterlockedExchangeAdd(&g_fdBytes, (in ? (LONG)ch : 0) - (LONG)outB) + (in ? (LONG)ch : 0) - (LONG)outB;
    if (in) r->c.held++, FdMax(&g_fdPeakKb, held >> 10);
    else r->c.passCap++;
    FdRelease(out, no);
    // idle rings: entries of threads that stopped freeing, by the first thread past the 250 ms gate
    const DWORD at = g_fdSweepAt;
    if ((LONG)(now - at) >= 0 && InterlockedCompareExchange((volatile LONG*)&g_fdSweepAt, (LONG)(now + 250), (LONG)at) == (LONG)at) FdDrainAll(NULL, g_fdHoldMs);
    return in;
}
// userdiag.cpp world lines: drain at world quit and world load; hold nothing in between.
static void FdWorldEvent(bool quit) {
    if (!g_fdOn || !g_fdMode) return;
    if (quit) InterlockedExchange(&g_fdPause, 1);
    else InterlockedCompareExchange(&g_fdPause, 0, 1);
    FdDrainAll(quit ? "world quit" : "world load", 0);
}
static void FdSessionLog() {
    if (!g_fdOn) return;
    FdCnt t;
    DWORD peakN, maxAge;
    LONG rings;
    FdSum(&t, &peakN, &maxAge, &rings);
    Log("free delay session (mode %d): %lu frees %lu MB on %ld thread(s), held %lu, passed size %lu cap %lu pause %lu; double-free skips %ld, "
        "low-memory drains %ld; peak %ld KB / %lu blocks a ring; user bytes <=64 %lu, <=256 %lu, <=1K %lu, <=4K %lu, <=64K %lu, larger %lu",
        g_fdMode, t.frees, (DWORD)(t.bytes >> 20), rings, t.held, t.passSize, t.passCap, t.passPause, (LONG)g_fdDup, (LONG)g_fdLowVaN, (LONG)g_fdPeakKb,
        peakN, t.hist[0], t.hist[1], t.hist[2], t.hist[3], t.hist[4], t.hist[5]);
}
// Reads [FreeDelay]; the caller installs the detour (ts3native: uafcheck.cpp UafHookInstall) and sets g_fdFree.
static bool FdReadIni(const wchar_t* ini) {
    if (GetPrivateProfileIntW(L"FreeDelay", L"Enabled", 0, ini) <= 0) return false;
    g_fdMode = GetPrivateProfileIntW(L"FreeDelay", L"Mode", 1, ini) > 0 ? 1 : 0;
    g_fdHoldMs = (DWORD)Clamp((int)GetPrivateProfileIntW(L"FreeDelay", L"HoldMs", 500, ini), 16, 10000);
    g_fdMaxBytes = (DWORD)Clamp((int)GetPrivateProfileIntW(L"FreeDelay", L"MaxMB", 16, ini), 1, 128) << 20;
    g_fdMin = (DWORD)Clamp((int)GetPrivateProfileIntW(L"FreeDelay", L"MinSize", 64, ini), 0, 1 << 20);
    g_fdMax = (DWORD)Clamp((int)GetPrivateProfileIntW(L"FreeDelay", L"MaxSize", 65536, ini), 16, 1 << 24);
    g_fdLowVa = (DWORD)Clamp((int)GetPrivateProfileIntW(L"FreeDelay", L"LowVaMB", 256, ini), 0, 2048) << 20;
    g_fdLogAt = g_fdVaAt = g_fdSweepAt = GetTickCount();
    if (g_fdFls == FLS_OUT_OF_INDEXES) g_fdFls = FlsAlloc(FdThreadGone);
    return true;
}
static void FdLogOn(const char* how) {
    Log("free delay %s (docs/913): mode %d (%s), main heap [0x11CB864] blocks %lu-%lu bytes held %lu ms in per-thread rings (%lu entries), "
        "cap %lu MB, low-memory drain under %lu MB free address space; drained at world quit / world load",
        how, g_fdMode, g_fdMode ? "hold" : "count only", g_fdMin, g_fdMax, g_fdHoldMs, kFdRingN, g_fdMaxBytes >> 20, g_fdLowVa >> 20);
}
