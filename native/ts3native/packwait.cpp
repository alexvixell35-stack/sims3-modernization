// [PackWait] (docs/12758, export ts3native_packwait): other threads may ask the outfit texture cache "do you have this key?" while the
// main thread packs and writes one texture into it. Default OFF (Enabled=0). Included by ts3native.cpp after lanea.cpp (LotHubSubscribe).
//
// EA's close of a written record (0x4A8E00) holds the package lock (package+0x270) over the whole of 0x4A8910: it takes the old index entry
// out, packs the data (call 0x4A8A55), reserves room (0x4A8A73), writes it with a blocking WriteFile (call 0x4A8A89; data that does not
// shrink enough is written as it is, call 0x4A8B32) and then puts the new entry in. Every resource lookup of every thread asks each open package in turn (0x4AFFC0 -> 0x4A94C0), and 0x4A94C0 takes the same lock
// first. So a script that asks for an animation waits for a texture on its way to the disk [verified disassembly; waits up to 407 ms in logs].
//
// The package lock is NOT released. A record that is being closed is still in the package's tree of open records, and a commit, a close, a
// flush or a compaction on another thread would take it a second time. Instead only the pure question is answered past the lock: no record is
// wanted (out == NULL), the key is not the one being written, and the package is inside one of these calls. In there EA's code touches
// no index, and EA's own search in this kind of index (0x4ABE50) only reads. g_pwGate keeps the two apart: the window opens and closes under
// it, and a question is answered whole under it, so no answer runs while the main thread changes the index. Everything else (real reads, the
// key being written, a second writer, close, flush, compaction, save) goes to EA's function and waits for the lock as before.
// A question that comes while no window is open (usually during the packing) does not go to EA's lock, where it would sit through the write too:
// it waits on g_pwTurn for the next window or for the end of the record. The main thread signals both, whatever happens, and it waits for
// nothing of the asker that it does not wait for in EA's code as well. Two things of EA's lock wait are kept by hand there: the thread that
// starts route jobs still runs the route worker's script calls while it waits (as LockAcquireAsync does for every lock), and the wait still
// shows in the "lock holders" and "hitch" lines ([HitchAttr]).
// A question that comes just before the record starts must not fall into EA's blocking lock either: for a package seen as such a cache it tries
// the lock (EA's own acquire with an expired deadline, as [PkgLock] does) and looks again, for 2 ms; only then does it block as in EA's code. If a
// record starts after that, the question waits for all of it: counted apart as "late".
//
// Counters are kept per mode (the live mode when the call came; a record keeps the mode it started with), so that a test that switches the mode in
// one game compares like with like: every call of another thread is timed by the same rule in every mode.
//
// Limits: the two files of the sim texture cache (simCompositorCache.package, <world>_sims.package), records closed by the main thread, an
// index of the writable kind. The bytes written, their place and their order are EA's. Mode is live (export +0x00): 0 = only measure.

struct PackWaitMode {  // one per mode; offsets within the block
    volatile LONG records;      // +0x00 records closed into the cache by the main thread
    volatile LONG windows;      // +0x04 calls during which questions could be answered
    volatile LONG oddIndex;     // +0x08 window not opened: the index is not of the kind whose search only reads
    volatile LONG answered;     // +0x0C questions answered past the lock
    volatile LONG answeredYes;  // +0x10 ... with "yes, it is here"
    volatile LONG sparedUs;     // +0x14 per window, from its first answer to its end: what that asker would have waited
    volatile LONG ownKey;       // +0x18 questions for the key being written: EA's function answers them
    volatile LONG realReads;    // +0x1C calls during a record that want the record itself: EA's function
    volatile LONG keptMaxUs;    // +0x20 longest wait of these two kinds (they wait by design, in every mode)
    volatile LONG asks20;       // +0x24 questions for another key that waited 20 ms or more for a record of the main thread
    volatile LONG asks20Sim;    // +0x28 ... on the sim thread
    volatile LONG asks150;      // +0x2C ... 150 ms or more, any thread
    volatile LONG askMaxUs;     // +0x30 the longest of these questions
    volatile LONG late;         // +0x34 modes 1, 2: such questions of 1 ms or more that were in EA's blocking lock before the record started
    volatile LONG lateMaxUs;    // +0x38
    volatile LONG waits;        // +0x3C all calls of other threads that waited 1 ms or more for a record of the main thread
    volatile LONG waitPackUs;   // +0x40 their time, by what the main thread was doing when they came: packing
    volatile LONG waitWriteUs;  // +0x44 writing
    volatile LONG waitRestUs;   // +0x48 anything else in the close, or right before it
    volatile LONG others;       // +0x4C waits of 1 ms or more without any record of the main thread: the lock was held for something else
    volatile LONG otherUs;      // +0x50
    volatile LONG otherMaxUs;   // +0x54
    volatile LONG packUs;       // +0x58 time of the packing calls
    volatile LONG writeUs;      // +0x5C time of the write calls
    volatile LONG writeMaxUs;   // +0x60
    volatile LONG writeFails;   // +0x64 EA's write said no (EA gives the room back; after a packed one it tries again unpacked)
    volatile LONG plain;        // +0x68 unpacked writes
    volatile LONG checked;      // +0x6C Verify: records read back
    volatile LONG checkBad;     // +0x70 Verify: bytes or index entry differ (must stay 0)
};
struct PackWaitCounters {
    volatile LONG mode;         // +0x00 live: 0 measure only, 1 answer during the write, 2 also during the packing
    volatile LONG testDelayMs;  // +0x04 TEST ONLY: sleep inside the write call (0-500)
    volatile LONG verify;       // +0x08 read each written record back and compare it
    volatile LONG on;           // +0x0C all hooks installed
    volatile LONG offMain;      // +0x10 records closed into the cache by another thread (left alone)
    PackWaitMode m[3];          // +0x14, +0x88, +0xFC
};
// Own export block (docs/registry.md); ts3native_counters is unchanged.
extern "C" __declspec(dllexport) PackWaitCounters ts3native_packwait = {};

