// docs/717 [RouteAsync] StartPark (default 0): a START / READY poll does not wait on the sim thread for the running route job
// to apply an overdue deferred footprint record; the START parks and its READY polls drain once no job runs. Included by
// ts3native.cpp after jobyield.cpp (JySlots) and discourage.cpp (g_disc*). Sim thread only, except the hold (ts3native.cpp).
//
// Where the wait was [measured, docs/717 §1]: GetOptionHook START -> DiscPoll(DS_START) -> DiscDrain(force) ->
// WaitAsyncDone(SW_DISC), forced because the oldest record is >= kDiscMaxAgeMs old while another route's job holds +0x918.
//
// What stays the same:
//   - the parked route's plan: queued only after a poll has applied every record that was queued at its START (FbRetry runs
//     right after that poll), then M1's checks again, as a RemovalFirst START; the plan's input is the drained world;
//   - no job starts in between: the hold keeps the worker from its next job until that drain (as DiscDrain's own
//     g_rgOffSimOpen frame did during the wait);
//   - a START that is refused: the drain and its wait happen at this START, as before (StpStartEnd), so the caller's sync
//     plan sees every record;
//   - CANCEL, the D1 / D2 hooks, readers, saves and world close: untouched, they force the drain as before.
// What changes: the records land when the running job ends (next poll), not kDiscMaxAgeMs after they were deferred, and the
// sim thread runs meanwhile. A sim-thread routing read between the job's end and that poll sees the world without them, as
// it does today for records younger than kDiscMaxAgeMs (docs/717 §5 P3).
// shortcut: no Ts3nCounters fields (the layout is reserved per version, docs/registry.md): counts go to the minute log line
// "route start park:". Upgrade to counters with the next reserved version if a harness needs them live.
static LONG g_stpSkips[2];  // polls that left the drain: [0] START points, [1] READY
static LONG g_stpParked;    // STARTs parked for it
static LONG g_stpDrained;   // STARTs refused after such a poll: drained here, with the wait
// g_stpTicksMax (ts3native.cpp, FbRetry): most READY ticks one parked START waited

// A GetOptionHook START / READY poll: true = the overdue drain is left for a later poll (DiscPoll must not run) and the
// worker is held off its next job. site = DS_START / DS_A10START / DS_READY.
static bool StpSkip(DWORD handle, int site) {
    if (g_stpMode != 1) return false;
    const Ts3nCounters& k = ts3native_counters;
    StpIn in = {};
    in.mode = g_stpMode, in.hh = g_stpHh;
    in.start = site != DS_READY;
    in.asyncOn = k.asyncMode == 1 && k.asyncReady;
    in.owner = GetCurrentThreadId() == g_async.owner;
    in.draining = g_discDraining;
    in.inInvoke = g_inInvoke != 0;
    in.jobRuns = g_async.state == A_RUNNING;
    in.count = (unsigned)g_discCount;
    in.ageMs = g_discCount ? GetTickCount() - g_disc[g_discHead].t : 0;
    in.maxAgeMs = kDiscMaxAgeMs;
    in.unseen = handle && (KdScopePeek(handle) == 2 || g_ufH == handle);
    in.canYield = in.jobRuns && in.count && CanYield();
    if (!StpWants(in)) return false;
    InterlockedExchange(&g_stpHoldTick, (LONG)GetTickCount());  // the tick first: a reader of a fresh hold never pairs it with an old tick
    InterlockedExchange(&g_stpHold, 1);
    g_stpSkips[in.start ? 0 : 1]++;
    return true;
}

// After the START of a poll StpSkip left (stp): parked = nothing to do. Refused (or not parked: asyncMode switched off, a
// rewind hold) = the caller plans synchronously right after, so the drain runs here with its wait, as before StartPark.
// The refused route's records (reason, stuck-check mark, scope, UnseenFallback mark) are for that plan: they leave their
// single slots for the drain, because an Add's World_FireEvent 0x11 handler may send a START of its own (jobyield-core.h).
static u8 StpStartEnd(DWORD handle, bool stp, int site, u8 r) {
    if (!stp) return r;
    const AsyncJob* j = r ? JobFor(handle) : NULL;
    if (j && j->state == J_PEND && j->stp) {
        g_stpParked++;
        return r;
    }
    g_stpDrained++;
    JySlots slots;
    int why = 0;
    long scope = 0, ia = 0;
    const bool hasWhy = slots.TakeWhy(handle, &why), hasSc = slots.TakeSc(handle);
    const bool hasScope = slots.TakeScope(handle, &scope, &ia), hasUf = slots.TakeUf(handle);
    DiscDrain(true, site);
    if (hasWhy) slots.PutWhy(handle, why);
    if (hasSc) slots.PutSc(handle);
    if (hasScope) slots.PutScope(handle, scope, ia);
    if (hasUf) slots.PutUf(handle);
    return r;
}

static void StpLog() {
    if (!g_stpMode && !g_stpSkips[0] && !g_stpSkips[1]) return;
    Log("route start park: mode %d hh %d; drains left at START %ld READY %ld, STARTs parked %ld, refused and drained %ld, "
        "max ticks parked %ld, worker held %ld",
        g_stpMode, g_stpHh, g_stpSkips[0], g_stpSkips[1], g_stpParked, g_stpDrained, g_stpTicksMax, g_stpWorkerHeld);
}
