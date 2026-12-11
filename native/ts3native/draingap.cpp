// docs/718 [RouteAsync] DrainGap (default 0), DrainGapHh (default 0, needs DrainGap=1). Included by ts3native.cpp after
// startpark.cpp (discourage.cpp: g_disc*). DgArm runs on the worker; the hold itself is in ts3native.cpp beside StartPark's.
//
// What changes: with a deferred footprint record at least kDgAgeMs old, the worker waits before its next job until the sim
// thread's next drain or job wait (StpRelease), at most kDgHoldMs. The job then plans with those records applied, which is
// what EA's synchronous plan sees (EA defers nothing); without the gap it would plan before them. The job starts up to
// kDgHoldMs later; one gap a job, so a missing poller costs each job that much at most.
// What stays: the job, its deadline (from its own start), its result handling; DiscPoll's forced wait at kDiscMaxAgeMs when
// no gap came; the exclusion (g_rgOffSimOpen, +0x918).
// shortcut: no Ts3nCounters fields (layout reserved per version): counts go to the minute log line "route drain gap:".
static void DgArm(const AsyncJob* j) {
    if (g_dgMode != 1) return;
    const Ts3nCounters& k = ts3native_counters;
    DgIn in = {};
    in.mode = g_dgMode, in.hh = g_dgHh;
    in.asyncOn = k.asyncMode == 1 && k.asyncReady;
    in.npc = j->uf || j->kdScope >= 2;
    // g_discCount / g_discHead are the sim thread's: read here without a lock. A stale read asks for a gap nobody needs
    // (kDgHoldMs at most) or misses one (today's behaviour); the index is reduced so the read stays inside g_disc
    in.count = (unsigned)g_discCount;
    in.ageMs = in.count ? GetTickCount() - g_disc[(unsigned)g_discHead % kDiscCap].t : 0;
    in.minAgeMs = kDgAgeMs;
    if (!DgWants(in)) {
        if (in.count && in.ageMs >= in.minAgeMs && in.asyncOn) InterlockedIncrement(&g_dgHhSkips);
        return;
    }
    InterlockedExchange(&g_dgHoldTick, (LONG)GetTickCount());  // the tick first, as StpSkip
    InterlockedExchange(&g_dgHold, 1);
    InterlockedIncrement(&g_dgGaps);
}

static void DgLog() {
    if (!g_dgMode && !g_dgGaps) return;
    Log("route drain gap: mode %d hh %d; gaps held %ld, ended by a sim drain or wait %ld, household jobs not held %ld",
        g_dgMode, g_dgHh, g_dgGaps, g_dgReleased, g_dgHhSkips);
}