static const DWORD PW_OPEN = TS3A(0x004A94C0);                                                 // open record / "is it here?" (thiscall, ret 18h)
static const DWORD PW_CLOSE_SITE = TS3A(0x004A8EAE), PW_CLOSE_REC = TS3A(0x004A8910);          // call in 0x4A8E00: pack, write, enter (ret 8)
static const DWORD PW_PACK_SITE = TS3A(0x004A8A55), PW_PACK = TS3A(0x004A82C0);                // call in 0x4A8910 (ret 14h)
static const DWORD PW_WRITE_SITE = TS3A(0x004A8A89), PW_WRITE = TS3A(0x004A7E70);              // call in 0x4A8910 (ret 0Ch)
static const DWORD PW_PLAIN_SITE = TS3A(0x004A8B32), PW_PLAIN = TS3A(0x004ADCE0);              // call in 0x4A8910 (ecx = record, ret 8)
static const DWORD PW_CLOSE_RET = PW_CLOSE_SITE - 0x8C, PW_OPEN_RET = PW_OPEN + 0x2C;  // returns of their lock calls (0x4A8E22, 0x4A94EC), for [HitchAttr] only
static const DWORD PW_READ = TS3A(0x004A7DE0), PW_FIND = TS3A(0x004ABE50);                     // read at; search of the writable index
static const DWORD PW_PKG_VT = TS3A(0x00FB2600), PW_INDEX_VT = TS3A(0x00FB2910);
// sub esp,20h ; push ebx ; push ebp ; push esi ; xor ebp,ebp ; test byte [esp+38h],3
static const u8 kPwOpenPro[13] = {0x83, 0xEC, 0x20, 0x53, 0x55, 0x56, 0x33, 0xED, 0xF6, 0x44, 0x24, 0x38, 0x03};
// push esi ; mov esi,ecx ; push edi ; lea edi,[esi+2A0h]
static const u8 kPwReadPro[10] = {0x56, 0x8B, 0xF1, 0x57, 0x8D, 0xBE, 0xA0, 0x02, 0x00, 0x00};
// mov eax,[esp+4] ; sub esp,8 ; push esi ; lea esi,[ecx+8] ; push eax
static const u8 kPwFindPro[12] = {0x8B, 0x44, 0x24, 0x04, 0x83, 0xEC, 0x08, 0x56, 0x8D, 0x71, 0x08, 0x50};

