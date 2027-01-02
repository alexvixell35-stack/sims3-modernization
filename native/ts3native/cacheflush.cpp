// [CacheFlush] (docs/12761, export ts3native_cacheflush): the texture caches are forced to the disk when they are closed, not in the middle of
// play while the whole town waits. Default OFF (Enabled=0). Included by ts3native.cpp after
// savewrite.cpp (PatchCalls), pkglock.cpp (LockAcquireFn), routegate.cpp (RgIsSim) and lotstream.cpp (LotHubSubscribe).
//
// EA's package flush (0x4A9B70) holds the package lock (package+0x270) from 0x4A9B84 to 0x4A9C24. It writes the index (+0x90) and the header
// (+0x84), then calls FlushFileBuffers (call 0x4A9BF7 -> 0x4A7630 -> 0x4DB8E0) and only then adds the space of deleted records (package+0x368) to the
// free space (+0x344). It runs 3 s after the last new texture, and again and again while a full cache makes room. Every resource lookup of
// every thread asks each open package and takes that lock first (0x4A94C0), so everybody waits for the disk [verified disassembly].
//
// What the flush protects: after a power cut the index on the disk never names space that was given to another record. Nothing else: a crash of
// the game alone loses nothing, what was written is with the system. Records, index and header carry no checksum, so the game cannot see such damage.
// Mode 1 leaves the flush out and keeps the protection in another way:
//  - Before such a cache is opened, a small marker file is written next to it and forced to the disk ("<cache>.unflushed", during a load or at the
//    start of the game, where nobody plays). No marker on the disk, no flush left out.
//  - Before the file is closed it is flushed for real; then the marker goes. The close function 0x4A8500 (calls 0x4A852C, 0x4A8537) does not hold
//    the package lock there. The third call, 0x4A8EEF, is inside the lock (taken at 0x4A8E1D, given back at 0x4A8EF8), but only a package with
//    byte +0xD set gets there: the constructor clears it (0x4A8FA8) and no other write to it was found in the package code. A safety net only.
//    That a normal quit of the game closes every cache this way is NOT proven: TxfExit says which ones were still open.
//  - A marker found at the next opening: the cache was not closed in order. If the computer was started anew since then, the cache file is deleted
//    and the game makes a new, empty one (EA opens it with OPEN_ALWAYS and writes a new header into an empty file). If not, the data is safe with
//    the system, and the cache is used as it is.
//
// Why not a helper thread: EA opens the file for synchronous use and shares it for reading only (0x4DB4C0). A copied handle is the same file object,
// and Windows lets one call at a time into it: the main thread's next read or write would wait for the flush, with the package lock held. A
// second handle of its own needs write access and is refused.
//
// Limits: simCompositorCache, compositorCache, <world>_sims and <world>_objects (.package), opened for writing with EA's two cache options. Index,
// header, their order and every answer are EA's. Saves and all other packages are not touched. Mode is live (+0x00); 0 = only measure.

struct CacheFlushMode {  // one per mode; offsets within the block
    volatile LONG calls;      // +0x00 flushes of a cache that reached the disk call
    volatile LONG real;       // +0x04 ... forced to the disk there
    volatile LONG skipped;    // +0x08 ... left out until the file is closed
    volatile LONG realUs;     // +0x0C time of the real ones, main thread
    volatile LONG realMaxUs;  // +0x10
    volatile LONG fails;      // +0x14 the system said no
    volatile LONG waits;      // +0x18 questions of other threads that waited 1 ms or more behind such a call
    volatile LONG waitUs;     // +0x1C
    volatile LONG waitMaxUs;  // +0x20
    volatile LONG waits20;    // +0x24 20 ms or more
    volatile LONG waits20Sim; // +0x28 ... on the sim thread
    volatile LONG noMarker;   // +0x2C mode 1: flushed for real because this cache has no marker on the disk
};
struct CacheFlushCounters {
    volatile LONG mode;         // +0x00 live: 0 measure only, 1 leave the flush out until the file is closed
    volatile LONG testDelayMs;  // +0x04 TEST ONLY: sleep inside each real flush at 0x4A9BF7 (0-500)
    volatile LONG on;           // +0x08 all hooks installed
    volatile LONG opened;       // +0x0C caches opened for writing
    volatile LONG markers;      // +0x10 markers written
    volatile LONG keptCaches;   // +0x14 marker found, same system start: cache used as it is
    volatile LONG droppedCaches;// +0x18 marker found from before the last system start: cache deleted
    volatile LONG closeFlushes; // +0x1C real flushes right before the file is closed
    volatile LONG closeUs;      // +0x20
    volatile LONG closeMaxUs;   // +0x24
    volatile LONG closeFails;   // +0x28 that flush failed: the marker stays
    CacheFlushMode m[2];        // +0x2C, +0x5C
};
// Own export block (docs/registry.md); ts3native_counters is unchanged.
extern "C" __declspec(dllexport) CacheFlushCounters ts3native_cacheflush = {};

