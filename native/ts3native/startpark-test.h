// docs/717 [RouteAsync] StartPark (startpark.cpp, startpark-core.h). Included by selftest.cpp before jobyield-test.h and run
// at the end of TestJobYield: TestRouteAsync's setup, the real worker, the Sim's own task at its root state (CanYield).
static void StpPushOverdue() {  // a deferred record of another world (dropped at its drain: nothing to apply), past kDiscMaxAgeMs
    DiscRec r = {};
    r.lock = (void*)(uintptr_t)1;
    r.t = GetTickCount() - kDiscMaxAgeMs;
    g_disc[(g_discHead + g_discCount) % kDiscCap] = r;
    g_discCount++;
}
// This setup's +0x918 is a CRITICAL_SECTION: LockReleaseHook reads the game lock's level at +0x20 and so never clears
// rgOwnerTid after a sim-thread acquire (a drain); the next START would read M1FrameOpen. The test clears it by hand.
static void StpDrained() { ts3native_counters.rgOwnerTid = 0; }
static void StpCollect(u8* out) {  // kH1's job ends and is collected, then the parked or queued kH2
    WaitReady(kH1);
    StpDrained();
    assert(IcPlanHook(out, kH1) == out);
    WaitReady(kH2);
    assert(IcPlanHook(out, kH2) == out);
    g_rfbHandle = 0, g_scSyncH = 0, g_ufH = 0, g_kdScopeH = 0;
}

static u8 StpStart(DWORD h) {  // Start, naming a refusal in the selftest output
    const u8 r = Start(h);
    if (!r) printf("StartPark: START %08lX refused, why %d (handle %08lX), M1 %d, disc %d, job state %ld\n", h, g_rfbWhy, g_rfbHandle, RtM1Why(), g_discCount, g_async.state);
    return r;
}