typedef DWORD(__fastcall* PwOpenFn)(u8* pkg, void* edx, const DWORD* key, DWORD* out, DWORD flags, DWORD mode, DWORD decode, DWORD* info);
typedef DWORD(__fastcall* PwCloseFn)(u8* pkg, void* edx, u8* rec, const DWORD* key);
typedef DWORD(__fastcall* PwPackFn)(u8* pkg, void* edx, const u8* src, DWORD len, u8** dst, DWORD* packed, WORD* kind);
typedef DWORD(__fastcall* PwIoFn)(u8* pkg, void* edx, u8* buf, DWORD at, DWORD len);
typedef DWORD(__fastcall* PwPlainFn)(u8* rec, void* edx, DWORD at, DWORD len);
typedef const DWORD*(__fastcall* PwFindFn)(void* index, void* edx, const DWORD* key);  // {place, packed size, size, kind} or NULL
static PwOpenFn g_pwOpen;
static LockAcquireFn g_pwAcq = (LockAcquireFn)(uintptr_t)TS3A(0x004E16F0);  // through the game entries: our other lock hooks see them
static LockReleaseFn g_pwRel = (LockReleaseFn)(uintptr_t)TS3A(0x004E17B0);
static PwCloseFn g_pwClose = (PwCloseFn)(uintptr_t)PW_CLOSE_REC;
static PwPackFn g_pwPack = (PwPackFn)(uintptr_t)PW_PACK;
static PwIoFn g_pwWrite = (PwIoFn)(uintptr_t)PW_WRITE, g_pwRead = (PwIoFn)(uintptr_t)PW_READ;
static PwPlainFn g_pwPlain = (PwPlainFn)(uintptr_t)PW_PLAIN;
static PwFindFn g_pwFind = (PwFindFn)(uintptr_t)PW_FIND;
static DWORD g_pwPkgVt = PW_PKG_VT, g_pwIndexVt = PW_INDEX_VT;  // the selftest puts its own in

// Leaf lock: inside it only EA's search runs (it calls nothing but its own hash walk), no log.
static SRWLOCK g_pwGate = SRWLOCK_INIT;
static CONDITION_VARIABLE g_pwTurn = CONDITION_VARIABLE_INIT;  // a window opened, or the record is done
enum { PW_REST, PW_PACKING, PW_WRITING };
struct PwRecord {  // the one record the main thread is closing now
    u8* volatile pkg;  // NULL = none; written under g_pwGate
    u8* rec;
    DWORD key[4];         // written under g_pwGate
    volatile LONG mode;   // the live mode when it started, for all of it
    volatile LONG phase;
    bool open;          // under g_pwGate: questions may be answered
    LONG answers;       // under g_pwGate: in this window
    LARGE_INTEGER first;  // under g_pwGate: time of the first of them
    LONG packUs, writeUs, answersAll;
    DWORD place, packed;  // what the write call was given
};
static PwRecord g_pw;
static u8* volatile g_pwSeen[2];  // the last two packages that were such a cache (main thread writes)
static volatile LONG g_pwSeq;     // records started
static volatile LONG g_pwShown;   // the mode the totals were last counted for (a change prints the old one's)
static volatile LONG g_pwRecLines[3], g_pwWaitLines[3], g_pwCheckLines[3];
static const LONG kPwLines = 60;   // of each kind and mode
static const LONG kPwLongUs = 20000, kPwVeryLongUs = 150000, kPwWaitUs = 1000;
static int PwMode() { return Clamp(ts3native_packwait.mode, 0, 2); }
static PackWaitMode& PwNow() { return ts3native_packwait.m[g_pw.mode]; }  // the block of the record being closed

static void PwMax(volatile LONG* m, LONG v) {
    for (LONG cur = *m; v > cur; cur = *m)
        if (InterlockedCompareExchange(m, v, cur) == cur) return;
}
static bool PwSay(volatile LONG* n, int mode, const char* what) {
    if (n[mode] >= kPwLines) return false;
    const LONG i = InterlockedIncrement(&n[mode]);
    if (i == kPwLines) Log("packwait: mode %d: %ld %s lines written, the next ones are only counted (see the totals)", mode, kPwLines, what);
    return i <= kPwLines;
}

// Package path: wide string at package+0x24. True for the sim texture cache's two files; name gets the file name in lower case.
static bool PwIsOutfitCache(const u8* pkg, char* name, int cap) {
    name[0] = 0;
    __try {
        if (*(const DWORD*)pkg != g_pwPkgVt) return false;
        const wchar_t* path = *(const wchar_t* const*)(pkg + 0x24);
        if (!path) return false;
        const wchar_t* file = path;
        int n = 0;
        for (; n < 1024 && path[n]; n++)
            if (path[n] == L'\\' || path[n] == L'/') file = path + n + 1;
        int k = 0;
        for (; k < cap - 1 && file[k]; k++) {
            const wchar_t c = file[k];
            name[k] = c >= L'A' && c <= L'Z' ? (char)(c + 32) : c < 128 ? (char)c : '?';
        }
        name[k] = 0;
        static const char kEnd[] = "_sims.package";
        const int e = (int)sizeof(kEnd) - 1;
        return !file[k] && (!strcmp(name, "simcompositorcache.package") || (k > e && !strcmp(name + k - e, kEnd)));
    } __except (EXCEPTION_EXECUTE_HANDLER) { return false; }
}