static const DWORD TXF_FLUSH_SITE = TS3A(0x004A9BF7), TXF_FLUSH = TS3A(0x004A7630);      // FlushFileBuffers under the file lock (thiscall, al)
static const DWORD TXF_CLOSE1 = TS3A(0x004A852C), TXF_CLOSE2 = TS3A(0x004A8537), TXF_CLOSE3 = TS3A(0x004A8EEF), TXF_CLOSE = TS3A(0x004A75C0);  // close the file
static const DWORD TXF_ASK_SITE = TS3A(0x004A94E7), TXF_ACQ = TS3A(0x004E16F0);          // lock call in 0x4A94C0 (thiscall, ret 4)
static const DWORD TXF_OPEN_SLOT = TS3A(0x00FB2618), TXF_OPEN = TS3A(0x004A76E0);        // package vtable 0xFB2600, +0x18: open (thiscall, ret 0Ch)
// push esi ; mov esi,ecx ; push edi ; lea edi,[esi+2A0h]
static const u8 kTxfFlushPro[10] = {0x56, 0x8B, 0xF1, 0x57, 0x8D, 0xBE, 0xA0, 0x02, 0x00, 0x00};

typedef DWORD(__fastcall* TxfFileFn)(u8* pkg, void* edx);
typedef DWORD(__fastcall* TxfOpenFn)(u8* pkg, void* edx, DWORD access, DWORD create, DWORD probe);
static TxfFileFn g_txfFlush = (TxfFileFn)(uintptr_t)TXF_FLUSH, g_txfClose = (TxfFileFn)(uintptr_t)TXF_CLOSE;
static TxfOpenFn g_txfOpen = (TxfOpenFn)(uintptr_t)TXF_OPEN;
static LockAcquireFn g_txfAcq = (LockAcquireFn)(uintptr_t)TXF_ACQ;  // through the game's entry: our other lock hooks see it
static DWORD g_txfPkgVt = TXF_OPEN_SLOT - 0x18;                      // the selftest puts its own in

static void* volatile g_txfLock;     // lock of the package the main thread is forcing to the disk now, NULL = none
static void* volatile g_txfLast;     // lock of the package whose flush reached the disk call last, left out or not
static volatile LONG g_txfSeq;       // how many did
static volatile LONG g_txfArm;       // the mode of that one
static void* volatile g_txfWatch[4]; // locks of the open caches (g_txfSlots)
static volatile LONG g_txfLines[2], g_txfWaitLines[2];
static const LONG kTxfLines = 60;  // of each kind and mode

struct TxfSlot { u8* pkg; bool marker; LONG owed; char name[80]; wchar_t mark[MAX_PATH + 16]; };  // an open cache; owed = flushes left out since it was opened
static TxfSlot g_txfSlots[4];  // simCompositorCache, compositorCache and the two of the town
static SRWLOCK g_txfGate = SRWLOCK_INIT;  // leaf lock for g_txfSlots: nothing is called inside it

