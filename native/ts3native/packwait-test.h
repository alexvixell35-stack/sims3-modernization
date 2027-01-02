// TestPackWait ([PackWait], docs/12758): a fake package with a real lock at +0x270, a fake writable index and stand-ins for EA's close, pack,
// write, read and open. The main thread is the test's own thread; a second thread asks.
static const int kPwtMax = 64;
struct PwtIndex { DWORD* vt; volatile LONG n; DWORD key[kPwtMax][4]; DWORD entry[kPwtMax][4]; };
static PwtIndex g_pwtIx;
static DWORD g_pwtVt[12], g_pwtPkgVt[1];
static u8 g_pwtPkg[0x398], g_pwtFile[4096];
static volatile LONG g_pwtChanging, g_pwtSearchInChange, g_pwtOpens, g_pwtWriteOk = 1, g_pwtSpoil, g_pwtNoShrink, g_pwtTries;  // WriteOk: 0 = every write fails, 2 = the next one fails
static HANDLE g_pwtIn[2], g_pwtGo[2];  // pack / write stand-in: "I am inside", "go on" (NULL = do not stop)
static CRITICAL_SECTION* PwtLock() { return (CRITICAL_SECTION*)(g_pwtPkg + 0x270); }

static const DWORD* __fastcall PwtFind(void* index, void*, const DWORD* key) {
    const PwtIndex& x = *(const PwtIndex*)index;
    if (g_pwtChanging) InterlockedIncrement(&g_pwtSearchInChange);
    for (LONG i = 0; i < x.n; i++) if (!memcmp(x.key[i], key, 16)) return x.entry[i];
    return NULL;
}
static void PwtRemove(const DWORD* key) {
    InterlockedExchange(&g_pwtChanging, 1);
    for (LONG i = 0; i < g_pwtIx.n; i++)
        if (!memcmp(g_pwtIx.key[i], key, 16)) {
            const LONG last = g_pwtIx.n - 1;
            memcpy(g_pwtIx.key[i], g_pwtIx.key[last], 16), memcpy(g_pwtIx.entry[i], g_pwtIx.entry[last], 16);
            g_pwtIx.n = last;
            break;
        }
    InterlockedExchange(&g_pwtChanging, 0);
}
static void PwtInsert(const DWORD* key, DWORD at, DWORD packed, DWORD len) {
    PwtRemove(key);
    InterlockedExchange(&g_pwtChanging, 1);
    const LONG i = g_pwtIx.n;
    const DWORD e[4] = {at, packed, len, 0xABCDFFFF};  // the high half is not part of the kind
    memcpy(g_pwtIx.key[i], key, 16), memcpy(g_pwtIx.entry[i], e, 16);
    g_pwtIx.n = i + 1;
    InterlockedExchange(&g_pwtChanging, 0);
}
static void PwtStop(int i) {
    if (!g_pwtGo[i]) return;
    SetEvent(g_pwtIn[i]);
    WaitForSingleObject(g_pwtGo[i], INFINITE);
}
static DWORD __fastcall PwtPack(u8*, void*, const u8* src, DWORD len, u8** dst, DWORD* packed, WORD* kind) {
    PwtStop(0);
    *dst = (u8*)src, *packed = len, *kind = 0xFFFF;
    return g_pwtNoShrink ? 0 : 1;
}
struct PwtAsk { const DWORD* key; bool wantRecord; DWORD r, info[4], out; HANDLE done; };
static PwtAsk* g_pwtWriteWaits;
static DWORD __fastcall PwtWrite(u8*, void*, u8* buf, DWORD at, DWORD len) {
    PwtStop(1);
    if (g_pwtWriteWaits) assert(WaitForSingleObject(g_pwtWriteWaits->done, 5000) == WAIT_OBJECT_0);
    if (g_pwtWriteOk != 1) {
        if (g_pwtWriteOk == 2) g_pwtWriteOk = 1;
        return 0xFFFFFF00;  // al = 0, the rest is rubbish as in the game
    }
    memcpy(g_pwtFile + at, buf, len);
    if (g_pwtSpoil) g_pwtFile[at] ^= 1;
    return 1;
}
static DWORD __fastcall PwtPlain(u8* rec, void*, DWORD at, DWORD len) { return PwtWrite(NULL, NULL, rec, at, len); }
static DWORD __fastcall PwtRead(u8*, void*, u8* buf, DWORD at, DWORD len) { memcpy(buf, g_pwtFile + at, len); return 1; }
// 0x4A8910: the old entry out, pack, write, the new entry in; through the hooks as the patched call sites do. rec = the data, 16 bytes
static DWORD __fastcall PwtClose(u8* pkg, void*, u8* rec, const DWORD* key) {
    PwtRemove(key);
    u8* out = NULL;
    DWORD packed = 0;
    WORD kind = 0;
    const DWORD at = 0x60 + (key[0] & 31) * 16;
    if (!(u8)PwPackHook(pkg, NULL, rec, 16, &out, &packed, &kind) || !(u8)PwWriteHook(pkg, NULL, out, at, packed)) {  // did not shrink, or the write failed: written as it is
        if (!(u8)PwPlainHook(rec, NULL, at, 16)) return 0;
        packed = 16;
    }
    PwtInsert(key, at, packed, 16);
    return 1;
}
static DWORD __fastcall PwtOpen(u8* pkg, void*, const DWORD* key, DWORD* out, DWORD, DWORD, DWORD, DWORD* info) {  // 0x4A94C0
    InterlockedIncrement(&g_pwtOpens);
    EnterCriticalSection((CRITICAL_SECTION*)(pkg + 0x270));
    const DWORD* const e = PwtFind(&g_pwtIx, NULL, key);
    if (e && info) info[0] = e[0], info[1] = e[1], info[2] = e[2], info[3] = (WORD)e[3];
    if (out) *out = e ? 7 : 0;
    LeaveCriticalSection((CRITICAL_SECTION*)(pkg + 0x270));
    return e ? 1 : 0;
}
static LONG __fastcall PwtAcq(void* lock, void*, const DWORD* deadline) {  // 0x4E16F0
    assert(!*deadline);
    InterlockedIncrement(&g_pwtTries);
    return TryEnterCriticalSection((CRITICAL_SECTION*)lock) ? 1 : -2;
}
static LONG __fastcall PwtRel(void* lock, void*) { LeaveCriticalSection((CRITICAL_SECTION*)lock); return 0; }
static DWORD PwtPut(const DWORD* key, const u8* data) {  // 0x4A8E00
    EnterCriticalSection(PwtLock());
    const DWORD r = PwCloseHook(g_pwtPkg, NULL, (u8*)data, key);
    LeaveCriticalSection(PwtLock());
    return r;
}