static bool PwIndexReadsOnly(const u8* pkg) {  // the writable index with EA's own search in its slot
    const DWORD* const index = *(const DWORD* const*)(pkg + 0x2D0);
    return index && index[0] == g_pwIndexVt && ((const DWORD*)(uintptr_t)index[0])[10] == (DWORD)(uintptr_t)g_pwFind;
}

static void PwWindowOpen(u8* pkg) {
    if (!PwIndexReadsOnly(pkg)) { PwNow().oddIndex++; return; }
    AcquireSRWLockExclusive(&g_pwGate);
    g_pw.answers = 0, g_pw.open = true;
    ReleaseSRWLockExclusive(&g_pwGate);
    WakeAllConditionVariable(&g_pwTurn);
    PwNow().windows++;
}
static void PwWindowClose() {
    AcquireSRWLockExclusive(&g_pwGate);  // waits for an answer that is being given (one search)
    const bool was = g_pw.open;
    const LONG n = g_pw.answers;
    const LARGE_INTEGER first = g_pw.first;
    g_pw.open = false, g_pw.answers = 0;
    ReleaseSRWLockExclusive(&g_pwGate);
    if (was && n) PwNow().sparedUs += UsSince(first), g_pw.answersAll += n;
}
static bool PwMine(const u8* pkg) { return g_pw.pkg == pkg && GetCurrentThreadId() == g_mainTid; }

static DWORD __fastcall PwPackHook(u8* pkg, void* edx, const u8* src, DWORD len, u8** dst, DWORD* packed, WORD* kind) {
    if (!PwMine(pkg)) return g_pwPack(pkg, edx, src, len, dst, packed, kind);
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    DWORD r = 0;
    g_pw.phase = PW_PACKING;
    // a package with its own packer (+0x390) runs code we did not read: no answers then
    if (g_pw.mode >= 2 && !*(void* const*)(pkg + 0x390)) PwWindowOpen(pkg);
    __try {
        r = g_pwPack(pkg, edx, src, len, dst, packed, kind);
    } __finally {
        PwWindowClose();
        g_pw.phase = PW_REST;
    }
    g_pw.packUs = UsSince(t0);
    PwNow().packUs += g_pw.packUs;
    return r;
}

static DWORD PwHash(const u8* p, DWORD n) {
    DWORD h = 0x811C9DC5;
    for (DWORD i = 0; i < n; i++) h = (h ^ p[i]) * 0x01000193;
    return h;
}
static void PwReadBack(u8* pkg, const u8* buf, DWORD at, DWORD len) {  // Verify: the file holds what EA was given to write
    PackWaitMode& k = PwNow();
    u8* const back = (u8*)HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, len ? len : 1);
    if (!back) return;
    const bool read = (u8)g_pwRead(pkg, NULL, back, at, len) != 0, same = read && !memcmp(back, buf, len);
    k.checked++;
    if (!same) k.checkBad++;
    if (!same || PwSay(g_pwCheckLines, g_pw.mode, "'record'"))
        Log("packwait: record %08lX:%08lX:%08lX%08lX, %lu bytes at 0x%08lX: written %08lX, read back %08lX, %s", g_pw.key[2], g_pw.key[3], g_pw.key[1],
            g_pw.key[0], len, at, PwHash(buf, len), PwHash(back, len), same ? "same" : read ? "DIFFERENT" : "NOT READABLE");
    HeapFree(GetProcessHeap(), 0, back);
}

static DWORD __fastcall PwWriteHook(u8* pkg, void* edx, u8* buf, DWORD at, DWORD len) {
    if (!PwMine(pkg)) return g_pwWrite(pkg, edx, buf, at, len);
    PackWaitMode& k = PwNow();
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    DWORD r = 0;
    g_pw.phase = PW_WRITING;
    if (g_pw.mode >= 1) PwWindowOpen(pkg);
    __try {
        r = g_pwWrite(pkg, edx, buf, at, len);
        if (const LONG ms = Clamp(ts3native_packwait.testDelayMs, 0, 500)) Sleep((DWORD)ms);
    } __finally {
        PwWindowClose();
        g_pw.phase = PW_REST;
    }
    const LONG us = UsSince(t0);
    g_pw.writeUs += us;  // a failed packed write is followed by an unpacked one
    k.writeUs += us;
    PwMax(&k.writeMaxUs, us);
    g_pw.place = at, g_pw.packed = len;
    if (!(u8)r) k.writeFails++;
    else if (ts3native_packwait.verify) PwReadBack(pkg, buf, at, len);
    return r;
}

