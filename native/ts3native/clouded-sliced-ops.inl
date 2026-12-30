// docs/384 §13 P2: the sliced page-in ([Clouded] SlicedPageIn=1, default 0; needs Born live). Included by clouded.cpp after
// ClPageInImpl. Icalls (CL_IC_VERSION 5): PageInSlice(lo, hi, budgetUs) (docs/384 §12.1: budget > 0 one slice, < 0 the rest
// now; 1 = work left, <= 0 = PageIn's rc, -50 another lot in flight); PageInSliced(what) -> 0 in-flight lot lo, 1 hi, 2 slices
// so far, 3 max slice us. Internals: Begin / Step (rc kept until read) / Flush. Sim thread only.
//
// Begin: prep (checks, open, g_clReq) and pre (I/O set, script context vtable copy, lot+0xD0, gates) as the one-call page-in,
// then the lot vtable +0x24 call runs on the fiber (clouded-sliced.inl). Between slices lot+0xD0 is left completely (its count
// kept), g_clGate / g_clGateLot / g_rkMode / g_rkLot are saved and zeroed, g_clReq and g_clInPageIn stay. Done: post (fix-up,
// names, scene add, deferred creators), teardown, end (logs, rc), as the one-call page-in.
// Refused (one-call page-in instead, counted): [MonoThread] Enabled=1 with Mode>=1 (at start: the switch stays off), a fault in
// an earlier sliced page-in this session, no fiber, the script context not on EA's vtable.
// Flush (finish now): ClThunk off our fiber (another lot load), ClSavePre, a sync PageIn, managed PageInFlush.
// Cancel (docs/384 §16): ClQuitImpl drops the page-in in flight (no post, no creates during teardown; the fiber is freed later).
struct ClSlLoad {
    bool on, held, rcReady;
    bool quit;  // a refused quit cancel: dropped before the next slice
    ClU64 id;
    ClPrep p;
    ClLayerState ls;
    LONG csN;
    int gate, rk;
    ClU64 gateLot, rkLot;
    int rc;
    LONGLONG ticks;  // pre + slices + post (total-us)
    LONGLONG frameT0;  // docs/1056 step 1 (NA-N2): start of the call in progress (begin, step or flush); 0 = none
    DWORD maxFrameUs;  // longest such call: prep + pre in the begin, lot-lock waits, the finish frame (max-slice-us leaves them out)
};
static ClSlLoad g_clSlL;
static bool g_clSlOn, g_clSlBad;
static ClU64 ClSlInFlight() { return g_clSlL.on ? g_clSlL.id : 0; }
static bool ClSlRcUnread(ClU64 id) { return id && !g_clSlL.on && g_clSlL.rcReady && g_clSlL.id == id; }
static LONG g_clSlLogN[6];  // per log code: first 5 lines, then counted only (Verbose logs all)
enum { CL_SLL_BEGIN, CL_SLL_DONE, CL_SLL_FLUSH, CL_SLL_REFUSED, CL_SLL_CREATEFAIL, CL_SLL_VT };
// begin / done / create-fail: every line (one per page-in or failed record); docs/384 §15.2: with 5 per session a born fill
// used them all and the re-cloud page-ins after it logged no done line
static bool ClSlLogOk(int code) { return code == CL_SLL_BEGIN || code == CL_SLL_DONE || code == CL_SLL_CREATEFAIL || InterlockedIncrement(&g_clSlLogN[code]) <= 5 || g_clVerbose; }
static void ClSlRefused(ClU64 id, const char* why) {
    InterlockedIncrement(&ts3native_counters.spRefused);
    if (ClSlLogOk(CL_SLL_REFUSED)) Log("sliced-pagein: refused why=%s lot=0x%016I64X (one-call page-in)", why, id);
}
// docs/384 §14.2: each object a served create makes gets Model hidden (Lot::SetActive between slices can add the objects made
// so far to the scene); restored before the scene add at the end when Model is still set (other bits a script set
// meanwhile stay). Footprint is not touched (NPCs route around the lot through HpClouded). Pure native
// [verified capstone 1.67]: World_ObjectGetHiddenFlags 0x78D400 (cdecl lo, hi), World_ObjectSetHiddenFlags 0x78D360 (cdecl lo,
// hi, flags), both find the object by id and null-check its components.
static const DWORD CL_HID_GET = TS3A(0x0078D400), CL_HID_SET = TS3A(0x0078D360), CL_HID_MODEL = 1;
struct ClSlHid { DWORD lo, hi, old; };
static ClSlHid* g_clSlHid;
static DWORD g_clSlHidN, g_clSlHidCap;
static DWORD(__cdecl* g_clSlHidGet)(DWORD lo, DWORD hi) = (DWORD(__cdecl*)(DWORD, DWORD))(uintptr_t)CL_HID_GET;  // the selftest swaps both
static void(__cdecl* g_clSlHidSet)(DWORD lo, DWORD hi, DWORD flags) = (void(__cdecl*)(DWORD, DWORD, DWORD))(uintptr_t)CL_HID_SET;
static void ClSlHide(DWORD lo, DWORD hi) {
    const DWORD old = g_clSlHidGet(lo, hi);
    if (old & CL_HID_MODEL) return;  // hidden already (or no object): nothing to restore
    if (g_clSlHidN == g_clSlHidCap) {
        const DWORD cap = g_clSlHidCap ? g_clSlHidCap * 2 : 1024;
        void* p = g_clSlHid ? HeapReAlloc(GetProcessHeap(), 0, g_clSlHid, cap * sizeof(ClSlHid)) : HeapAlloc(GetProcessHeap(), 0, cap * sizeof(ClSlHid));
        if (!p) return;  // shortcut: no memory = this object stays visible mid-load (as without the hide)
        g_clSlHid = (ClSlHid*)p, g_clSlHidCap = cap;
    }
    g_clSlHidSet(lo, hi, old | CL_HID_MODEL);
    g_clSlHid[g_clSlHidN++] = {lo, hi, old};
    InterlockedIncrement(&ts3native_counters.spHidden);
}
static DWORD ClSlUnhideAll() {  // restored count
    DWORD n = 0;
    for (DWORD i = 0; i < g_clSlHidN; i++) {
        const ClSlHid& h = g_clSlHid[i];
        const DWORD now = g_clSlHidGet(h.lo, h.hi);
        if (!(now & CL_HID_MODEL)) continue;  // gone, or unhidden since
        g_clSlHidSet(h.lo, h.hi, now & ~CL_HID_MODEL);  // bits a script set meanwhile stay; its own Model hide is undone too: accepted, one bit cannot tell whose it is and a visible lot matters more
        InterlockedIncrement(&ts3native_counters.spUnhidden);
        n++;
    }
    g_clSlHidN = 0;
    return n;
}
// A page-in that is abandoned (quit cancel, lot gone) leaves its objects live in EA's id table: the loader 0xC70320 hands them to
// the lot only after its record loop, so neither the lot nor the world teardown destroys them (docs/384 §17). Kept here to destroy.
struct ClSlMade { DWORD svc, obj, lo, hi; };
static ClSlMade* g_clSlMade;
static DWORD g_clSlMadeN, g_clSlMadeCap;
static DWORD g_clSlSkipN;       // creates of this page-in that made no object
static char g_clSlReapText[192];  // the last reap, for the cancelled / dropped line
static void ClSlMadeAdd(DWORD svc, DWORD obj) {
    if (g_clSlMadeN == g_clSlMadeCap) {
        const DWORD cap = g_clSlMadeCap ? g_clSlMadeCap * 2 : 1024;
        void* p = g_clSlMade ? HeapReAlloc(GetProcessHeap(), 0, g_clSlMade, cap * sizeof(ClSlMade)) : HeapAlloc(GetProcessHeap(), 0, cap * sizeof(ClSlMade));
        if (!p) return;  // shortcut: no memory = this object is left behind, as before the fix
        g_clSlMade = (ClSlMade*)p, g_clSlMadeCap = cap;
    }
    g_clSlMade[g_clSlMadeN++] = {svc, obj, CL_RD(obj + 8), CL_RD(obj + 0xC)};  // the object's own id: a remapped record's id names another object
}
// Destroys only what is still ours: the id still finds the same object, and its manager (obj+0x30, set by the lot's add
// [verified 1.69 0xACD710 / 0x5134D0]) is none or this lot.
static void ClSlReap(DWORD lot) {
    DWORD gone = 0, kept = 0, faults = 0;
    for (DWORD i = g_clSlMadeN; i--;) {
        __try {  // per object: one fault must not leave the rest behind
            const ClSlMade& m = g_clSlMade[i];
            const ClU64 id = m.lo | (ClU64)m.hi << 32;
            if (g_clBesideOps.find(m.svc, id) != m.obj) continue;  // destroyed since
            const DWORD mgr = CL_RD(m.obj + 0x30);
            if (mgr && mgr != lot) kept++;
            else g_clBesideOps.destroy(m.svc, id), gone++;
        } __except (ClFault(GetExceptionInformation())) {
            faults++;
        }
    }
    sprintf_s(g_clSlReapText, "made=%lu destroyed=%lu zero-record-skips=%lu owned-elsewhere=%lu faults=%lu when=%s", g_clSlMadeN, gone, g_clSlSkipN, kept, faults,
        g_clSlc.drained ? "after-drain" : g_clSlMadeN ? "mid-create" : "before-create");
    g_clSlMadeN = g_clSlSkipN = 0;
}
// per page-in, so the line names the lot the collisions belong to; the session totals stay for op 12 / 14
static void ClIdSummary(ClU64 id) {
    Log("clouded: identity collisions=%ld fails=%ld already-there=%d (page-in lot=0x%016I64X; expected 0) session=%ld", g_clCollisions - g_clIdColl0,
        g_clRemapFails - g_clIdFail0, g_clBesideN, id, g_clCollisions);
}
static void ClSlBodyLot() {  // on the fiber: EA's lot load through the lot's slot +0x24 (our thunk passes the loaded world's lot to EA)
    ClLayerState& s = g_clSlL.ls;
    s.r = CL_T4(CL_VT(s.lot, 0x24), s.lot, g_clIo.ctx, g_clIo.table, g_clIo.set, &s.flag);
}
static DWORD ClSlServeEa(int kind, const DWORD* a) {  // on the main fiber: the real call
    typedef DWORD(__fastcall * Fn2)(DWORD, DWORD, DWORD, DWORD);
    DWORD r = 0;
    int skipped = 0;
    switch (kind) {
    case CL_SL_BEGIN: return ClCtxBeginRun((void*)(uintptr_t)a[0], a[1], a[2]);
    case CL_SL_END:
        r = ClCtxEndRun((void*)(uintptr_t)a[0], a[1], a[2]);
        if (!ClSlVtInstall(g_clSlL.ls.lot, CL_SL_VT_SLOTS) && ClSlLogOk(CL_SLL_VT))  // the tail's +0x30 then runs on the fiber
            Log("sliced-pagein: lot vtable copy not installed lot=0x%016I64X (tail +0x30 on the fiber)", g_clSlL.id);
        return r;
    case CL_SL_CREATE:
        skipped = g_clBesideN + g_rkStepN;  // §57.9: a RecordSkip step-over is no failure either
        r = ClCreateBody(a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7], a[8], a[9], a[10], a[11]);
        if (r) ClSlHide(a[3], a[4]), ClSlMadeAdd(a[0], r);
        else g_clSlSkipN++;
        ClSlStressCollect();  // [Clouded] SlicedGcStress: a collection with the fiber dormant (its stack and spilled registers pushed)
        if (!r && g_clBesideN + g_rkStepN == skipped) {  // EA's missing-object Send 0x7E44AD3 then runs on the fiber (docs/384 §15.1: native handler 0x835300): counted
            InterlockedIncrement(&ts3native_counters.spCreateFailFiber);
            if (ClSlLogOk(CL_SLL_CREATEFAIL)) ClCreateFailLog("sliced-pagein: create-fail-msg-on-fiber", g_clSlL.id, a[0], a[3], a[4], a[10]);
        }
        return r;
    case CL_SL_PROGRESS: ((void(__cdecl*)())(uintptr_t)CL_PROGRESS_FN)(); return 0;
    case CL_SL_DESTROY: return ((Fn2)(uintptr_t)CL_DESTROY_FN)(a[0], 0, a[1], a[2]);
    case CL_SL_LOT30: return ((DWORD(__fastcall*)(DWORD, DWORD, DWORD))(uintptr_t)g_clSlVt30Ea)(a[0], 0, a[1]);
    }
    return 0;
}
static void ClSlEnterSlice() {  // lot+0xD0 and the gates back as the fiber left them
    ClSlLoad& L = g_clSlL;
    if (L.held) return;
    ClSlCsEnterN((CRITICAL_SECTION*)(uintptr_t)(L.ls.lot + 0xD0), L.csN);
    if (!L.csN) L.ls.locked = false;  // not ours at the last leave: the teardown must not leave it
    g_clGate = L.gate, g_clGateLot = L.gateLot, g_rkMode = L.rk, g_rkLot = L.rkLot;
    L.held = true;
}
static void ClSlLeaveSlice() {  // an EA lot load between slices sees the vanilla gate; the render thread can take lot+0xD0
    ClSlLoad& L = g_clSlL;
    if (!L.held) return;
    L.gate = g_clGate, L.gateLot = g_clGateLot, L.rk = g_rkMode, L.rkLot = g_rkLot;
    g_clGate = 0, g_clGateLot = 0, g_rkMode = 0, g_rkLot = 0;
    L.csN = ClSlCsLeaveAll((CRITICAL_SECTION*)(uintptr_t)(L.ls.lot + 0xD0));
    L.held = false;
}
// docs/1056 step 1 (NA-N2, lane T3): the wall time of one sliced page-in call, log only (max-frame-us on the done line)
static void ClSlFrameNote() {
    ClSlLoad& L = g_clSlL;
    if (!L.frameT0) return;
    const DWORD us = ClUs(ClQpc() - L.frameT0);
    L.frameT0 = 0;
    if (us > L.maxFrameUs) L.maxFrameUs = us;
}
static void (*g_clSlTeardown)(ClLayerState&) = ClLayerTeardown;  // of a drop; the selftest swaps it
// drop without writing to the lot: it left the world tree between slices (Edit Town), or the quit cancel was refused
// Mid-session: no EndRun (it binds to the lot). The teardown restores the context vtables and destroys ctx / set / reader;
// ScriptCore's mObjectGroupReader / sTaskStates stay until the next BeginLoadObjects overwrites them, no post loads (docs/51).
// The row stays (CL_PI_LOTGONE). A lot back under this id counts as the same lot; one that stays gone ends the row at the
// next ask (-5), so its old page is never loaded into a later lot.
static void ClSlDrop(const char* why) {
    ClSlLoad& L = g_clSlL;
    ClSlLeaveSlice();  // only when a slice holds lot+0xD0, entered while the lot was there
    L.ls.locked = false;
    g_clSlVtObj = 0;
    ClSlEnd(true);
    __try {
        g_clSlTeardown(L.ls);
    } __except (ClFault(GetExceptionInformation())) {
    }
    ClSlReap(L.ls.lot);
    ClIdSummary(L.id);
    g_clSlHidN = 0, g_clInPageIn = 0;
    L.on = false, L.rc = CL_PI_LOTGONE, L.rcReady = !L.quit;
    Log("sliced-pagein: dropped lot=0x%016I64X why=%s slices=%lu %s (lot not touched)", L.id, why, g_clSlc.slices, g_clSlReapText);
}
static void ClSlFinish(bool fault) {  // main fiber: the fiber ended (or faulted); post, teardown, end as the one-call page-in
    ClSlLoad& L = g_clSlL;
    const ClU64 id = L.id;
    const LONGLONG t = ClQpc();
    ClSlVtRemove();
    const bool faulted = fault || g_clSlc.faulted;
    const DWORD slices = g_clSlc.slices, maxUs = g_clSlc.maxUs, busyUs = g_clSlc.busyUs;
    ClSlEnd(faulted);
    ClSlEnterSlice();
    const DWORD hidden = g_clSlHidN;
    DWORD restored = 0;
    __try {
        restored = ClSlUnhideAll();  // before the scene add: it sees the flags of the one-call load
    } __except (ClFault(GetExceptionInformation())) {
        g_clSlHidN = 0;
    }
    int rc = -99;
    if (faulted) {
        g_clSlBad = true;  // no more sliced page-ins this session
        Log("sliced-pagein: fault lot=0x%016I64X: fiber dropped without unwinding, sliced page-ins off for this session. The world may be damaged: do not save.", id);
        __try {
            ClLayerTeardown(L.ls);
        } __except (ClFault(GetExceptionInformation())) {
        }
    } else {
        L.ls.loadUs = busyUs;
        bool ok = false;
        __try {
            __try {
                ClLayerPost(L.ls, ClRowDefer(id));
                ok = true;
            } __finally {
                ClLayerTeardown(L.ls);
            }
        } __except (ClFault(GetExceptionInformation())) {
            ok = false;
        }
        rc = ok ? ClPageInEnd(id, L.p, L.ls.r, L.ls.ctxOk, L.ls.err) : -99;
    }
    ClIdSummary(id);
    g_clInPageIn = 0;
    L.ticks += ClQpc() - t;
    InterlockedIncrement(&ts3native_counters.spDone);
    if ((LONG)maxUs > ts3native_counters.spMaxSliceUs) ts3native_counters.spMaxSliceUs = (LONG)maxUs;
    ClSlFrameNote();  // the finish call, up to here
    if (ClSlLogOk(CL_SLL_DONE))
        Log("sliced-pagein: done lot=0x%016I64X rc=%d slices=%lu max-slice-us=%lu total-us=%lu objects=%d hidden=%lu restored=%lu gc-main=%ld gc-fiber=%ld gc-stress=%ld max-frame-us=%lu",
            id, rc, slices, maxUs, ClUs(L.ticks), ClLotObjects(L.ls.lot), hidden, restored, ts3native_counters.spGcPushMain, ts3native_counters.spGcPushFiber,
            ts3native_counters.spGcStress, L.maxFrameUs);
    L.on = false, L.held = false, L.rc = rc, L.rcReady = true;
}
// one slice on the main fiber (budget 0: until done); true when the page-in finished (rc in L.rc, L.rcReady)
static bool ClSlSlice(DWORD budgetUs) {
    ClSlLoad& L = g_clSlL;
    if (!L.on) return true;
    if (g_clSlc.inSlice || GetCurrentThreadId() != g_clSlc.tid || GetCurrentFiber() != g_clSlc.main) return false;
    const LONGLONG t = ClQpc();
    if (L.quit) return ClSlDrop("quit pending"), true;
    if (ClFindLot(L.id) != L.ls.lot) return ClSlDrop("lot left the world tree"), true;
    ClSlEnterSlice();
    bool done = false, fault = false;
    const bool wasDrained = g_clSlc.drained;
    __try {
        done = ClSlRun(budgetUs);
    } __except (ClFault(GetExceptionInformation())) {
        fault = true;  // a served call faulted: the fiber waits for an answer it never gets
    }
    g_clSlc.inSlice = false;
    InterlockedIncrement(&ts3native_counters.spSlices);
    L.ticks += ClQpc() - t;
    if (g_clSlc.holdAtDrain && g_clSlc.drained && !wasDrained && !done)
        Log("sliced-pagein: holding after drain lot=0x%016I64X slices=%lu", L.id, g_clSlc.slices);
    if (g_clVerbose) Log("sliced-pagein: slice lot=0x%016I64X n=%lu us=%lu budget-us=%lu%s", L.id, g_clSlc.slices, ClUs(ClQpc() - t), budgetUs, done || fault ? " last" : "");
    if (L.quit) return ClSlDrop("quit pending"), true;  // refused inside this slice
    if (!done && !fault) {
        ClSlLeaveSlice();
        ClSlFrameNote();
        return false;
    }
    ClSlFinish(fault);
    return true;
}
static bool ClSlFlush(const char* why) {
    ClSlLoad& L = g_clSlL;
    if (!L.on) return false;
    if (g_clSlc.inSlice || ClSlOnFiber() || GetCurrentThreadId() != g_clSlc.tid) {  // nested in a served call, or another thread
        if (ClSlLogOk(CL_SLL_FLUSH)) Log("sliced-pagein: flush refused lot=0x%016I64X why=%s (inside a slice or off the sim thread)", L.id, why);
        return false;
    }
    InterlockedIncrement(&ts3native_counters.spFlushes);
    if (ClSlLogOk(CL_SLL_FLUSH)) Log("sliced-pagein: flush lot=0x%016I64X why=%s", L.id, why);
    L.frameT0 = ClQpc();
    return ClSlSlice(0);
}
// docs/384 §16: world quit drops the page-in in flight instead of finishing it (finishing ran EA's lot load to the end and the
// post, creating objects while the world is torn down). Nothing is saved at quit and the next load reads the save. Between
// slices lot+0xD0 is fully left (ClSlLeaveSlice): not re-entered, so the teardown must not leave it. No unhide calls (the
// objects made so far die with the world), no post, no scene add, g_clSlBad untouched. The fiber is dropped (ClSlEnd(true))
// and freed by ClSlDropFree at once when no collection runs, else at the next sliced start.
static bool ClSlCancel(const char* why) {
    ClSlLoad& L = g_clSlL;
    if (!L.on) return false;
    if (g_clSlc.inSlice || ClSlOnFiber() || GetCurrentThreadId() != g_clSlc.tid) {
        Log("sliced-pagein: cancel refused lot=0x%016I64X why=%s (inside a slice or off the sim thread)", L.id, why);
        L.quit = true;  // the only caller is world quit
        return false;
    }
    if (ClFindLotWalk(L.id) != L.ls.lot) return L.quit = true, ClSlDrop(why), true;
    const DWORD slices = g_clSlc.slices;
    ClSlVtRemove();
    ClSlLeaveSlice();
    L.ls.locked = false;
    ClSlEnd(true);
    __try {
        g_clSlTeardown(L.ls);
    } __except (ClFault(GetExceptionInformation())) {
    }
    ClSlReap(L.ls.lot);  // after the teardown: the context vtables and gates are EA's again
    ClIdSummary(L.id);
    g_clSlHidN = 0;
    g_clInPageIn = 0;
    L.on = L.held = L.rcReady = false;
    Log("sliced-pagein: cancelled lot=0x%016I64X why=%s slices=%lu %s (fiber dropped: no post, no creates; freed %d)", L.id, why, slices, g_clSlReapText, ClSlDropFree());
    return true;
}
// world quit (ClQuitImpl): the cancel above, with a line when nothing is in flight too (docs/67 §44.2 EA quit crash triage)
static void ClSlQuitCancel() {
    if (!g_clSlL.on) {
        if (g_clSlOn) Log("sliced-pagein: quit cancel none in flight");
        return;
    }
    ClSlCancel("quit");
}
// the rest of a page-in whose call cannot slice (refused after pre): the vtable call in one go
static int ClSlOneCall(ClU64 id) {
    ClSlLoad& L = g_clSlL;
    bool ok = false;
    __try {
        __try {
            L.ls.r = CL_T4(CL_VT(L.ls.lot, 0x24), L.ls.lot, g_clIo.ctx, g_clIo.table, g_clIo.set, &L.ls.flag);
            L.ls.loadUs = ClUs(ClQpc() - L.ls.tLoad);
            ClLayerPost(L.ls, ClRowDefer(id));
            ok = true;
        } __finally {
            ClLayerTeardown(L.ls);
            g_clInPageIn = 0;
        }
    } __except (ClFault(GetExceptionInformation())) {
        ok = false;
    }
    return ok ? ClPageInEnd(id, L.p, L.ls.r, L.ls.ctxOk, L.ls.err) : -99;
}
static int ClSlBeginImpl(ClU64 id, DWORD budgetUs) {
    ClSlLoad& L = g_clSlL;
    if (L.on || L.rcReady || ClPageInBusy()) return -2;  // busy: one in flight, or its rc not read yet (as g_clReq)
    if (!g_clSlOn) return ClPageInImpl(id);
    if (const int nFreed = ClSlDropFree()) Log("sliced-pagein: dropped fibers freed n=%d total=%ld", nFreed, (long)ts3native_counters.spFiberFreed);  // docs/384 §16: also after a fault (no ClSlStart then)
    if (g_clSlBad) return ClSlRefused(id, "a fault in an earlier sliced page-in"), ClPageInImpl(id);
    const LONGLONG t = ClQpc();
    memset(&L, 0, sizeof L);
    L.frameT0 = t;  // docs/1056 step 1: the begin call (prep + pre + the first slice)
    g_clInPageIn = id, g_clRemapFailN = 0, ClRemapDrainNative();
    g_clSlMadeN = g_clSlSkipN = 0, g_clIdColl0 = g_clCollisions, g_clIdFail0 = g_clRemapFails;
    int rc = ClPageInPrep(id, L.p);
    if (rc) return g_clInPageIn = 0, rc;
    ClLayerState& s = L.ls;
    s.lot = L.p.lot, s.id = id, s.pkg = L.p.pkg, s.keepGate = L.p.keeps ? 2 : 0, s.rsMode = 0, s.flag = 1, s.def = L.p.def;
    bool pre = false;
    __try {
        pre = ClLayerPre(s, true);
    } __finally {
        if (AbnormalTermination()) ClLayerTeardown(s), g_clInPageIn = 0;  // CL_GUARDED logs the fault, -99
    }
    if (!pre) {
        ClLayerTeardown(s), g_clInPageIn = 0;
        return ClPageInEnd(id, L.p, s.r, s.ctxOk, s.err);
    }
    const char* why = !s.swapped ? "script context not on EA's vtable" : ClSlGcInstall();
    if (!why) why = ClSlStart(ClSlBodyLot, ClSlServeEa);
    if (why) return ClSlRefused(id, why), ClSlOneCall(id);
    L.on = true, L.held = true, L.id = id, L.ticks = ClQpc() - t;
    if (ClSlLogOk(CL_SLL_BEGIN)) Log("sliced-pagein: begin lot=0x%016I64X budget-us=%lu", id, budgetUs);
    if (!ClSlSlice(budgetUs)) return 1;
    L.rcReady = false;
    return L.rc;
}
static int ClSlStepImpl(DWORD budgetUs) {
    ClSlLoad& L = g_clSlL;
    if (!L.on) {
        if (!L.rcReady) return 2;
        L.rcReady = false;
        return L.rc;
    }
    L.frameT0 = ClQpc();  // docs/1056 step 1: this step call
    if (!ClSlSlice(budgetUs)) return 1;
    L.rcReady = false;
    return L.rc;
}
static int ClSlFlushImpl() {
    ClSlLoad& L = g_clSlL;
    if (L.on && !ClSlFlush("managed")) return 1;  // refused (inside a slice): still in flight
    if (!L.rcReady) return 2;
    L.rcReady = false;
    return L.rc;
}
static const int CL_SL_HOLD_DRAIN = 0x40000000;
// docs/384 §12.1 (P1's contract): PageInSlice(lo, hi, budgetUs): budget > 0 one slice (the first call begins), budget < 0 the
// rest now; 1 = work left, <= 0 = done with PageIn's rc. Another lot while one is in flight (or its rc unread): -50 (busy).
static int ClSliceImpl(ClU64 id, int budgetUs) {
    const ClSlLoad& L = g_clSlL;
    g_clSlc.holdAtDrain = budgetUs > 0 && (budgetUs & CL_SL_HOLD_DRAIN);  // only the harness op "quitwant:drain" sets the bit
    if (budgetUs > 0) budgetUs &= ~CL_SL_HOLD_DRAIN;
    if (L.on && L.quit) ClSlSlice(0);  // the old world's page-in goes first
    if ((L.on || L.rcReady) && L.id != id) return -50;
    if (L.on) return budgetUs < 0 ? ClSlFlushImpl() : ClSlStepImpl((DWORD)budgetUs);
    if (L.rcReady) return ClSlStepImpl(0);  // finished by a native flush (save, lot load): its rc, once
    return budgetUs < 0 ? ClPageInImpl(id) : ClSlBeginImpl(id, (DWORD)(budgetUs ? budgetUs : 1));
}
static int __cdecl ClIcPageInSlice(DWORD lo, DWORD hi, int budgetUs) { CL_GUARDED(ClSliceImpl(ClU(lo, hi), budgetUs)) }
static DWORD __cdecl ClIcPageInSliced(int what) {
    const ClSlLoad& L = g_clSlL;
    switch (what) {
    case 0: return L.on ? (DWORD)L.id : 0;
    case 1: return L.on ? (DWORD)(L.id >> 32) : 0;
    case 2: return g_clSlc.slices;
    case 3: return g_clSlc.maxUs;
    case 4: return g_clSlOn && !g_clSlBad ? 1 : 0;  // docs/370 §154: a begin would slice (older asi: 0, the floor keeps its lot whole)
    }
    return 0;
}
// a sync PageIn while one is in flight finishes that one first (then -2 until ts3fixes' Done for it, as today)
static int ClPageInSyncImpl(ClU64 id) {
    ClSlFlush("sync page-in");
    return ClPageInImpl(id);
}
// ApplyClouded: [Clouded] SlicedPageIn=1 (default 0), Born live
// [MonoThread] Mode>=1 (release: Enabled=1 Mode=1) is no longer refused (1208): a worker collecting while the sim thread is on
// the fiber gets the fiber whole from ClSlGcPush and the sim thread's registers and main stack from MtPushOtherRoots, which
// no longer reads [fiber ESP, main base) as one range (MtEspOnStack)
static void ClSlApply(const wchar_t* ini) {
    const bool create = g_clKeepOn || g_rkOn || g_clBesideOn || PatchCalls("clouded: sliced page-in create (0x939B60 at 0xC71067 gated)", kClKeepSite, 1);
    const bool sites = create && PatchCalls("clouded: sliced page-in progress 0xC5FB60 at 0xC7112C, destroy 0x939420 at 0xC7122A (pass-through off the fiber)", kClSlSites, 2);
    g_clSlOn = create && sites;
    g_clTwinHook = g_clSlOn;
    g_clSlGcStress = g_clSlOn && GetPrivateProfileIntW(L"Clouded", L"SlicedGcStress", 0, ini) != 0;  // diagnostic (docs/384 §14.2)
    const int mt = (int)GetPrivateProfileIntW(L"MonoThread", L"Enabled", 0, ini), mode = (int)GetPrivateProfileIntW(L"MonoThread", L"Mode", 0, ini);
    if (g_clSlOn && mt == 1 && mode >= 1)
        Log("OK   clouded: sliced page-in with [MonoThread] Mode=%d: a worker's collection pushes the fiber whole and the sim thread's main stack", mode);
    if (g_clSlGcStress) Log("OK   clouded: sliced page-in SlicedGcStress=1 (GC_gcollect 0xE4A0B0 after each served create and once per slice on the fiber)");
    if (g_clSlOn)
        Log("OK   clouded: sliced page-in SlicedPageIn=1 (create 0xC71067, progress 0xC7112C, destroy 0xC7122A patched and read back; script context +8/+0xC and lot "
            "vtable +0x30 by copy; fiber 64 KB commit / 1 MB reserve, one per session; GC root push chained at the first sliced page-in; icalls PageInBegin/Step/Flush/Sliced, version %d)", CL_IC_VERSION);
    else Log("SKIP clouded: sliced page-in SlicedPageIn=1: call sites not patched (%s)", create ? "progress / destroy" : "create");
}
static void ClSlQuitReset() { g_clSlL.rcReady = false; }