static void TxfMax(volatile LONG* m, LONG v) {
    for (LONG cur = *m; v > cur; cur = *m)
        if (InterlockedCompareExchange(m, v, cur) == cur) return;
}
static bool TxfSay(volatile LONG* n, int mode, const char* what) {
    if (n[mode] >= kTxfLines) return false;
    const LONG i = InterlockedIncrement(&n[mode]);
    if (i == kTxfLines) Log("cacheflush: mode %d: %ld %s lines written, the next ones are only counted (see the totals)", mode, kTxfLines, what);
    return i <= kTxfLines;
}

static bool TxfEndsWith(const char* s, int n, const char* end) {
    const int e = (int)strlen(end);
    return n > e && !strcmp(s + n - e, end);
}
// One of the four texture caches? path gets the wide path, name the file name in lower case.
static bool TxfIsCache(const u8* pkg, wchar_t* path, int pathCap, char* name, int cap) {
    name[0] = 0;
    __try {
        if (*(const DWORD*)pkg != g_txfPkgVt || (*(const DWORD*)(pkg + 0x33C) & 0x13) != 0x12) return false;  // EA's options of these caches (0x5BC7E2)
        const wchar_t* const p = *(const wchar_t* const*)(pkg + 0x24);
        if (!p) return false;
        int n = 0, file = 0;
        for (; n < pathCap - 1 && p[n]; n++) {
            path[n] = p[n];
            if (p[n] == L'\\' || p[n] == L'/') file = n + 1;
        }
        path[n] = 0;
        if (p[n]) return false;  // longer than any path the game can open
        int k = 0;
        for (; k < cap - 1 && path[file + k]; k++) {
            const wchar_t c = path[file + k];
            name[k] = c >= L'A' && c <= L'Z' ? (char)(c + 32) : c < 128 ? (char)c : '?';
        }
        name[k] = 0;
        return !path[file + k] && (!strcmp(name, "simcompositorcache.package") || !strcmp(name, "compositorcache.package") ||
                                   TxfEndsWith(name, k, "_sims.package") || TxfEndsWith(name, k, "_objects.package"));
    } __except (EXCEPTION_EXECUTE_HANDLER) { return false; }
}

// --- the marker: when was it written, in which run of the system ---
struct TxfStamp { char boot[40]; ULONGLONG now, start; };  // boot = Linux boot id under Wine, else "-"; now, start = system time and time of the system start (100 ns)
static const char kTxfSign[] = "ts3native cacheflush 1 ";
static const ULONGLONG kTxfMinute = 600000000ull;
static const ULONGLONG kTxfSameStart = 2 * kTxfMinute;  // start times this close are one start: clock corrections and rounding