// The data did not shrink enough, or its packed write failed (0x4A8ADC, then on at 0x4A8B09 with new room): EA copies the record's stream into the file in blocks of 16 KB. Same rule: no index is touched in there.
static DWORD __fastcall PwPlainHook(u8* rec, void* edx, DWORD at, DWORD len) {
    u8* const pkg = g_pw.pkg;
    if (!pkg || g_pw.rec != rec || GetCurrentThreadId() != g_mainTid) return g_pwPlain(rec, edx, at, len);
    PackWaitMode& k = PwNow();
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    DWORD r = 0;
    g_pw.phase = PW_WRITING;
    if (g_pw.mode >= 1) PwWindowOpen(pkg);
    __try {
        r = g_pwPlain(rec, edx, at, len);
        if (const LONG ms = Clamp(ts3native_packwait.testDelayMs, 0, 500)) Sleep((DWORD)ms);
    } __finally {
        PwWindowClose();
        g_pw.phase = PW_REST;
    }
    const LONG us = UsSince(t0);
    g_pw.writeUs += us;  // a failed packed write is followed by an unpacked one
    k.writeUs += us;
    PwMax(&k.writeMaxUs, us);
    g_pw.place = at, g_pw.packed = len;
    k.plain++;
    if (!(u8)r) k.writeFails++;
    return r;
}

static void PwSummary(int m, const char* why);
static void PwFlip() {  // a test changed the live mode: the old one's totals (also from a question, so the last arm needs no further record)
    const int now = PwMode();
    if (g_pwShown == now) return;
    const LONG was = InterlockedExchange(&g_pwShown, now);
    if (was != now) PwSummary(was, "mode change");
}
static void PwRecordIs(u8* pkg, const DWORD* key) {  // the record starts (its package and key) or is done (NULL)
    AcquireSRWLockExclusive(&g_pwGate);
    if (pkg) memcpy(g_pw.key, key, sizeof(g_pw.key)), g_pwSeq++;
    g_pw.pkg = pkg;
    ReleaseSRWLockExclusive(&g_pwGate);
    if (!pkg) WakeAllConditionVariable(&g_pwTurn);
}
static DWORD __fastcall PwCloseHook(u8* pkg, void* edx, u8* rec, const DWORD* key) {
    char name[80];
    if (g_pw.pkg || !PwIsOutfitCache(pkg, name, sizeof(name))) return g_pwClose(pkg, edx, rec, key);
    if (GetCurrentThreadId() != g_mainTid) {
        InterlockedIncrement(&ts3native_packwait.offMain);
        return g_pwClose(pkg, edx, rec, key);
    }
    PwFlip();
    if (g_pwSeen[0] != pkg) g_pwSeen[1] = g_pwSeen[0], g_pwSeen[0] = pkg;
    g_pw.mode = PwMode();
    PackWaitMode& k = PwNow();
    k.records++;
    g_pw.packUs = g_pw.writeUs = g_pw.answersAll = 0;
    g_pw.place = g_pw.packed = 0;
    g_pw.phase = PW_REST;
    g_pw.rec = rec;
    PwRecordIs(pkg, key);
    DWORD r = 0;
    __try {
        r = g_pwClose(pkg, edx, rec, key);
    } __finally { PwRecordIs(NULL, NULL); }
    if (ts3native_packwait.verify && (u8)r && g_pw.packed && PwIndexReadsOnly(pkg)) {  // still under the package lock: the entry names the place just written
        const DWORD* const e = g_pwFind(*(void* const*)(pkg + 0x2D0), NULL, g_pw.key);
        if (!e || e[0] != g_pw.place || e[1] != g_pw.packed) {
            k.checkBad++;
            Log("packwait: record %08lX:%08lX:%08lX%08lX: the index entry does not name the written place", g_pw.key[2], g_pw.key[3], g_pw.key[1], g_pw.key[0]);
        }
    }
    if ((g_pw.packUs + g_pw.writeUs >= kPwLongUs || g_pw.answersAll) && PwSay(g_pwRecLines, g_pw.mode, "'packed in'"))
        Log("packwait: mode %ld, %s: packed in %ld us, %lu bytes written in %ld us, %ld questions answered meanwhile", g_pw.mode, name, g_pw.packUs,
            g_pw.packed, g_pw.writeUs, g_pw.answersAll);
    if (k.records % 25 == 0) PwSummary(g_pw.mode, "every 25 records");  // a game that is closed hard writes no world quit line
    return r;
}