static HANDLE g_pwtAsking;  // the asker runs (a busy machine may start a thread late; the times below count from here)
static bool g_pwtServe;     // the asker is the route job's owner, and the job posts a script call while the main thread is inside
static DWORD g_pwtSimTid, g_pwtServedBy;
static LONG g_pwtSetMode = -1;  // switched while the main thread is inside, before the question
static void* __fastcall PwtHostCall(void*, void*, void* out, void*, void*, void*) { g_pwtServedBy = GetCurrentThreadId(); return out; }
static DWORD WINAPI PwtAskThread(void* p) {
    PwtAsk& a = *(PwtAsk*)p;
    if (g_pwtServe) g_async.owner = g_pwtSimTid = GetCurrentThreadId(), g_async.state = A_RUNNING;  // this thread starts the route jobs, and one runs
    SetEvent(g_pwtAsking);
    a.r = PwOpenHook(g_pwtPkg, NULL, a.key, a.wantRecord ? &a.out : NULL, 1, 6, 1, a.info);
    SetEvent(a.done);
    return 0;
}
// Another thread holds the close inside the pack (0) or write (1) call and asks. Returns whether the answer came while the close was inside.
struct PwtHold { PwtAsk* ask; int where; bool early; };
static DWORD WINAPI PwtHoldThread(void* p) {
    PwtHold& h = *(PwtHold*)p;
    WaitForSingleObject(g_pwtIn[h.where], INFINITE);
    if (g_pwtSetMode >= 0) ts3native_packwait.mode = g_pwtSetMode;
    HANDLE t = CreateThread(NULL, 0, &PwtAskThread, h.ask, 0, NULL);
    WaitForSingleObject(g_pwtAsking, INFINITE);
    h.early = WaitForSingleObject(h.ask->done, 150) == WAIT_OBJECT_0;
    if (g_pwtServe) SetEvent(g_invReady), assert(WaitForSingleObject(g_invDone, 5000) == WAIT_OBJECT_0);  // served although the record is not done
    SetEvent(g_pwtGo[h.where]);
    WaitForSingleObject(t, INFINITE);
    CloseHandle(t);
    return 0;
}
static bool PwtMeet(const DWORD* put, PwtAsk* ask, int where) {
    static const u8 data[16] = {1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16};
    g_pwtIn[where] = CreateEventW(NULL, FALSE, FALSE, NULL), g_pwtGo[where] = CreateEventW(NULL, FALSE, FALSE, NULL);
    ask->done = CreateEventW(NULL, TRUE, FALSE, NULL);
    PwtHold h = {ask, where, false};
    HANDLE t = CreateThread(NULL, 0, &PwtHoldThread, &h, 0, NULL);
    PwtPut(put, data);
    WaitForSingleObject(t, INFINITE);
    CloseHandle(t), CloseHandle(ask->done), CloseHandle(g_pwtIn[where]), CloseHandle(g_pwtGo[where]);
    g_pwtIn[where] = g_pwtGo[where] = NULL;
    return h.early;
}
static volatile LONG g_pwtStop, g_pwtWrong;
static DWORD WINAPI PwtAskLoop(void*) {
    static const DWORD stay[4] = {100, 0, 1, 2}, never[4] = {101, 0, 1, 2};
    while (!g_pwtStop) {
        DWORD info[4] = {};
        if (!(u8)PwOpenHook(g_pwtPkg, NULL, stay, NULL, 1, 6, 1, info) || info[0] != 0x900 || info[3] != 0xFFFF) InterlockedIncrement(&g_pwtWrong);
        if ((u8)PwOpenHook(g_pwtPkg, NULL, never, NULL, 1, 6, 1, NULL)) InterlockedIncrement(&g_pwtWrong);
    }
    return 0;
}