static void TxfReadBootId(char* out) {  // under Wine the clock may stand still while the machine sleeps, so the start time is no proof there
    strcpy_s(out, 40, "-");
    const HMODULE nt = GetModuleHandleW(L"ntdll.dll");
    if (!nt || !GetProcAddress(nt, "wine_get_version")) return;
    static const wchar_t* const kAt[2] = {L"\\\\?\\unix\\proc\\sys\\kernel\\random\\boot_id", L"Z:\\proc\\sys\\kernel\\random\\boot_id"};
    for (int i = 0; i < 2; i++) {
        const HANDLE f = CreateFileW(kAt[i], GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, 0, NULL);
        if (f == INVALID_HANDLE_VALUE) continue;
        char b[40] = {};
        DWORD n = 0;
        const bool ok = ReadFile(f, b, 36, &n, NULL) && n == 36;
        CloseHandle(f);
        if (ok) { strcpy_s(out, 40, b); return; }
    }
}
static void TxfStampNow(TxfStamp* s) {
    TxfReadBootId(s->boot);
    FILETIME t;
    GetSystemTimeAsFileTime(&t);
    s->now = (ULONGLONG)t.dwHighDateTime << 32 | t.dwLowDateTime;
    s->start = s->now - GetTickCount64() * 10000;
}
// Was the system started anew after `old` was written? In doubt yes: then the cache is only built again. Without boot ids a clock set by more than two
// minutes counts as a new start. A new start is missed only if the clock was set back so that both start times fall within two minutes of each other.
static bool TxfRestarted(const TxfStamp& old, const TxfStamp& cur) {
    if (old.boot[0] != '-' && cur.boot[0] != '-') return strcmp(old.boot, cur.boot) != 0;
    const ULONGLONG apart = cur.start > old.start ? cur.start - old.start : old.start - cur.start;
    return apart > kTxfSameStart || cur.start > old.now;  // the second: the first start was only a moment ago
}
static bool TxfMarkRead(const wchar_t* mark, TxfStamp* s) {
    const HANDLE f = CreateFileW(mark, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
    if (f == INVALID_HANDLE_VALUE) return false;
    char b[128] = {};
    DWORD n = 0;
    const bool ok = ReadFile(f, b, sizeof(b) - 1, &n, NULL) != 0;
    CloseHandle(f);
    memset(s, 0, sizeof(*s));
    return ok && !strncmp(b, kTxfSign, sizeof(kTxfSign) - 1) &&
           sscanf_s(b + sizeof(kTxfSign) - 1, "%39s %llx %llx", s->boot, (unsigned)sizeof(s->boot), &s->now, &s->start) == 3 && s->now;
}
static bool TxfMarkWrite(const wchar_t* mark, const TxfStamp& s) {  // true only when it is on the disk
    const HANDLE f = CreateFileW(mark, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_FLAG_WRITE_THROUGH, NULL);
    if (f == INVALID_HANDLE_VALUE) return false;
    char b[128];
    const int n = _snprintf_s(b, sizeof(b), _TRUNCATE, "%s%s %llx %llx\r\n", kTxfSign, s.boot, s.now, s.start);
    DWORD put = 0;
    const bool ok = n > 0 && WriteFile(f, b, (DWORD)n, &put, NULL) && put == (DWORD)n && FlushFileBuffers(f);
    CloseHandle(f);
    if (!ok) DeleteFileW(mark);
    return ok;
}

static int TxfMode() { return ts3native_cacheflush.mode == 1 ? 1 : 0; }

// Before EA opens the cache: what a marker of an earlier run says, and a marker for this one. True: there is one on the disk;
// fresh = it was written just now.
static bool TxfBeforeOpen(const wchar_t* path, const wchar_t* mark, const char* name, bool* fresh) {
    *fresh = false;
    CacheFlushCounters& k = ts3native_cacheflush;
    TxfStamp cur, old;
    TxfStampNow(&cur);
    if (TxfMarkRead(mark, &old)) {
        if (!TxfRestarted(old, cur)) {
            k.keptCaches++;
            Log("cacheflush: %s was not closed in order, but the system has run on since: nothing is lost, used as it is", name);
            return true;
        }
        const bool gone = DeleteFileW(path) || GetLastError() == ERROR_FILE_NOT_FOUND;
        if (!gone) {  // the old marker stays for the next try; without a fresh one the flush is not left out
            Log("cacheflush: %s was open when the system stopped, and it cannot be deleted (err %lu)", name, GetLastError());
            return false;
        }
        k.droppedCaches++;
        Log("cacheflush: %s was open when the system stopped: deleted, the game builds it again", name);
        DeleteFileW(mark);
    }
    if (TxfMode() != 1) return false;
    if (!TxfMarkWrite(mark, cur)) {
        Log("cacheflush: no marker for %s (err %lu): its flushes stay as in the game", name, GetLastError());
        return false;
    }
    k.markers++;
    return *fresh = true;
}
static bool TxfRemember(u8* pkg, const char* name, const wchar_t* mark, bool marker) {
    AcquireSRWLockExclusive(&g_txfGate);
    TxfSlot* to = NULL;
    for (TxfSlot& s : g_txfSlots)
        if (s.pkg == pkg) { to = &s; break; }
        else if (!s.pkg && !to) to = &s;
    if (to) to->pkg = pkg, to->marker = marker, to->owed = 0, strcpy_s(to->name, name), wcscpy_s(to->mark, mark), g_txfWatch[to - g_txfSlots] = pkg + 0x270;
    ReleaseSRWLockExclusive(&g_txfGate);
    return to != NULL;
}
// Adds one left out flush if this package has a marker on the disk.
static bool TxfOwe(const u8* pkg) {
    bool r = false;
    AcquireSRWLockExclusive(&g_txfGate);
    for (TxfSlot& s : g_txfSlots)
        if (s.pkg == pkg && s.marker) s.owed++, r = true;
    ReleaseSRWLockExclusive(&g_txfGate);
    return r;
}
static bool TxfForget(const u8* pkg, TxfSlot* out) {
    bool r = false;
    AcquireSRWLockExclusive(&g_txfGate);
    for (TxfSlot& s : g_txfSlots)
        if (s.pkg == pkg) *out = s, s.pkg = NULL, g_txfWatch[&s - g_txfSlots] = NULL, r = true;
    ReleaseSRWLockExclusive(&g_txfGate);
    return r;
}

static DWORD __fastcall TxfOpenHook(u8* pkg, void* edx, DWORD access, DWORD create, DWORD probe) {  // vtable slot +0x18
    wchar_t path[MAX_PATH], mark[MAX_PATH + 16];
    char name[80];
    if (!(access & 2) || *(const DWORD*)(pkg + 0x14) || !TxfIsCache(pkg, path, MAX_PATH, name, sizeof(name))) return g_txfOpen(pkg, edx, access, create, probe);
    wcscpy_s(mark, path), wcscat_s(mark, L".unflushed");
    bool fresh;
    const bool marker = TxfBeforeOpen(path, mark, name, &fresh);
    const DWORD r = g_txfOpen(pkg, edx, access, create, probe);
    if (*(const DWORD*)(pkg + 0x14) & 2) {
        ts3native_cacheflush.opened++;
        if (!TxfRemember(pkg, name, mark, marker) && fresh) DeleteFileW(mark);  // a fifth one: EA's own way
        Log("cacheflush: %s open, mode %d, %s", name, TxfMode(), marker ? "marker on the disk" : "no marker");
    } else if (fresh) {  // EA did not open it for writing (another program has it), so nothing is owed. A marker that was there before stays
        DeleteFileW(mark);
        Log("cacheflush: %s was not opened by the game: its new marker is removed", name);
    }
    return r;
}

static void TxfSummary(int m, const char* why) {  // everything counted in this mode since the start of the game
    static LONG s_n[2], s_last[2];
    const CacheFlushCounters& c = ts3native_cacheflush;
    const CacheFlushMode& k = c.m[m];
    const LONG sum = k.calls + k.waits + c.opened + c.closeFlushes;
    if (sum == s_last[m] || ++s_n[m] > 400) return;
    s_last[m] = sum;
    Log("cacheflush: totals of mode %d at %s: %ld flushes, %ld to the disk in %ld ms (longest %ld us), %ld left out, %ld without a marker, %ld failed; others that "
        "waited behind them: 1 ms or more %ld, %ld ms (longest %ld us), 20 ms or more %ld (%ld on the sim thread); all modes: %ld caches opened, %ld markers, %ld kept, "
        "%ld deleted, %ld flushed at the close in %ld ms (longest %ld us), %ld failed", m, why, k.calls, k.real, k.realUs / 1000, k.realMaxUs, k.skipped, k.noMarker,
        k.fails, k.waits, k.waitUs / 1000, k.waitMaxUs, k.waits20, k.waits20Sim, c.opened, c.markers, c.keptCaches, c.droppedCaches, c.closeFlushes, c.closeUs / 1000,
        c.closeMaxUs, c.closeFails);
}

static DWORD __fastcall TxfFlushHook(u8* pkg, void* edx) {  // call 0x4A9BF7, package lock held, index and header written
    wchar_t path[MAX_PATH];
    char name[80];
    if (GetCurrentThreadId() != g_mainTid || !TxfIsCache(pkg, path, MAX_PATH, name, sizeof(name))) return g_txfFlush(pkg, edx);
    const int mode = TxfMode();
    CacheFlushMode& k = ts3native_cacheflush.m[mode];
    k.calls++;
    g_txfArm = mode, g_txfLast = pkg + 0x270;
    InterlockedIncrement(&g_txfSeq);
    if (mode && TxfOwe(pkg)) {
        k.skipped++;
        if (TxfSay(g_txfLines, mode, "flush")) Log("cacheflush: mode 1, %s: flush left out until the file is closed (%ld so far)", name, k.skipped);
        if (k.calls <= 20 || k.calls % 5 == 0) TxfSummary(mode, "a flush");  // a game that is closed hard writes no world quit line
        return 1;
    }
    if (mode) k.noMarker++;
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    InterlockedExchangePointer(&g_txfLock, pkg + 0x270);
    DWORD r = 0;
    __try {
        r = g_txfFlush(pkg, edx);
        if (const LONG ms = Clamp(ts3native_cacheflush.testDelayMs, 0, 500)) Sleep((DWORD)ms);
    } __finally { InterlockedExchangePointer(&g_txfLock, NULL); }
    const LONG us = UsSince(t0);
    k.real++;
    k.realUs += us;
    TxfMax(&k.realMaxUs, us);
    if (!(u8)r) k.fails++;
    if (TxfSay(g_txfLines, mode, "flush")) Log("cacheflush: mode %d, %s: forced to the disk in %ld us%s", mode, name, us, (u8)r ? "" : ", FAILED");
    if (k.calls <= 20 || k.calls % 5 == 0) TxfSummary(mode, "a flush");
    return r;
}

// A question for a cache whose lock somebody else has: does it wait behind a flush? The question may have come before the disk call, during the
// index write: it counts too, in both modes.
static LONG __fastcall TxfAcquireTimed(void* lock, void* edx, const DWORD* deadline) {
    const DWORD tid = GetCurrentThreadId(), owner = (DWORD)(uintptr_t)((const CRITICAL_SECTION*)lock)->OwningThread;
    if (!owner || owner == tid || tid == g_mainTid) return g_txfAcq(lock, edx, deadline);
    const LONG seq = g_txfSeq;
    const bool inside = g_txfLock == lock;
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    const LONG r = g_txfAcq(lock, edx, deadline);
    const LONG us = UsSince(t0);
    if (us < 1000 || !(inside || (g_txfSeq != seq && g_txfLast == lock))) return r;
    CacheFlushMode& k = ts3native_cacheflush.m[g_txfArm ? 1 : 0];
    InterlockedIncrement(&k.waits);
    InterlockedExchangeAdd(&k.waitUs, us);
    TxfMax(&k.waitMaxUs, us);
    const bool sim = RgIsSim(tid);
    if (us >= 20000) {
        InterlockedIncrement(&k.waits20);
        if (sim) InterlockedIncrement(&k.waits20Sim);
        const int m = g_txfArm ? 1 : 0;
        if (TxfSay(g_txfWaitLines, m, "'waited'")) Log("cacheflush: mode %d, thread %lu (%s) waited %ld us behind a flush", m, tid, sim ? "sim" : "other", us);
    }
    return r;
}
// Replaces the lock call at 0x4A94E7. For every other package it is four compares and a jump, and the game's lock code sees the game's return address.
static __declspec(naked) LONG __fastcall TxfAskStub(void*, void*, const DWORD*) {
    __asm {
        cmp ecx, dword ptr [g_txfWatch]
        je timed
        cmp ecx, dword ptr [g_txfWatch + 4]
        je timed
        cmp ecx, dword ptr [g_txfWatch + 8]
        je timed
        cmp ecx, dword ptr [g_txfWatch + 12]
        je timed
        jmp dword ptr [g_txfAcq]
    timed:
        jmp TxfAcquireTimed
    }
}

static DWORD __fastcall TxfCloseHook(u8* pkg, void* edx) {  // calls 0x4A852C, 0x4A8537, 0x4A8EEF: the file is about to be closed
    TxfSlot s;
    if (!TxfForget(pkg, &s) || !s.marker) return g_txfClose(pkg, edx);
    CacheFlushCounters& k = ts3native_cacheflush;
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    const bool ok = *(void* const*)(pkg + 0x260) && (u8)g_txfFlush(pkg, edx);
    const LONG us = UsSince(t0);
    k.closeFlushes++;
    k.closeUs += us;
    TxfMax(&k.closeMaxUs, us);
    const DWORD r = g_txfClose(pkg, edx);
    if (!ok) k.closeFails++;
    else DeleteFileW(s.mark);
    Log("cacheflush: %s closed, %ld flushes had been left out: forced to the disk in %ld us%s", s.name, s.owed, us, ok ? ", marker removed" : ": FAILED, the marker stays");
    return r;
}

static void TxfHub(int kind, const u8*, LONG, void*) {
    if (kind != LH_WORLD_LOAD && kind != LH_WORLD_QUIT) return;
    TxfSummary(TxfMode(), kind == LH_WORLD_LOAD ? "world load" : "world quit");
}

// DLL_PROCESS_DETACH: a normal quit should have closed every cache. Only says what it finds: a marker left here costs the cache after the next
// start of the system. No lock: the other threads are gone, and one may have died with it.
static int TxfExit() {
    if (!ts3native_cacheflush.on) return 0;
    TxfSummary(TxfMode(), "exit");
    int open = 0;
    for (const TxfSlot& s : g_txfSlots)
        if (s.pkg) open++, Log("cacheflush: exit: %s was never closed, %s", s.name, s.marker ? "its marker stays" : "no marker");
    if (!open) Log("cacheflush: exit: every cache was closed (%ld opened, %ld markers, %ld flushed at the close)", ts3native_cacheflush.opened, ts3native_cacheflush.markers, ts3native_cacheflush.closeFlushes);
    return open;
}

static bool ApplyCacheFlush(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"CacheFlush", L"Enabled", 0, ini)) return false;
    CacheFlushCounters& k = ts3native_cacheflush;
    const volatile DWORD at = TXF_FLUSH_SITE;  // volatile: a test the compiler cannot fold on a build whose rows are 0
    if (!at) {
        Log("SKIP cacheflush (docs/12761): the package functions are not mapped on " TS3A_HOST_NAME ": not installed");
        return false;
    }
    DWORD* const slot = (DWORD*)(uintptr_t)TXF_OPEN_SLOT;
    if (!Matches((const void*)(uintptr_t)TXF_FLUSH, kTxfFlushPro, sizeof(kTxfFlushPro)) || !Readable(slot, 4) || *slot != TXF_OPEN) {
        Log("SKIP cacheflush: the file flush or the package open is not the game's own (another hook owns it): not installed");
        return false;
    }
    QueryPerformanceFrequency(&g_qpf);
    k.mode = Clamp(GetPrivateProfileIntW(L"CacheFlush", L"Mode", 1, ini), 0, 1);
    k.testDelayMs = Clamp(GetPrivateProfileIntW(L"CacheFlush", L"TestDelayMs", 0, ini), 0, 500);
    // The calls first, all or nothing. Without the open hook there is no marker, so nothing is ever left out.
    const CallSite sites[5] = {{TXF_CLOSE1, TXF_CLOSE, (void*)TxfCloseHook}, {TXF_CLOSE2, TXF_CLOSE, (void*)TxfCloseHook}, {TXF_CLOSE3, TXF_CLOSE, (void*)TxfCloseHook},
                               {TXF_ASK_SITE, TXF_ACQ, (void*)TxfAskStub}, {TXF_FLUSH_SITE, TXF_FLUSH, (void*)TxfFlushHook}};
    if (!PatchCalls("cacheflush", sites, 5)) return false;
    const DWORD hook = (DWORD)(uintptr_t)&TxfOpenHook;
    k.on = Write(slot, &hook, 4) ? 1 : 0;
    LotHubSubscribe(&TxfHub, NULL);
    Log("%s cacheflush (docs/12761): mode %ld (%s)%s", k.on ? "OK  " : "FAIL", k.mode,
        !k.on ? "the open hook is missing: only measures" : k.mode ? "flush left out until the file is closed" : "only measures",
        k.testDelayMs ? ", TestDelayMs set: TEST ONLY" : "");
    return true;
}