struct PwCall {  // one call of another thread for a cache package
    int mode;             // its counters
    bool came, real, own, late;  // a record was being closed when it came; wants the record; asks for the key being written; see PackWaitMode::late
    LONG phase, seq;      // the record's phase then; g_pwSeq then
    LARGE_INTEGER t0;
};
static bool PwIsKey(const DWORD* key) {  // the key of the record being closed, or of the last one
    AcquireSRWLockExclusive(&g_pwGate);
    const bool same = !memcmp(key, g_pw.key, sizeof(g_pw.key));
    ReleaseSRWLockExclusive(&g_pwGate);
    return same;
}
// The call has its answer: the same rule in every mode, whoever gave it.
static void PwWaited(const u8* pkg, const DWORD* key, PwCall& c) {
    const LONG us = UsSince(c.t0);
    PackWaitMode& k = ts3native_packwait.m[c.mode];
    const bool met = c.came || (g_pwSeq != c.seq && g_pwSeen[0] == pkg);  // behind a record: there when it came, or started while it waited
    if (!c.own && !c.real && !c.came && met && us >= kPwWaitUs) c.own = PwIsKey(key);
    if (c.own) InterlockedIncrement(&k.ownKey);
    else if (c.real && met) InterlockedIncrement(&k.realReads);
    if (us < kPwWaitUs) return;
    if (!met) {
        InterlockedIncrement(&k.others);
        InterlockedExchangeAdd(&k.otherUs, us);
        PwMax(&k.otherMaxUs, us);
        return;
    }
    const DWORD tid = GetCurrentThreadId();
    InterlockedIncrement(&k.waits);
    InterlockedExchangeAdd(c.phase == PW_PACKING ? &k.waitPackUs : c.phase == PW_WRITING ? &k.waitWriteUs : &k.waitRestUs, us);
    if (c.own || c.real) PwMax(&k.keptMaxUs, us);
    else if (c.late) InterlockedIncrement(&k.late), PwMax(&k.lateMaxUs, us);
    else {
        PwMax(&k.askMaxUs, us);
        if (us >= kPwLongUs) {
            InterlockedIncrement(&k.asks20);
            if (RgIsSim(tid)) InterlockedIncrement(&k.asks20Sim);
        }
        if (us >= kPwVeryLongUs) InterlockedIncrement(&k.asks150);
    }
    if (us >= kPwLongUs && PwSay(g_pwWaitLines, c.mode, "'waited'"))
        Log("packwait: mode %d, thread %lu (%s) waited %ld us for the outfit texture cache (it came %s), it %s", c.mode, tid, FxThr(tid), us,
            !c.came ? "right before the record" : c.phase == PW_PACKING ? "while the main thread was packing" : c.phase == PW_WRITING ? "while the main thread was writing"
                                                                                                                                       : "while the main thread was closing a record",
            c.real ? "wanted the record" : c.own ? "asked for the key being written" : c.late ? "only asked for another key (late: already in the game's lock)" : "only asked for another key");
}
// The part of a wait spent on our side, as EA's lock wait would have shown it with [HitchAttr] (HoAcquire, LockAcquireAsync's pump).
static void PwShowWait(u8* pkg, LONG us, bool pump) {
    const DWORD tid = GetCurrentThreadId();
    if (!RgIsSim(tid)) return;
    if (g_hoOn || pump) HsOtherLock(us);
    if (g_hoOn && us >= ts3native_lockholders.minUs) HoNote(0, pkg + 0x270, us, g_mainTid, PW_CLOSE_RET, PW_OPEN_RET);
}
// Waits for a window of this package's record (or finds one open) and answers in it.
enum { PW_NO_RECORD, PW_ANSWERED, PW_OWN_KEY, PW_MEASURED, PW_SERVE };
static int PwAnswer(const u8* pkg, const DWORD* key, DWORD* info, DWORD* found, bool* slept, bool pump) {
    int r = PW_NO_RECORD;
    AcquireSRWLockExclusive(&g_pwGate);
    __try {
        while (g_pw.pkg == pkg) {
            PackWaitMode& k = PwNow();
            if (!g_pw.mode) { r = PW_MEASURED; break; }  // the mode was 0 when this record started: EA's wait
            if (!memcmp(key, g_pw.key, sizeof(g_pw.key))) { r = PW_OWN_KEY; break; }
            if (g_pw.open) {
                const DWORD* const e = g_pwFind(*(void* const*)(pkg + 0x2D0), NULL, key);
                if (e && info) info[0] = e[0], info[1] = e[1], info[2] = e[2], info[3] = (WORD)e[3];  // as 0x4A9546-0x4A955A
                *found = e ? 1 : 0;
                r = PW_ANSWERED;
                if (!g_pw.answers++) QueryPerformanceCounter(&g_pw.first);
                k.answered++;
                if (e) k.answeredYes++;
                break;
            }
            if (pump && *slept) { r = PW_SERVE; break; }  // one slice is over: the caller looks for a script call of the route worker
            *slept = true;
            SleepConditionVariableSRW(&g_pwTurn, &g_pwGate, pump ? 1 : 50, 0);
        }
    } __finally { ReleaseSRWLockExclusive(&g_pwGate); }
    return r;
}
static bool PwSeen(const u8* pkg) { return (g_pwSeen[0] == pkg || g_pwSeen[1] == pkg) && pkg[0x270 + 0x24]; }  // +0x24: the lock is a critical section

