// --- [RouteSnap] AskLent and DoorMemoX (docs/189 phase 3, counters v126): selftest. Included by selftest.cpp after
// hostcalls-test.h (its fake door, HcAsk, HcFakeHost) and p5b-test.h (P5bAcq / P5bRel on a real CRITICAL_SECTION).
// AskLent, threaded: a worker thread in a P5c window posts a door ask with the lock lent (P5bAsk -> Proxy), this thread (the
// sim, the jobs' owner) serves it; the callback takes the real lent lock (no borrow), writes a recorded routing write, and the
// job's answer is refused stale. Then: admission rules, the retake path without a P5c window, a tripwire during an ask.
// DoorMemoX: hit / miss / "locked" not kept / invalidation by portal IC, world event, delegate and age / shadow mismatch / flip.
static void* g_auLock;
static volatile LONG g_auCbRet, g_auCbMine, g_auStale;
static void* __fastcall AuFakeHost(void*, void*, void* out, void*, void*, void*) {  // the event 59 handler on the sim
    static const DWORD inf = 0xFFFFFFFF;
    g_auCbRet = LockAcquireHook(g_auLock, NULL, &inf);
    g_auCbMine = P5bOwner(g_auLock) == (LONG)GetCurrentThreadId();
    InterlockedIncrement(&g_spWrites);  // a nested plan's recorded routing write
    LockReleaseHook(g_auLock, NULL);
    return out;
}
static DWORD WINAPI AuWorker(void*) {
    t_p5b = P5B_OPEN;  // inside the clone run's lent window
    t_auJob = false;
    t_p5cRan = true;
    const DWORD seq = 77;
    g_p5cCut[seq & 63].w = g_spWrites;
    InterlockedExchange(&g_p5cCut[seq & 63].seq, (LONG)seq);
    P5bAsk(true);
    const bool lentAsk = g_auAsk == 1 && t_p5b == P5B_OPEN;
    DWORD out = 0;
    InvokeJob v = {{&out, NULL, NULL, NULL}, (void*)0x10, NULL};
    Proxy(v);
    P5bAsk(false);
    g_auStale = lentAsk && !g_auAsk && t_p5b == P5B_OPEN && P5cStale(seq) ? 1 : 0;
    t_p5b = P5B_CLOSED;
    return 0;
}