static void TestPackWait() {
    static_assert(sizeof(PackWaitMode) == 0x74 && sizeof(PackWaitCounters) == 0x170 && offsetof(PackWaitCounters, testDelayMs) == 4 && offsetof(PackWaitCounters, verify) == 8 &&
                      offsetof(PackWaitCounters, m) == 0x14 && offsetof(PackWaitMode, asks20) == 0x24 && offsetof(PackWaitMode, waits) == 0x3C && offsetof(PackWaitMode, checkBad) == 0x70,
                  "docs/registry.md ts3native_packwait");
    PackWaitCounters& all = ts3native_packwait;
    PackWaitMode &k0 = all.m[0], &k = all.m[1], &k2 = all.m[2];
    const DWORD* const simSlot0 = g_rtSimTidSlot;
    g_rtSimTidSlot = &g_pwtSimTid, g_pwtSimTid = 0;  // no sim thread, until the route job case
    const PwOpenFn open0 = g_pwOpen;
    const PwCloseFn close0 = g_pwClose;
    const PwPackFn pack0 = g_pwPack;
    const PwIoFn write0 = g_pwWrite, read0 = g_pwRead;
    const PwFindFn find0 = g_pwFind;
    const PwPlainFn plain0 = g_pwPlain;
    const LockAcquireFn acq0 = g_pwAcq;
    const LockReleaseFn rel0 = g_pwRel;
    const DWORD main0 = g_mainTid, pkgVt0 = g_pwPkgVt, ixVt0 = g_pwIndexVt;
    g_pwOpen = PwtOpen, g_pwClose = PwtClose, g_pwPack = PwtPack, g_pwWrite = PwtWrite, g_pwRead = PwtRead, g_pwFind = PwtFind, g_pwPlain = PwtPlain, g_pwAcq = PwtAcq, g_pwRel = PwtRel;
    g_mainTid = GetCurrentThreadId();
    if (!g_qpf.QuadPart) QueryPerformanceFrequency(&g_qpf);
    g_pwPkgVt = g_pwtPkgVt[0] = 0x11223344;  // the package's vtable pointer is only compared
    g_pwIndexVt = (DWORD)(uintptr_t)g_pwtVt, g_pwtVt[10] = (DWORD)(uintptr_t)&PwtFind;
    memset(&all, 0, sizeof(all)), memset(g_pwtPkg, 0, sizeof(g_pwtPkg));
    g_pwSeq = g_pwShown = 0;
    g_pwtOpens = g_pwtWrong = g_pwtStop = 0;
    *(DWORD*)g_pwtPkg = g_pwPkgVt;
    *(void**)(g_pwtPkg + 0x2D0) = &g_pwtIx;
    g_pwtIx.vt = g_pwtVt, g_pwtIx.n = 0;
    InitializeCriticalSection(PwtLock());
    g_pwtAsking = CreateEventW(NULL, FALSE, FALSE, NULL);
    g_pwtPkg[0x270 + 0x24] = 1;  // the lock is a critical section

    // which files: the sim texture cache's two, by file name, whatever the case
    char name[80];
    struct { const wchar_t* path; bool want; } files[] = {{L"C:\\Docs\\The Sims 3\\simCompositorCache.package", true}, {L"D:/x/WorldCaches\\Sunset Valley_sims.package", true},
        {L"C:\\Docs\\The Sims 3\\compositorCache.package", false}, {L"C:\\a\\CASPartCache.package", false}, {L"C:\\s_sims.package\\save.nhd", false},
        {L"_sims.package", false}, {L"simCompositorCache.packages", false}, {NULL, false}};
    for (auto& f : files) { *(const wchar_t**)(g_pwtPkg + 0x24) = f.path; assert(PwIsOutfitCache(g_pwtPkg, name, sizeof(name)) == f.want); }
    *(DWORD*)g_pwtPkg = 1;
    *(const wchar_t**)(g_pwtPkg + 0x24) = files[0].path;
    assert(!PwIsOutfitCache(g_pwtPkg, name, sizeof(name)));  // another class
    *(DWORD*)g_pwtPkg = g_pwPkgVt;

    static const DWORD in[4] = {100, 0, 1, 2}, off[4] = {101, 0, 1, 2}, a[4] = {1, 0, 1, 2}, b[4] = {2, 0, 1, 2};
    PwtInsert(in, 0x900, 16, 32);
    // mode 1, write: a question about another key is answered while the main thread is inside, lock held, with EA's entry fields
    all.mode = 1;
    PwtAsk q = {in};
    assert(PwtMeet(a, &q, 1) && q.r == 1 && q.info[0] == 0x900 && q.info[1] == 16 && q.info[2] == 32 && q.info[3] == 0xFFFF);
    assert(!g_pwtOpens && k.answered == 1 && k.answeredYes == 1 && k.windows == 1 && k.records == 1 && !k.asks20 && k.sparedUs > 0);
    q = {off};
    assert(PwtMeet(a, &q, 1) && q.r == 0 && k.answered == 2 && k.answeredYes == 1 && !g_pwtOpens);
    // the key being written: waits, then sees the new entry; a real read waits too. Both have their own place in the counters
    q = {b};
    assert(!PwtMeet(b, &q, 1) && q.r == 1 && q.info[0] == 0x60 + 2 * 16 && k.ownKey == 1 && g_pwtOpens == 1 && k.waitWriteUs >= 100000);
    q = {in, true};
    assert(!PwtMeet(a, &q, 1) && q.r == 1 && q.out == 7 && k.realReads == 1 && g_pwtOpens == 2 && k.keptMaxUs >= 100000 && !k.asks20);
    // packing: in mode 1 the question waits for the write (the write stand-in stops until the answer is there: answered in it, not after it), in
    // mode 2 it is answered at once; it waits again when the package has a packer of its own
    q = {in};
    g_pwtWriteWaits = &q;
    assert(!PwtMeet(a, &q, 0) && q.r == 1 && k.asks20 == 1 && !k.asks20Sim && k.waitPackUs >= 100000 && k.answered == 3 && g_pwtOpens == 2);
    // ... and if the asker is the thread that starts the route jobs, it runs the worker's script call meanwhile, before the record is done
    DWORD host0 = 0;
    InvokeJob call = {};
    call.self = &call;
    DWORD* const hostPtr0 = g_hostPtr;
    const HostCallFn hostCall0 = g_hostCallOrig;
    InvokeJob* const inv0 = g_invJob;
    const HANDLE ready0 = g_invReady, doneEv0 = g_invDone;
    const DWORD owner0 = g_async.owner;
    const LONG state0 = g_async.state, hostCalls0 = ts3native_counters.hostCalls, waits0 = ts3native_lockholders.head, ho0 = g_hoOn;
    g_hostPtr = &host0, g_hostCallOrig = PwtHostCall, g_invJob = &call, g_hoOn = 1;
    g_invReady = CreateEventW(NULL, FALSE, FALSE, NULL), g_invDone = CreateEventW(NULL, FALSE, FALSE, NULL);
    g_pwtServe = true, g_pwtServedBy = 0;
    q = {in};
    assert(!PwtMeet(a, &q, 0) && q.r == 1 && k.answered == 4 && g_pwtOpens == 2);
    assert(g_pwtServedBy && g_pwtServedBy == g_pwtSimTid && ts3native_counters.hostCalls == hostCalls0 + 1);
    assert(k.asks20 == 2 && k.asks20Sim == 1 && ts3native_lockholders.head == waits0 + 1);  // and [HitchAttr] Holders sees the wait as before
    const HoRec& ho = ts3native_lockholders.r[(ts3native_lockholders.head - 1) & 63];
    assert(ho.lock == (DWORD)(uintptr_t)PwtLock() && ho.us >= 100000 && ho.waiter == 0);
    g_pwtServe = false, g_pwtWriteWaits = NULL;
    CloseHandle(g_invReady), CloseHandle(g_invDone);
    g_hostPtr = hostPtr0, g_pwtSimTid = 0, g_hostCallOrig = hostCall0, g_invJob = inv0, g_hoOn = ho0, g_invReady = ready0, g_invDone = doneEv0;
    g_async.owner = owner0, g_async.state = state0, ts3native_counters.hostCalls = hostCalls0;
    // data that does not shrink goes through the plain write, with the same window
    g_pwtNoShrink = 1;
    q = {in};
    assert(PwtMeet(a, &q, 1) && q.r == 1 && k.plain == 1 && k.answered == 5 && g_pwtOpens == 2);
    g_pwtNoShrink = 0;
    all.mode = 2;
    q = {in};
    assert(PwtMeet(a, &q, 0) && q.r == 1 && !k2.asks20 && k2.answered == 1 && k.answered == 5);
    *(DWORD*)(g_pwtPkg + 0x390) = 1;
    q = {in};
    assert(!PwtMeet(a, &q, 0) && k2.asks20 == 1);
    *(DWORD*)(g_pwtPkg + 0x390) = 0;
    // mode 0 only measures, in counters of its own; an index of another kind opens no window
    all.mode = 0;
    q = {in};
    assert(!PwtMeet(a, &q, 1) && q.r == 1 && k0.asks20 == 1 && k0.askMaxUs >= 100000 && !k0.answered && !k0.windows && k0.records == 1);
    q = {a};
    assert(!PwtMeet(a, &q, 1) && k0.ownKey == 1 && k0.asks20 == 1 && k0.keptMaxUs >= 100000);
    // the lock held for something else: in every mode the same place, and not among the waits for a record
    for (int m = 0; m < 2; m++) {
        all.mode = m;
        const LONG waits = all.m[m].waits, others = all.m[m].others;
        q = {in};
        q.done = CreateEventW(NULL, TRUE, FALSE, NULL);
        EnterCriticalSection(PwtLock());
        HANDLE t = CreateThread(NULL, 0, &PwtAskThread, &q, 0, NULL);
        WaitForSingleObject(g_pwtAsking, INFINITE);
        Sleep(50);
        LeaveCriticalSection(PwtLock());
        WaitForSingleObject(t, INFINITE);
        CloseHandle(t), CloseHandle(q.done);
        assert(q.r == 1 && all.m[m].others == others + 1 && all.m[m].otherMaxUs >= 20000 && all.m[m].waits == waits);
    }
    // a record keeps its mode: switched to 1 inside it, the question waits in the game's lock and does not try in a circle; switched to 0, it is answered
    all.mode = 0, g_pwtSetMode = 1;
    LONG tries = g_pwtTries, opens = g_pwtOpens;
    q = {in};
    assert(!PwtMeet(a, &q, 1) && q.r == 1 && g_pwtTries == tries && g_pwtOpens == opens + 1 && k0.asks20 == 2);
    all.mode = 1, g_pwtSetMode = 0;
    const LONG answered = k.answered;
    q = {in};
    assert(PwtMeet(a, &q, 1) && q.r == 1 && g_pwtTries == tries && k.answered == answered + 1);
    g_pwtSetMode = -1;
    all.mode = 1, g_pwtVt[10] = 0;
    q = {in};
    const LONG asks = k.asks20;
    assert(!PwtMeet(a, &q, 1) && k.oddIndex == 1 && k.asks20 == asks + 1);
    g_pwtVt[10] = (DWORD)(uintptr_t)&PwtFind;
    // a failed packed write: the unpacked second try lands, both with a window. Both failed: no window stays open, the entry stays out, the next record works
    static const u8 data[16] = {9};
    LONG windows = k.windows, plain = k.plain;
    g_pwtWriteOk = 2;
    assert((u8)PwtPut(a, data) && k.writeFails == 1 && k.plain == plain + 1 && k.windows == windows + 2 && !g_pw.open && !g_pw.pkg && PwtFind(&g_pwtIx, NULL, a));
    g_pwtWriteOk = 0;
    assert(!(u8)PwtPut(a, data) && k.writeFails == 3 && !g_pw.open && !g_pw.pkg && !PwtFind(&g_pwtIx, NULL, a));
    g_pwtWriteOk = 1;
    // Verify: bytes and entry agree; one spoiled byte is seen
    all.verify = 1;
    assert(PwtPut(a, data) == 1 && k.checked == 1 && !k.checkBad && PwtFind(&g_pwtIx, NULL, a));
    g_pwtSpoil = 1;
    assert(PwtPut(a, data) == 1 && k.checked == 2 && k.checkBad == 1);
    g_pwtSpoil = 0, all.verify = 0;
    // the limit of log lines is per mode: a full mode 0 leaves mode 1 its lines
    LONG lines[3] = {};
    for (int i = 0; i < 100; i++) PwSay(lines, 0, "test");
    assert(!PwSay(lines, 0, "test") && lines[0] == kPwLines && PwSay(lines, 1, "test"));
    // not the main thread, another file: EA's way, nothing counted as ours
    const LONG rec = k.records;
    g_mainTid = 0;
    assert(PwtPut(a, data) == 1 && all.offMain == 1 && k.records == rec);
    g_mainTid = GetCurrentThreadId();
    *(const wchar_t**)(g_pwtPkg + 0x24) = files[2].path;
    assert(PwtPut(a, data) == 1 && k.records == rec && all.offMain == 1);
    *(const wchar_t**)(g_pwtPkg + 0x24) = files[0].path;
    // three threads ask all the time while 20,000 records are closed: never a search while the index changes, never a wrong answer
    all.mode = 2, g_pwtSearchInChange = 0;
    HANDLE t[3];
    for (HANDLE& x : t) x = CreateThread(NULL, 0, &PwtAskLoop, NULL, 0, NULL);
    for (DWORD i = 0; i < 20000; i++) {
        const DWORD key[4] = {1 + i % 20, 0, 1, 2};
        assert(PwtPut(key, data) == 1);
    }
    g_pwtStop = 1;
    WaitForMultipleObjects(3, t, TRUE, INFINITE);
    for (HANDLE x : t) CloseHandle(x);
    assert(!g_pwtSearchInChange && !g_pwtWrong && !g_pw.open && !g_pw.pkg);
    printf("selftest packwait ok (files, answer during write / packing with the lock held, own key and real reads wait, mode 0, a record keeps its mode, route worker served, "
           "lock held for something else, other index, failed writes, Verify, line limit per mode, off-main; 20000 records against 3 askers: %ld answered past the lock, %ld waits of 1 ms or more, none during an index change)\n",
           k2.answered, k2.waits);
    DeleteCriticalSection(PwtLock());
    CloseHandle(g_pwtAsking);
    memset(&all, 0, sizeof(all)), memset(&g_pw, 0, sizeof(g_pw));
    g_pwSeen[0] = g_pwSeen[1] = NULL;
    for (int m = 0; m < 3; m++) g_pwRecLines[m] = g_pwWaitLines[m] = g_pwCheckLines[m] = 0;
    g_pwSeq = g_pwShown = 0;
    g_pwOpen = open0, g_pwClose = close0, g_pwPack = pack0, g_pwWrite = write0, g_pwRead = read0, g_pwFind = find0, g_pwPlain = plain0, g_pwAcq = acq0, g_pwRel = rel0;
    g_rtSimTidSlot = simSlot0;
    g_mainTid = main0, g_pwPkgVt = pkgVt0, g_pwIndexVt = ixVt0;
}