// EA's function with the lock already ours (it takes it once more), if the lock is free now.
static bool PwTryOpen(u8* pkg, void* edx, const DWORD* key, DWORD flags, DWORD mode, DWORD decode, DWORD* info, DWORD* r) {
    static const DWORD now = 0;  // an expired deadline: one TryEnterCriticalSection
    if (g_pwAcq(pkg + 0x270, NULL, &now) < 0) return false;
    __try {
        *r = g_pwOpen(pkg, edx, key, NULL, flags, mode, decode, info);
    } __finally { g_pwRel(pkg + 0x270, NULL); }
    return true;
}
static DWORD __fastcall PwOpenHook(u8* pkg, void* edx, const DWORD* key, DWORD* out, DWORD flags, DWORD mode, DWORD decode, DWORD* info) {
    if (!PwSeen(pkg) || GetCurrentThreadId() == g_mainTid || !(flags & 3)) return g_pwOpen(pkg, edx, key, out, flags, mode, decode, info);
    PwFlip();
    PwCall c = {};
    c.seq = g_pwSeq;  // before the record is looked at
    QueryPerformanceCounter(&c.t0);
    c.came = g_pw.pkg == pkg, c.real = out != NULL;
    c.mode = c.came ? g_pw.mode : PwMode();
    c.phase = c.came ? g_pw.phase : PW_REST;
    c.own = c.came && !out && PwIsKey(key);
    DWORD r = 0;
    bool done = false, slept = false, pumped = false;
    LARGE_INTEGER tries = c.t0;
    while (!out && !done && c.mode) {
        // the thread that starts route jobs serves the worker's script calls while it waits, as LockAcquireAsync does for every lock
        const bool pump = GetCurrentThreadId() == g_async.owner && AsyncBusy();
        bool slice = false;
        const int a = PwAnswer(pkg, key, info, &r, &slice, pump);
        slept |= slice, pumped |= slice && pump;
        if (slice) QueryPerformanceCounter(&tries);  // the 2 ms count from the end of the record: the main thread is about to give the lock back
        if (a == PW_ANSWERED) done = true;
        else if (a == PW_OWN_KEY || a == PW_MEASURED) { c.own |= a == PW_OWN_KEY; break; }
        else if (a == PW_SERVE) {
            if (WaitForSingleObject(g_invReady, 0) == WAIT_OBJECT_0) ServeInvoke(HC_PUMPOTHER);
        } else if (PwTryOpen(pkg, edx, key, flags, mode, decode, info, &r)) done = true;
        else {
            if (g_pw.pkg == pkg) QueryPerformanceCounter(&tries);
            else if (UsSince(tries) > 2000) { c.late = true; break; }  // held for something else: EA's wait
            SwitchToThread();
        }
    }
    if (slept) PwShowWait(pkg, UsSince(c.t0), pumped);
    if (!done) r = g_pwOpen(pkg, edx, key, out, flags, mode, decode, info);
    PwWaited(pkg, key, c);
    return r;
}