static void DmxReset() {
    if (g_dmx != g_dmx0) HeapFree(GetProcessHeap(), 0, g_dmx);
    g_dmx = g_dmx0, g_dmxCap = 256, g_dmxI = 0, g_dmxMax = 4096;
    memset(g_dmx0, 0, sizeof(g_dmx0));
}
// docs/321 M11 lane C: live rows are never evicted below the ceiling; every answer equals the newest put of the key
static void TestDoorMemoXGrow() {
    const LONGLONG ticksSave = g_dmxTicks;
    DmxReset();
    g_dmxTicks = 1000000;
    auto key = [](DWORD i, DWORD* k) { for (int j = 0; j < 9; j++) k[j] = i * 31 + j; };
    DWORD kk[9];
    bool stale;
    // under-cap equality: a random put stream over 40 keys answers like a list of every put (newest of the key)
    struct Put { DWORD id; LONG gen; LONGLONG t; };
    static Put all[3000];
    DWORD rng = 12345;
    for (int i = 0; i < 3000; i++) {
        rng = rng * 1103515245u + 12345u;
        all[i] = {(rng >> 8) % 40, (LONG)((rng >> 20) & 3), 1000 + i};
        key(all[i].id, kk);
        DmxPut(kk, 2, all[i].gen, 0, all[i].t);
        for (DWORD q = 0; q < 40; q += 7) {
            const Put* ref = NULL;
            for (int j = i; j >= 0 && !ref; j--) if (all[j].id == q) ref = &all[j];
            key(q, kk);
            const DmxRow* r = DmxFind(kk, ref ? ref->gen : 0, 0, all[i].t, &stale);
            assert(ref ? r && r->t == ref->t && !stale : !r && !stale);
        }
    }
    assert(g_dmxCap == 256);  // 40 keys: one row each, no growth
    // 300 live keys: the table doubles, no live row lost, no cap-full
    DmxReset();
    g_dmxTicks = 1000000;
    const LONG full0 = ts3native_caps.r[CAP_DMX].full;
    for (DWORD i = 0; i < 300; i++) key(1000 + i, kk), DmxPut(kk, 2, 7, 0, 5000 + i);
    assert(g_dmxCap == 512 && ts3native_caps.r[CAP_DMX].full == full0);
    for (DWORD i = 0; i < 300; i++) key(1000 + i, kk), assert(DmxFind(kk, 7, 0, 6000, &stale) && !stale);
    // a dead row is reused before any growth
    g_dmxTicks = 100;
    key(5000, kk), DmxPut(kk, 2, 7, 0, 9000);
    assert(g_dmxCap == 512 && DmxFind(kk, 7, 0, 9000, &stale));
    // ceiling: live rows past g_dmxMax evict in ring order (as the old ring did) and count
    DmxReset();
    g_dmxTicks = 1000000, g_dmxMax = 512;
    for (DWORD i = 0; i < 600; i++) key(2000 + i, kk), DmxPut(kk, 2, 7, 0, 5000 + i);
    assert(g_dmxCap == 512 && ts3native_caps.r[CAP_DMX].full == full0 + 88);
    key(2599, kk), assert(DmxFind(kk, 7, 0, 6000, &stale));
    DmxReset();
    g_dmxTicks = ticksSave;
    printf("DoorMemoX table (docs/321 M11): under-cap answers = newest put of the key, 300 live keys grow 256 -> 512 (no "
           "live row lost), dead row reused first, ceiling evicts in ring order + counts ok\n");
}
static void TestAskLent() {
    static_assert(offsetof(Ts3nCounters, auMode) == 0x4FFC && offsetof(Ts3nCounters, auStaleAfter) == 0x500C &&
                      offsetof(Ts3nCounters, dmxMode) == 0x5014 && offsetof(Ts3nCounters, dmxMismatch) == 0x5028 &&
                      offsetof(Ts3nCounters, auSpare) == 0x5030 && sizeof(Ts3nCounters) == 6902 * 4,
                  "counters v126 layout (docs/registry.md)");
    Ts3nCounters& k = ts3native_counters;
    assert(k.version == 912);
    const size_t v126 = offsetof(Ts3nCounters, auMode);
    memset((u8*)&k + v126, 0, sizeof(Ts3nCounters) - v126);
    const DWORD me = GetCurrentThreadId();
    u8* w = (u8*)VirtualAlloc(NULL, 0x1000, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    void* lock = w + 0x918;
    InitializeCriticalSection((CRITICAL_SECTION*)lock);
    g_auLock = lock;
    const LockAcquireFn sAcq = g_lockOrig;
    const LockReleaseFn sRel = g_rgRelOrig;
    void* const sRgLock = g_rgLock;
    const AsyncSlot sAsync = g_async;
    const LONG sP5bOn = g_p5bOn, sRelease = k.p5bRelease, sTrip = k.p5bRetakeTrip, sAskRt = k.p5bRetakeAsk, sAuAcq = k.p5cAcq;
    g_lockOrig = P5bAcq, g_rgRelOrig = P5bRel, g_rgLock = lock;
    g_async.owner = me, g_async.lock = lock, g_async.state = A_RUNNING;
    g_p5bOn = 1, k.p5bRelease = 1;

    // admission: inside a job callback only an AskLent ask admits, also under an outer gate wait's key
    InterlockedExchange(&g_p5bWin, 1);
    g_inInvoke = 1;
    assert(P5bAllowed(lock) == P5B_NO);
    g_auAsk = 1;
    assert(P5bAllowed(lock) == P5B_AU);
    t_waitKey = 0x00760BFF;
    assert(P5bAllowed(lock) == P5B_AU);
    t_waitKey = 0;
    g_auAsk = 0, g_inInvoke = 0;
    InterlockedExchange(&g_p5bWin, 0);

    // threaded: the ask goes out lent, the callback takes the real lock, the answer is stale
    const HANDLE sReady = g_invReady, sDone = g_invDone, sJob = g_jobReady;
    const HostCallFn sHost = g_hostCallOrig;
    DWORD* const sHostPtr = g_hostPtr;
    static DWORD noHost = 0;
    g_hostPtr = &noHost;
    g_invReady = CreateEventW(NULL, FALSE, FALSE, NULL);
    g_invDone = CreateEventW(NULL, FALSE, FALSE, NULL);
    g_jobReady = CreateEventW(NULL, FALSE, FALSE, NULL);
    g_hostCallOrig = AuFakeHost;
    k.auMode = 1;
    g_p5cJob = 1;
    g_p5bLock = lock, g_p5bN = 1;
    InterlockedExchange(&g_p5bWin, 1);  // the worker's window: the lock is free (lent)
    const LONG bor0 = k.rgBorrows;
    const HANDLE th = CreateThread(NULL, 0, AuWorker, NULL, 0, NULL);
    assert(WaitForSingleObject(g_invReady, 5000) == WAIT_OBJECT_0);
    assert(g_auAsk == 1 && k.auAsks == 1 && k.p5bRetakeAsk == sAskRt);  // posted with no retake
    ServeInvoke(HC_READY);
    assert(WaitForSingleObject(th, 5000) == WAIT_OBJECT_0);
    CloseHandle(th);
    assert(g_auCbRet == 1 && g_auCbMine && k.rgBorrows == bor0 && k.auAcq == 1);  // a real acquire, not a borrow
    assert(g_auStale == 1 && k.auStaleAfter == 1 && !g_auAsk);
    assert(P5bOwner(lock) == 0);  // the callback gave it back: the window's lock is free again
    CloseHandle(g_invReady), CloseHandle(g_invDone), CloseHandle(g_jobReady);
    g_invReady = sReady, g_invDone = sDone, g_jobReady = sJob, g_hostCallOrig = sHost, g_hostPtr = sHostPtr;

    // no P5c window (P5b alone): retaken as before, counted; the reopen is refused here (switch off), the hold stays ours
    g_p5cJob = 0;
    t_p5b = P5B_OPEN;
    P5bAsk(true);
    assert(k.auSkip == 1 && k.p5bRetakeAsk == sAskRt + 1 && t_p5b == P5B_ASK && !g_auAsk && P5bOwner(lock) == (LONG)me);
    k.p5bRelease = 0;
    P5bAsk(false);
    assert(t_p5b == P5B_DONE);
    P5bRel(lock, NULL);
    k.p5bRelease = 1;
    // switch off: retake as before, nothing of ours counted
    k.auMode = 0, g_p5cJob = 1;
    InterlockedExchange(&g_p5bWin, 1);
    t_p5b = P5B_OPEN;
    P5bAsk(true);
    assert(k.auSkip == 1 && k.auAsks == 1 && t_p5b == P5B_ASK && !g_auAsk);
    P5bRel(lock, NULL);
    // a tripwire during a lent ask: the flag closes, the hold comes back for the rest of the run
    k.auMode = 1;
    InterlockedExchange(&g_p5bWin, 1);
    t_p5b = P5B_OPEN;
    P5bAsk(true);
    assert(g_auAsk == 1 && t_p5b == P5B_OPEN);
    P5bAbort();
    assert(!g_auAsk && t_p5b == P5B_DONE && !g_p5bWin && P5bOwner(lock) == (LONG)me && k.p5bRetakeTrip == sTrip + 1);
    P5bRel(lock, NULL);
    t_p5b = P5B_CLOSED;
    g_p5cJob = 0, k.auMode = 0;
    g_p5bLock = NULL, g_p5bN = 0;

    g_lockOrig = sAcq, g_rgRelOrig = sRel, g_rgLock = sRgLock, g_async = sAsync;
    g_p5bOn = sP5bOn, k.p5bRelease = sRelease, k.p5cAcq = sAuAcq;
    k.rgOwnerTid = 0;
    DeleteCriticalSection((CRITICAL_SECTION*)lock);
    VirtualFree(w, 0, MEM_RELEASE);

    // --- DoorMemoX on a dummy call site ---
    u8* code = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    assert(code);
    code[0] = 0xE8;
    *(LONG*)(code + 1) = (LONG)((u8*)HcFakeDoor - (code + 5));
    void* const sDoorJmp = g_hcDoorJmp;
    assert(HcInstallDoor((DWORD)(uintptr_t)code, (DWORD)(uintptr_t)HcFakeDoor) == 3);
    if (!g_qpf.QuadPart) QueryPerformanceFrequency(&g_qpf);
    const DWORD sWorker = g_workerTid;
    InvokeJob* const sInv = g_invJob;
    g_workerTid = me, g_invJob = NULL;
    const LONG sDm = k.dmMode, sOn = g_hcOn;
    k.dmMode = 0, g_hcOn = 0;
    g_dmxTicks = g_qpf.QuadPart / 4;  // 250 ms
    g_dmxDelegate = NULL;
    k.dmxMode = 1, g_dmxLast = 0;
    t_hcScope = 2;  // an unseen job: the memo may answer it (household rule cases below)
    LONG c0 = g_hcFakeCalls;
    t_hcJob = 10, g_hcFakeAns = 2;
    t_jobDoor = JobDoor();  // docs/183 §8: the job's asks for its "routefail job:" text (the worker clears it per job)
    assert(HcAsk(400) == 2 && k.dmxClear == 1 && k.dmxMiss == 1 && g_hcFakeCalls == c0 + 1);  // flip clears, miss, kept
    assert(t_jobDoor.asks == 1 && t_jobDoor.live == 1 && !t_jobDoor.locked && t_jobDoor.nativeLocked == 1);
    t_hcJob = 11, g_hcFakeAns = 1;
    assert(HcAsk(400) == 2 && HcAsk(400, 0x77770000) == 2 && k.dmxHit == 2 && g_hcFakeCalls == c0 + 1);  // other job: memo
    assert(t_jobDoor.asks == 3 && t_jobDoor.live == 1 && !t_jobDoor.locked);  // a memo answer is an ask, not a live one
    t_hcJob = 12;
    assert(HcAsk(401) == 1 && k.dmxMiss == 2);  // "locked": asked, not kept
    assert(t_jobDoor.asks == 4 && t_jobDoor.live == 2 && t_jobDoor.locked == 1 && t_jobDoor.first[0] == 9 && !t_jobDoor.first[1] &&
           t_jobDoor.first[2] == 3 && t_jobDoor.first[3] == 4 && t_jobDoor.first[4] == 1);  // the first locked: portal 9, rooms 3 > 4
    t_hcJob = 13;
    assert(HcAsk(401) == 1 && k.dmxMiss == 3 && g_hcFakeCalls == c0 + 3);
    k.snIc[14]++;  // SetPortalLockStatus: the row no longer holds
    t_hcJob = 14;
    assert(HcAsk(400) == 1 && k.dmxInval == 1 && g_hcFakeCalls == c0 + 4);
    g_hcFakeAns = 2;
    t_hcJob = 15;
    assert(HcAsk(400) == 2 && k.dmxInval == 2);  // the old row seen again (newest for the key), then kept under the new generation
    t_hcJob = 16, g_hcFakeAns = 1;
    assert(HcAsk(400) == 2 && k.dmxHit == 3);
    k.snWev[0x0E]++;  // a lot world event
    assert(HcAsk(400) == 1 && k.dmxInval == 3);
    static DWORD deleg = 0x1000;  // a mod's += re-registers the event 59 delegate
    g_dmxDelegate = &deleg;
    g_hcFakeAns = 2;
    t_hcJob = 17;
    assert(HcAsk(402) == 2);
    deleg = 0x2000;
    t_hcJob = 18, g_hcFakeAns = 1;
    assert(HcAsk(402) == 1 && k.dmxInval == 4);
    g_dmxDelegate = NULL;
    g_hcFakeAns = 2;
    assert(HcAsk(403) == 2);
    g_dmxTicks = 0;  // older than the age cap
    Sleep(1);
    t_hcJob = 19;
    assert(HcAsk(403) == 2 && k.dmxInval == 5);
    g_dmxTicks = g_qpf.QuadPart / 4;
    // docs/585 §8: the routing ICs outside 4-14 that change rooms, door locks or lots move the generation too
    static const int kGenIc[] = {16, 22, 24, 29, 30, 31, 32};
    t_hcJob = 100;
    for (int ic : kGenIc) {
        t_hcJob++, g_hcFakeAns = 2;
        assert(HcAsk(404) == 2);  // kept under the current generation
        const LONG inv = k.dmxInval;
        k.snIc[ic]++;
        t_hcJob++, g_hcFakeAns = 1;
        assert(HcAsk(404) == 1 && k.dmxInval == inv + 1);  // the row no longer holds: live ask
    }
    // shadow: the flip clears, valid rows asked anyway and compared
    k.dmxMode = 2;
    t_hcJob = 20, g_hcFakeAns = 2;
    c0 = g_hcFakeCalls;
    assert(HcAsk(500) == 2 && k.dmxClear == 2 && g_hcFakeCalls == c0 + 1);
    t_hcJob = 21, g_hcFakeAns = 1;
    assert(HcAsk(500) == 1 && k.dmxShadow == 1 && k.dmxMismatch == 1 && g_hcFakeCalls == c0 + 2);
    // op 42: the mismatch waits for ts3fixes, bit by bit (live answer 1 at bits 288+, memo answer 2 at 320+), then frees the slot
    assert(DmxKeyOp(0, 0) == 1 && DmxKeyOp(288, 1) == 1 && DmxKeyOp(289, 1) == 0 && DmxKeyOp(320, 1) == 0 && DmxKeyOp(321, 1) == 1);
    assert(DmxKeyOp(352, 1) == 0 && DmxKeyOp(0, 2) == 1 && DmxKeyOp(0, 0) == 0);
    // docs/585 §10: a door input changed while the checked ask was out (generation, delegate or lot hold): the row went stale
    // during the ask, so it is not compared (no mismatch, the memo stays on) and the live answer is the one used
    {
        const LONG st0 = ts3native_doorgen.staleAsk, sd0 = ts3native_doorgen.staleDiff, sh0 = k.dmxShadow;
        t_hcJob = 23, g_hcFakeAns = 1, g_hcFakeBump = 14;  // SetPortalLockStatus served before the ask
        assert(HcAsk(500) == 1 && k.dmxShadow == sh0 && k.dmxMismatch == 1 && k.dmxMode == 2 && ts3native_doorgen.staleAsk == st0 + 1 &&
               ts3native_doorgen.staleDiff == sd0 + 1);
        g_hcFakeBump = 0, g_hcFakeAns = 2;
        t_hcJob = 24;
        assert(HcAsk(500) == 2);  // kept under the new generation
        t_hcJob = 25, g_hcFakeAns = 1;
        assert(HcAsk(500) == 1 && k.dmxShadow == sh0 + 1 && k.dmxMismatch == 2 && ts3native_doorgen.staleAsk == st0 + 1 &&
               ts3native_doorgen.staleDiff == sd0 + 1);  // no change: still a mismatch
    }
    // back to 1: rows from shadow mode are dropped; off: straight through, nothing counted
    k.dmxMode = 1, g_hcFakeAns = 2;
    t_hcJob = 22;
    assert(HcAsk(500) == 2 && k.dmxClear == 3 && k.dmxHit == 3);
    k.dmxMode = 0;
    const LONG miss = k.dmxMiss;
    assert(HcAsk(500) == 2 && k.dmxMiss == miss);
    // pass-through rules as DoorMemo: a clone run, another thread
    k.dmxMode = 1;
    t_snapRun = 1;
    c0 = g_hcFakeCalls;
    assert(HcAsk(500) == 2 && g_hcFakeCalls == c0 + 1);
    t_snapRun = 0;
    g_workerTid = me + 7;
    assert(HcAsk(500) == 2 && g_hcFakeCalls == c0 + 2);
    g_workerTid = me;
    // household rule (DoorMemoX=3, armed): a valid row for key 600, kept by an unseen job. Household and selected Sims (ts3fixes
    // op 10 = scope 1) and unknown scope (0, no answer) always get the live ask; a seen NPC (3) and an unseen Sim (2) take the memo
    const LONG sArmed = ts3native_doorgen.armed;
    ts3native_doorgen.armed = 1, k.dmxMode = 3;
    t_hcScope = 2, t_hcJob = 30, g_hcFakeAns = 2;
    assert(HcAsk(600) == 2);  // the flip to mode 3 clears; asked, kept
    const LONG ex0 = ts3native_doorgen.exempt, hit0 = k.dmxHit;
    static const LONG kLive[] = {1, 1, 0};  // household, selected, unknown
    for (LONG s : kLive) {
        t_hcScope = s, t_hcJob++, g_dmxSelf = 0;
        c0 = g_hcFakeCalls;
        assert(HcAsk(600) == 2 && g_hcFakeCalls == c0 + 1 && k.dmxHit == hit0);
    }
    assert(ts3native_doorgen.exempt == ex0 + 3);
    static const LONG kMemo[] = {3, 2};  // seen NPC, unseen
    for (LONG s : kMemo) {
        t_hcScope = s, t_hcJob++, g_dmxSelf = 0, g_hcFakeAns = 1;
        c0 = g_hcFakeCalls;
        assert(HcAsk(600) == 2 && g_hcFakeCalls == c0 && ts3native_doorgen.exempt == ex0 + 3);
    }
    assert(k.dmxHit == hit0 + 2);
    // docs/271 [Experimental] HouseholdToo=1: household, selected and unknown scope take the memo as a seen NPC does, each counted
    // once (hhTooLift); unseen and seen-NPC asks are not counted; flag back off = live asks again (the stale-row case below)
    g_hhToo = 1;
    const LONG lift0 = k.hhTooLift;
    for (LONG s : kLive) {
        t_hcScope = s, t_hcJob++, g_dmxSelf = 0, g_hcFakeAns = 1;
        c0 = g_hcFakeCalls;
        assert(HcAsk(600) == 2 && g_hcFakeCalls == c0 && ts3native_doorgen.exempt == ex0 + 3);
    }
    assert(k.hhTooLift == lift0 + 3 && k.dmxHit == hit0 + 5);
    t_hcScope = 3, t_hcJob++, g_dmxSelf = 0;
    assert(HcAsk(600) == 2 && k.hhTooLift == lift0 + 3);
    g_hhToo = 0;
    assert(HhExempt(true) && !HhExempt(false) && k.hhTooLift == lift0 + 3);
    // the sim's answer changed: a household Sim still gets it live (vanilla), and the stale row turns the memo off
    t_hcScope = 1, t_hcJob++, g_hcFakeAns = 1;
    assert(HcAsk(600) == 1 && k.dmxMode == 0);
    // hhsearch-sv-1116: a lot with a privacy / mod door handler (op 36 sub 1) skips the memo: no hit, nothing kept, no compare,
    // so an answer that follows the asking Sim's interaction never turns the memo off; sub 2 frees it, arm (lo 1) clears all
    k.dmxMode = 3, t_hcScope = 2, g_hcFakeAns = 2;
    t_hcJob++, g_dmxSelf = 0;
    assert(HcAsk(700) == 2);  // flip clears, kept
    const LONG held0 = ts3native_doorgen.held, mm0 = k.dmxMismatch;
    assert(DmxScriptOp(700, 1) == 1 && DmxHeld(700) && !DmxHeld(701) && !DmxHeld(0));
    t_hcJob++, g_dmxSelf = 0, g_hcFakeAns = 1;
    c0 = g_hcFakeCalls;
    assert(HcAsk(700) == 1 && g_hcFakeCalls == c0 + 1 && k.dmxMode == 3 && k.dmxMismatch == mm0 && ts3native_doorgen.held == held0 + 1);
    t_hcJob++, g_hcFakeAns = 2;
    assert(HcAsk(700) == 2 && g_hcFakeCalls == c0 + 2);  // not kept: the next ask is live too
    assert(DmxScriptOp(700, 2) == 1 && !DmxHeld(700));
    t_hcJob++;
    assert(HcAsk(700) == 2 && g_hcFakeCalls == c0 + 3);  // free again: a miss, kept
    t_hcJob++, g_dmxSelf = 0;
    assert(HcAsk(700) == 2 && g_hcFakeCalls == c0 + 3);  // memo hit
    for (DWORD l = 1; l <= 33; l++) DmxHoldSet(0x9000 + l, true);  // overflow: every lot held
    assert(DmxHeld(700) && DmxHeld(0));
    assert(DmxScriptOp(1, 0) == 1 && !DmxHeld(700) && !DmxHeld(0x9001));  // arm clears
    g_dmxHoldCap = 64;  // docs/718 [RouteSnap] DoorHoldSlots: 33 held lots fit, only they are held; the 65th overflows as before
    for (DWORD l = 1; l <= 33; l++) DmxHoldSet(0x9000 + l, true);
    assert(!g_dmxHoldAll && DmxHeld(0x9021) && !DmxHeld(700));
    for (DWORD l = 34; l <= 65; l++) DmxHoldSet(0x9000 + l, true);
    assert(g_dmxHoldAll && DmxHeld(700));
    assert(DmxScriptOp(1, 0) == 1 && !DmxHeld(700) && !DmxHeld(0x9021));
    g_dmxHoldCap = 32;
    // docs/729 [RouteSnap] DoorHoldRooms. Off: "room lists on?" (sub 8) answers 1 = no, as a ts3native without the code does
    // to every op 36 call, and a list sent anyway holds the whole lot (the safe side)
    {
        int how = -1;
        assert(!g_dhRooms && DmxScriptOp(0, 8) == 1);
        DmxScriptOp(900, 9), DmxScriptOp(4, 10), DmxScriptOp(900, 11);
        assert(DmxHeld(900, 0x14, &how) && how == DH_WHOLE && DmxHeld(900, 4));
        assert(DmxScriptOp(900, 2) == 1 && !DmxHeld(900));
        // on: lot 900 holds room 4 only (HcAsk's RoomTo; HcAsk(lot, 0x10) asks into room 0x14)
        g_dhRooms = 1;
        assert(DmxScriptOp(0, 8) == 0);
        const LONG gen0 = ts3native_doorgen.gen, lists0 = g_dhLists;
        DmxScriptOp(900, 9), DmxScriptOp(4, 10), DmxScriptOp(4, 10), DmxScriptOp(900, 11);  // the room twice: one entry
        assert(ts3native_doorgen.gen == gen0 + 1 && g_dhLists == lists0 + 1);
        assert(DmxHeld(900, 4, &how) && how == DH_ROOM && DmxHeld(900));
        assert(!DmxHeld(900, 0x14, &how) && how == DH_PASSED);
        assert(!DmxHeld(901, 4, &how) && how == DH_NONE && !DmxHeld(0, 4));
        { LONG n = 0; for (int i = 0; i < g_dmxHoldCap; i++) n += g_dmxHold[i] == 900; assert(n == 1); }
        // an ask into the held room: live every time, nothing kept, no compare (the privacy answer follows the asking Sim)
        const LONG heldA = ts3native_doorgen.held, room0 = g_dhHeldRoom, pass0 = g_dhPassed, mmA = k.dmxMismatch;
        t_hcJob++, g_dmxSelf = 0, g_hcFakeAns = 2;
        c0 = g_hcFakeCalls;
        assert(HcAsk(900) == 2 && g_hcFakeCalls == c0 + 1);
        t_hcJob++, g_hcFakeAns = 1;
        assert(HcAsk(900) == 1 && g_hcFakeCalls == c0 + 2 && k.dmxMode == 3 && k.dmxMismatch == mmA);
        assert(ts3native_doorgen.held == heldA + 2 && g_dhHeldRoom == room0 + 2 && g_dhPassed == pass0);
        // an ask into another room of the same lot: the memo as on a free lot (live and kept, then a hit)
        t_hcJob++, g_dmxSelf = 0, g_hcFakeAns = 2;
        c0 = g_hcFakeCalls;
        assert(HcAsk(900, 0x10) == 2 && g_hcFakeCalls == c0 + 1);
        t_hcJob++, g_dmxSelf = 0, g_hcFakeAns = 1;
        assert(HcAsk(900, 0x10) == 2 && g_hcFakeCalls == c0 + 1 && g_dhPassed == pass0 + 2 && ts3native_doorgen.held == heldA + 2);
        // the Sim walks into room 0x14: the new list is another generation, so the row kept for that room is dead and its
        // asks are live ("locked" now, no mismatch); room 4 is free again
        DmxScriptOp(900, 9), DmxScriptOp(0x14, 10), DmxScriptOp(900, 11);
        t_hcJob++, g_dmxSelf = 0, g_hcFakeAns = 1;
        c0 = g_hcFakeCalls;
        assert(HcAsk(900, 0x10) == 1 && g_hcFakeCalls == c0 + 1 && k.dmxMode == 3 && k.dmxMismatch == mmA);
        assert(!DmxHeld(900, 4) && DmxHeld(900, 0x14));
        t_hcJob++, g_dmxSelf = 0, g_hcFakeAns = 2;
        assert(HcAsk(900) == 2 && g_hcFakeCalls == c0 + 2);
        t_hcJob++, g_dmxSelf = 0;
        assert(HcAsk(900) == 2 && g_hcFakeCalls == c0 + 2);
        // a list being written (odd sequence) reads as held; an empty list frees the lot
        InterlockedIncrement(&g_dmxHoldSeq);
        assert(DmxHeld(901, 4, &how) && how == DH_WHOLE);
        InterlockedIncrement(&g_dmxHoldSeq);
        assert(!DmxHeld(901, 4));
        DmxScriptOp(900, 9), DmxScriptOp(900, 11);
        assert(!DmxHeld(900));
        // more rooms than a list holds, or a commit that is not its start's lot: the whole lot
        DmxScriptOp(902, 9);
        for (DWORD r = 0; r <= (DWORD)kDhStageMax; r++) DmxScriptOp(100 + r, 10);
        DmxScriptOp(902, 11);
        assert(DmxHeld(902, 0x999, &how) && how == DH_WHOLE);
        DmxScriptOp(903, 9), DmxScriptOp(4, 10), DmxScriptOp(904, 11);
        assert(DmxHeld(904, 0x999, &how) && how == DH_WHOLE && !DmxHeld(903));
        // a slot that held a room and then holds a lot holds every room of it; sub 1 over a list holds the whole lot
        assert(DmxScriptOp(1, 0) == 1 && !DmxHeld(902) && !DmxHeld(904));
        DmxScriptOp(910, 9), DmxScriptOp(7, 10), DmxScriptOp(910, 11);
        DmxScriptOp(910, 9), DmxScriptOp(910, 11);
        DmxHoldSet(911, true);
        assert(DmxHeld(911, 3, &how) && how == DH_WHOLE);
        DmxScriptOp(912, 9), DmxScriptOp(7, 10), DmxScriptOp(912, 11);
        assert(!DmxHeld(912, 3) && DmxScriptOp(912, 1) == 1 && DmxHeld(912, 3) && DmxScriptOp(912, 2) == 1 && !DmxHeld(912));
        // rooms take slots: 4 lots x 8 rooms fill the 32, one more entry holds every lot until the arm
        assert(DmxScriptOp(1, 0) == 1);
        for (DWORD l = 0; l < 4; l++) {
            DmxScriptOp(920 + l, 9);
            for (DWORD r = 0; r < 8; r++) DmxScriptOp(r, 10);
            DmxScriptOp(920 + l, 11);
        }
        assert(!g_dmxHoldAll && DmxHeld(923, 7) && !DmxHeld(923, 8) && !DmxHeld(700));
        DmxScriptOp(924, 9), DmxScriptOp(1, 10), DmxScriptOp(924, 11);
        assert(g_dmxHoldAll && DmxHeld(700, 1, &how) && how == DH_WHOLE);
        assert(DmxScriptOp(1, 0) == 1 && !DmxHeld(700) && !DmxHeld(923));
        g_dhRooms = 0;
    }
    // docs/729 [RouteSnap] DoorMemoXHh: a household job (scope 1) takes a valid row's answer; unknown scope and a route marked
    // a player command (DoorShare's class op) ask live; off = live as before
    {
        t_hcScope = 2, t_hcJob++, g_dmxSelf = 0, g_hcFakeAns = 2;
        assert(HcAsk(950) == 2);  // kept by an unseen job
        const LONG ex1 = ts3native_doorgen.exempt, hh0 = g_dhHhHit;
        t_hcScope = 1, t_hcJob++, g_dmxSelf = 0;
        c0 = g_hcFakeCalls;
        assert(HcAsk(950) == 2 && g_hcFakeCalls == c0 + 1 && ts3native_doorgen.exempt == ex1 + 1 && g_dhHhHit == hh0);  // off
        g_dhHh = 1;
        t_hcJob++, g_dmxSelf = 0, g_hcFakeAns = 1;
        assert(HcAsk(950) == 2 && g_hcFakeCalls == c0 + 1 && ts3native_doorgen.exempt == ex1 + 1 && g_dhHhHit == hh0 + 1);
        g_hcFakeAns = 2;
        t_dsBits = DS_C_ORDINARY | DS_C_COMMAND, t_hcJob++, g_dmxSelf = 0;
        assert(HcAsk(950) == 2 && g_hcFakeCalls == c0 + 2 && g_dhHhHit == hh0 + 1);  // the player's command: live
        t_dsBits = 0, t_hcScope = 0, t_hcJob++, g_dmxSelf = 0;
        assert(HcAsk(950) == 2 && g_hcFakeCalls == c0 + 3 && g_dhHhHit == hh0 + 1);  // unknown scope: live
        g_dhHh = 0, t_hcScope = 2;
        assert(k.dmxMode == 3);
    }
    // docs/585 §9 (Becca Bijou, the bouncer of The Prosper Room, at a single-gender door whose answer follows the venue's
    // opening hours): an "unlocked" answer is kept only with the ask's own sub 3 note. Not vouched for (sub 4), no note, or a
    // note for another ask: live, not kept, so the next job asks live too and a later "locked" answer meets no stale row
    static const DWORD kNoKeep[] = {4, 0, 5};
    DWORD lot = 800;
    for (DWORD n : kNoKeep) {
        const LONG un0 = ts3native_doorgen.unnoted, mm1 = k.dmxMismatch;
        g_hcFakeNote = n, g_hcFakeAns = 2, t_hcJob++, g_dmxSelf = 0;
        c0 = g_hcFakeCalls;
        assert(HcAsk(lot) == 2 && g_hcFakeCalls == c0 + 1 && ts3native_doorgen.unnoted == un0 + 1);
        g_hcFakeAns = 1, t_hcJob++, g_dmxSelf = 0;  // 25 ms later the venue opened: "locked"
        assert(HcAsk(lot) == 1 && g_hcFakeCalls == c0 + 2 && k.dmxMismatch == mm1 && k.dmxMode == 3);
        lot++;
    }
    // vouched for (sub 3): kept, the next job's ask is a memo hit; a "locked" answer sends no note and counts nothing here
    g_hcFakeNote = 3, g_hcFakeAns = 2, t_hcJob++, g_dmxSelf = 0;
    c0 = g_hcFakeCalls;
    const LONG un1 = ts3native_doorgen.unnoted;
    assert(HcAsk(lot) == 2 && g_hcFakeCalls == c0 + 1);
    t_hcJob++, g_dmxSelf = 0;
    assert(HcAsk(lot) == 2 && g_hcFakeCalls == c0 + 1 && ts3native_doorgen.unnoted == un1);
    g_hcFakeAns = 1, t_hcJob++;
    assert(HcAsk(lot + 1) == 1 && ts3native_doorgen.unnoted == un1);
    // test-only DoorMemoXCheckEvery=1: a valid row is never answered from, every one is asked live and compared
    g_hcFakeAns = 2, g_dmxEvery = 1;
    const LONG sh0 = k.dmxShadow, hit2 = k.dmxHit;
    c0 = g_hcFakeCalls;
    for (int i = 0; i < 3; i++) t_hcJob++, assert(HcAsk(lot) == 2);
    assert(g_hcFakeCalls == c0 + 3 && k.dmxShadow == sh0 + 3 && k.dmxHit == hit2);
    g_dmxEvery = 8;
    // op 36 hi 5-7: the §9 writer hooks are counted apart, the generation does not move (their source bump does)
    { const LONG w0 = ts3native_doorgen.writers[0], w2 = ts3native_doorgen.writers[2], gen = ts3native_doorgen.gen;
      DmxScriptOp(0, 5), DmxScriptOp(0, 7), DmxScriptOp(0, 7);
      assert(ts3native_doorgen.writers[0] == w0 + 1 && ts3native_doorgen.writers[2] == w2 + 2 && ts3native_doorgen.gen == gen); }
    g_hcFakeNote = 3;
    ts3native_doorgen.armed = sArmed, t_hcScope = 0;
    k.dmxMode = 0;
    t_hcJob = 0;
    g_workerTid = sWorker, g_invJob = sInv, k.dmMode = sDm, g_hcOn = sOn, g_hcDoorJmp = sDoorJmp;
    DmxReset();
    g_dmxLast = 0;
    VirtualFree(code, 0, MEM_RELEASE);
    memset((u8*)&k + v126, 0, sizeof(Ts3nCounters) - v126);
    printf("AskLent + DoorMemoX (v126): lent ask served on a second thread (real acquire, no borrow, stale refused), admission, "
           "retake without a P5c window / switch off, tripwire mid-ask; memo hit / miss / locked not kept / portal IC, world event, "
           "delegate, age invalidation / shadow mismatch / flip clears ok\n");
}