static void TestStartPark(u8* out) {
    Ts3nCounters& k = ts3native_counters;
    // 1. the rule (startpark-core.h)
    {
        StpIn s = {};
        s.mode = 1, s.asyncOn = s.owner = s.jobRuns = s.canYield = true, s.count = 1, s.ageMs = 250, s.maxAgeMs = 250;
        assert(StpWants(s));  // READY: no scope rule
        s.start = true;
        assert(!StpWants(s));  // a START of a route not known unseen keeps the wait
        s.unseen = true;
        assert(StpWants(s));
        s.unseen = false, s.hh = 1;
        assert(StpWants(s));  // StartParkHh
        StpIn t = s;
        t.mode = 0;
        assert(!StpWants(t));
        t = s, t.asyncOn = false;
        assert(!StpWants(t));
        t = s, t.owner = false;
        assert(!StpWants(t));
        t = s, t.count = 0;
        assert(!StpWants(t));
        t = s, t.ageMs = 249;
        assert(!StpWants(t));  // not overdue: DiscPoll does not wait, nothing to leave
        t = s, t.jobRuns = false;
        assert(!StpWants(t));  // no job: the drain is free, it runs
        t = s, t.draining = true;
        assert(!StpWants(t));
        t = s, t.inInvoke = true;
        assert(!StpWants(t));
        t = s, t.canYield = false;
        assert(!StpWants(t));  // a caller that cannot sleep waits as before
        assert(!StpHoldLive(0, 1000, 1000, 250) && StpHoldLive(1, 1000, 1000, 250) && StpHoldLive(1, 1249, 1000, 250));
        assert(!StpHoldLive(1, 1250, 1000, 250));              // lapsed
        assert(StpHoldLive(1, 5, 0xFFFFFFF0u, 250));           // across the tick wrap
    }
    assert(!g_discCount && !g_stpHold && !StpHolds());
    g_stpSkips[0] = g_stpSkips[1] = g_stpParked = g_stpDrained = g_stpTicksMax = 0;
    g_icSleepMs = 300;  // every call below falls inside kH1's job
    const LONG sw0 = k.swN[SW_DISC];

    // 2. switch off: the START's poll is not left; DiscPoll waits for the job at disc, as before
    JyJob();
    StpPushOverdue();
    g_kdScopeH = kH2, g_kdScope = 2;
    assert(!StpSkip(kH2, DS_START));
    DiscPoll(DS_START);
    StpDrained();
    assert(g_discCount == 0); assert(k.swN[SW_DISC] == sw0 + 1); assert(g_stpSkips[0] == 0); assert(!g_stpHold);
    assert(StpStart(kH2) == 1);
    assert(JobFor(kH2)); assert(JobFor(kH2)->state != J_PEND); assert(!JobFor(kH2)->stp);
    StpCollect(out);

    // 3. on, a route known unseen: no wait, the START parks, the worker is held off its next job; READY says "not yet"
    // while the job runs; the first poll after it drains, and the START's own READY queues it
    g_stpMode = 1;
    JyJob();
    StpPushOverdue();
    g_kdScopeH = kH2, g_kdScope = 2;
    assert(StpStart(kH2) == 1);
    AsyncJob* j = JobFor(kH2);
    assert(j); assert(j->state == J_PEND); assert(j->stp == 1); assert(g_discCount == 1); assert(g_stpHold); assert(StpHolds());
    assert(g_stpSkips[0] == 1); assert(g_stpParked == 1); assert(g_stpDrained == 0); assert(k.swN[SW_DISC] == sw0 + 1);
    assert(Ready(kH2) == 0); assert(j->state == J_PEND); assert(j->stp == 2); assert(g_stpSkips[1] == 1); assert(g_discCount == 1); assert(g_stpTicksMax == 1);
    WaitReady(kH1);  // its polls leave the drain too while the job runs; the one that finds it done drains first
    StpDrained();
    assert(g_discCount == 0); assert(!g_stpHold); assert(k.swN[SW_DISC] == sw0 + 1);  // drained with no wait counted
    assert(IcPlanHook(out, kH1) == out);
    assert(j->state == J_PEND); assert(j->stp);  // parked until its own poll
    assert(Ready(kH2) == 0); assert(j->state != J_PEND); assert(j->state != J_FREE); assert(!j->stp); assert(j->pend == 1);
    WaitReady(kH2);
    assert(IcPlanHook(out, kH2) == out); assert(g_stpParked == 1);

    // 4. on, a route not known unseen: the wait stays (StartParkHh=0) ...
    JyJob();
    StpPushOverdue();
    g_kdScopeH = 0, g_ufH = 0;
    assert(!StpSkip(kH2, DS_START));
    assert(StpSkip(kH2, DS_READY));  // READY has no scope rule
    StpRelease();
    DiscPoll(DS_START);
    StpDrained();
    assert(g_discCount == 0); assert(k.swN[SW_DISC] == sw0 + 2); assert(g_stpSkips[0] == 1); assert(g_stpParked == 1);
    JyJobEnd(out);
    // ... and parks with StartParkHh=1
    g_stpHh = 1;
    JyJob();
    StpPushOverdue();
    assert(StpStart(kH2) == 1); assert(JobFor(kH2)); assert(JobFor(kH2)->state == J_PEND); assert(g_discCount == 1); assert(k.swN[SW_DISC] == sw0 + 2); assert(g_stpParked == 2);
    StpCollect(out);
    assert(g_discCount == 0); assert(!g_stpHold); assert(k.swN[SW_DISC] == sw0 + 2);

    // 5. a START the poll left but that is refused: drained here with the wait, as before, and
    // the refused route's records are in their slots for the sync plan that follows
    {
        JyJob();
        StpPushOverdue();
        const bool stp = StpSkip(kH2, DS_A10START);
        assert(stp); assert(g_stpHold); assert(g_discCount == 1);
        g_scSyncH = kH2, g_kdScopeH = kH2, g_kdScope = 3, g_kdScopeIa = 9, g_ufH = kH2;
        const u8 r = StpStartEnd(kH2, stp, DS_A10START, AsyncRefuse(kH2, RFB_NOSTART, 1, false));
        StpDrained();
        assert(r == 0); assert(g_stpDrained == 1); assert(g_discCount == 0); assert(!g_stpHold); assert(k.swN[SW_DISC] == sw0 + 3);
        assert(g_rfbHandle == kH2); assert(g_rfbWhy == RFB_NOSTART); assert(g_scSyncH == kH2); assert(g_kdScopeH == kH2); assert(g_kdScope == 3); assert(g_kdScopeIa == 9); assert(g_ufH == kH2);
        JyJobEnd(out);
    }

    // 6. the hold lapses on its own (a poller that never comes back) and a sim wait for the worker drops it
    InterlockedExchange(&g_stpHoldTick, (LONG)(GetTickCount() - kStpHoldMs));
    InterlockedExchange(&g_stpHold, 1);
    assert(!StpHolds());
    InterlockedExchange(&g_stpHoldTick, (LONG)GetTickCount());
    assert(StpHolds());
    WaitAsyncDone(SW_OTHER);
    assert(!g_stpHold); assert(!StpHolds());

    // 7. docs/718 DrainGap: the rule; then the real worker, a record half overdue queued while kH1's job runs and kH2 waits
    {
        DgIn d = {};
        d.mode = 1, d.asyncOn = true, d.npc = true, d.count = 1, d.ageMs = 125, d.minAgeMs = 125;
        assert(DgWants(d));
        DgIn e = d;
        e.mode = 0;
        assert(!DgWants(e));
        e = d, e.asyncOn = false;
        assert(!DgWants(e));
        e = d, e.count = 0;
        assert(!DgWants(e));
        e = d, e.ageMs = 124;
        assert(!DgWants(e));  // young: no gap
        e = d, e.npc = false;
        assert(!DgWants(e));  // a household or unknown-scope job starts at once ...
        e.hh = 1;
        assert(DgWants(e));   // ... unless DrainGapHh=1
    }
    assert(!g_dgHold && !DgHolds() && !WkHeld() && !g_discCount);
    g_stpMode = g_stpHh = 0;  // StartPark off for this case: a READY poll with an overdue record waits at disc, as shipped
    // off: the worker goes from kH1's job straight to kH2's, no gap
    JyJob();
    g_kdScopeH = kH2, g_kdScope = 2;
    assert(StpStart(kH2) == 1);
    assert(JobFor(kH2)->kdScope == 2);
    StpPushOverdue();  // after the STARTs: no poll runs until the gap
    while (g_async.state != A_RUNNING || g_async.handle != kH2) Sleep(0);  // kH2's job runs: the worker is past DgArm
    assert(g_dgGaps == 0 && !g_dgHold);
    StpCollect(out);  // kH1's READY poll waits at disc for kH2's job
    assert(g_discCount == 0);
    // on, an unseen route's job: one gap; the poll in it drains with no job running and ends it
    g_dgMode = 1;
    {
        const LONG ds0 = k.discForced;
        JyJob();
        g_kdScopeH = kH2, g_kdScope = 2;
        assert(StpStart(kH2) == 1);
        StpPushOverdue();
        while (!g_dgGaps) Sleep(0);
        assert(g_dgGaps == 1);
        if (DgHolds() && g_async.state != A_RUNNING) {  // the usual case: we are inside the gap (it lapses after kDgHoldMs)
            DiscPoll(DS_READY);
            StpDrained();
            if (k.discForced == ds0) assert(g_discCount == 0 && !g_dgHold);  // drained in the gap, the hold dropped
        }
        StpCollect(out);
        assert(g_discCount == 0 && !DgHolds() && g_dgGaps == 1);
    }
    // on, a household job (scope 1): no gap without DrainGapHh
    JyJob();
    g_kdScopeH = kH2, g_kdScope = 1;
    assert(StpStart(kH2) == 1);
    StpPushOverdue();
    while (g_async.state != A_RUNNING || g_async.handle != kH2) Sleep(0);  // kH2's job runs: the worker is past DgArm
    assert(g_dgGaps == 1 && g_dgHhSkips == 1 && !g_dgHold);
    StpCollect(out);
    // the hold lapses on its own and a sim wait for the worker drops it
    InterlockedExchange(&g_dgHoldTick, (LONG)(GetTickCount() - kDgHoldMs));
    InterlockedExchange(&g_dgHold, 1);
    assert(!DgHolds() && !WkHeld());
    InterlockedExchange(&g_dgHoldTick, (LONG)GetTickCount());
    assert(DgHolds() && WkHeld());
    WaitAsyncDone(SW_OTHER);
    assert(!g_dgHold && !WkHeld());
    g_dgMode = g_dgHh = 0;
    InterlockedExchange(&g_dgGaps, 0), InterlockedExchange(&g_dgReleased, 0), InterlockedExchange(&g_dgHhSkips, 0);

    g_stpMode = g_stpHh = 0;
    g_stpSkips[0] = g_stpSkips[1] = g_stpParked = g_stpDrained = g_stpTicksMax = 0;
    InterlockedExchange(&g_stpWorkerHeld, 0);
    printf("StartPark (docs/717): rule and hold; off = the START waits at disc; on = an unseen route's START parks with no wait, "
           "READY not yet, drained by the first poll after the job, queued by its own READY; household waits / parks with "
           "StartParkHh; a refused START drains with its records kept; the hold lapses and a sim wait drops it\n");
    printf("DrainGap (docs/718): rule; off = no gap; on = one gap before an unseen route's job with a record 125 ms old, a poll "
           "in it drains and ends it; a household job starts at once; the hold lapses and a sim wait drops it\n");
}