static void PwSummary(int m, const char* why) {  // everything counted in this mode since the start of the game
    static LONG s_n[3], s_last[3];
    const PackWaitMode& k = ts3native_packwait.m[m];
    const LONG sum = k.records + k.waits + k.others;
    if (sum == s_last[m] || ++s_n[m] > 200) return;
    s_last[m] = sum;
    Log("packwait: totals of mode %d at %s: %ld records (%ld written unpacked, %ld failed writes), packing %ld ms, writing %ld ms (longest %ld us); answered %ld "
        "(%ld yes), spared %ld ms; questions for another key that waited: 20 ms or more %ld (%ld on the sim thread), 150 ms or more %ld, longest %ld us, "
        "late %ld (longest %ld us)", m, why, k.records, k.plain, k.writeFails, k.packUs / 1000, k.writeUs / 1000, k.writeMaxUs, k.answered, k.answeredYes,
        k.sparedUs / 1000, k.asks20, k.asks20Sim, k.asks150, k.askMaxUs, k.late, k.lateMaxUs);
    Log("packwait: more of mode %d: own key %ld and real reads %ld (longest wait %ld us); all waits of 1 ms or more %ld: %ld ms behind packing, %ld ms behind "
        "writing, %ld ms behind the rest; the lock was held for something else %ld times, %ld ms, longest %ld us; odd index %ld, read back %ld, bad %ld, "
        "closed by other threads (all modes) %ld", m, k.ownKey, k.realReads, k.keptMaxUs, k.waits, k.waitPackUs / 1000, k.waitWriteUs / 1000, k.waitRestUs / 1000,
        k.others, k.otherUs / 1000, k.otherMaxUs, k.oddIndex, k.checked, k.checkBad, ts3native_packwait.offMain);
}
static void PwHub(int kind, const u8*, LONG, void*) {
    if (kind != LH_WORLD_LOAD && kind != LH_WORLD_QUIT) return;
    for (int m = 0; m < 3; m++) PwSummary(m, kind == LH_WORLD_LOAD ? "world load" : "world quit");
}

static bool ApplyPackWait(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"PackWait", L"Enabled", 0, ini)) return false;
    PackWaitCounters& k = ts3native_packwait;
    const volatile DWORD at = PW_OPEN;  // volatile: a test the compiler cannot fold on a build whose rows are 0
    if (!at) {
        Log("SKIP packwait (docs/12758): the package functions are not mapped on " TS3A_HOST_NAME ": not installed");
        return false;
    }
    const DWORD* const vt = (const DWORD*)(uintptr_t)PW_INDEX_VT;
    if (!Matches((const void*)(uintptr_t)PW_OPEN, kPwOpenPro, sizeof(kPwOpenPro)) || !Matches((const void*)(uintptr_t)PW_READ, kPwReadPro, sizeof(kPwReadPro)) ||
        !Matches((const void*)(uintptr_t)PW_FIND, kPwFindPro, sizeof(kPwFindPro)) || !Readable(vt, 44) || vt[10] != PW_FIND) {
        Log("SKIP packwait: a package function or the index search is not the game's own (another hook owns it): not installed");
        return false;
    }
    QueryPerformanceFrequency(&g_qpf);
    k.mode = Clamp(GetPrivateProfileIntW(L"PackWait", L"Mode", 1, ini), 0, 2);
    g_pwShown = k.mode;
    k.verify = GetPrivateProfileIntW(L"PackWait", L"Verify", 0, ini) ? 1 : 0;
    k.testDelayMs = Clamp(GetPrivateProfileIntW(L"PackWait", L"TestDelayMs", 0, ini), 0, 500);
    // The detour first: without the call sites it passes everything on. The call sites are all or nothing (PatchCalls checks all four first).
    if (!InstallDetour("packwait open record 0x4A94C0", PW_OPEN, kPwOpenPro, sizeof(kPwOpenPro), (void*)PwOpenHook, &g_pwOpen)) return false;
    const CallSite sites[4] = {{PW_PLAIN_SITE, PW_PLAIN, (void*)PwPlainHook}, {PW_PACK_SITE, PW_PACK, (void*)PwPackHook}, {PW_WRITE_SITE, PW_WRITE, (void*)PwWriteHook}, {PW_CLOSE_SITE, PW_CLOSE_REC, (void*)PwCloseHook}};
    if (!PatchCalls("packwait", sites, 4)) return true;
    k.on = 1;
    LotHubSubscribe(&PwHub, NULL);
    Log("OK   packwait (docs/12758): mode %ld (%s), Verify %ld%s", k.mode,
        !k.mode ? "only measures" : k.mode == 1 ? "questions answered during the write" : "questions answered during packing and write", k.verify,
        k.testDelayMs ? ", TestDelayMs set: TEST ONLY" : "");
    return true;
}
