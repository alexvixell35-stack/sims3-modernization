// TestClSliced (docs/384 §13 sliced page-in core, clouded-sliced.inl; docs/370 §113 stubs, clouded-stubs.inl). Included by
// selftest.cpp, called from TestClouded. Real fibers on the selftest thread with a fake "EA" body that calls the proxied kinds.
#ifndef TS3A_TABLE
static int g_tslOrder[64], g_tslN;
static int g_tslBody;  // 0 normal, 1 fault
static DWORD g_tslSpinUs;
static DWORD g_tslGot[16];
static int g_tslGotN;
static void TslSpin(DWORD us) {
    const LONGLONG t = ClQpc();
    while (ClUs(ClQpc() - t) < us) YieldProcessor();
}
static DWORD TslServe(int kind, const DWORD* a) {
    if (g_tslN < 64) g_tslOrder[g_tslN++] = kind;
    assert(!ClSlOnFiber() && GetCurrentFiber() == g_clSlc.main);  // served on the main fiber, never on ours
    if (kind == CL_SL_CREATE || kind == CL_SL_BEGIN || kind == CL_SL_END) TslSpin(g_tslSpinUs);
    return kind == CL_SL_CREATE ? a[3] + 100 : kind * 10;  // create: id lo + 100
}
static const int kTslCreates = 4, kTslDestroys = 2;
static void TslBody() {  // as EA's 0xC70320: begin, (create, progress) x N, drain, tail destroys
    assert(ClSlOnFiber());
    if (g_tslBody == 1) *(volatile int*)0 = 1;  // a hardware fault in this module: ClFault handles it
    DWORD v[12] = {};
    g_tslGot[g_tslGotN++] = ClSlCall(CL_SL_BEGIN, v, 3);
    for (int i = 0; i < kTslCreates; i++) {
        v[3] = (DWORD)i;
        g_tslGot[g_tslGotN++] = ClSlCall(CL_SL_CREATE, v, 12);
        ClSlCall(CL_SL_PROGRESS, NULL, 0);
    }
    g_tslGot[g_tslGotN++] = ClSlCall(CL_SL_END, v, 3);
    for (int i = 0; i < kTslDestroys; i++) ClSlCall(CL_SL_DESTROY, v, 3);
}
static int TslRunAll(DWORD budgetUs) {  // slices until done
    int slices = 0;
    while (!ClSlRun(budgetUs)) assert(++slices < 100);
    ClSlEnd(false);
    return slices + 1;
}
// docs/384 §14.2 GC root hook: a fake GC_push_all_stack records what each collection would scan
static DWORD g_tslMarkMain, g_tslMarkFiber;  // addresses of marker locals
static int g_tslSeen, g_tslPushes, g_tslOrigN, g_tslCollects;
static void __cdecl TslGcOrig() { g_tslOrigN++; }
static void __cdecl TslCollect() { g_tslCollects++; }
static void __cdecl TslPush(DWORD lo, DWORD hi) {
    g_tslPushes++;
    assert(lo < hi && hi - lo < (2u << 20));
    for (DWORD p = lo; p + 4 <= hi; p += 4)
        if (*(const DWORD*)(uintptr_t)p == 0x5EED1234) g_tslSeen |= 1;  // the fiber's ebx, spilled by ClSlSwitch
    if (g_tslMarkFiber >= lo && g_tslMarkFiber < hi) g_tslSeen |= 2;
    if (g_tslMarkMain >= lo && g_tslMarkMain < hi) g_tslSeen |= 4;
}
// the request with a value only ebx holds (callee-saved: SwitchToFiber keeps it only in the heap fiber record)
static __declspec(naked) void TslRegCall() {
    __asm {
        push ebx
        mov ebx, 0x5EED1234
        push 0
        push 0
        push CL_SL_PROGRESS
        call ClSlCall
        add esp, 12
        pop ebx
        ret
    }
}
// [MonoThread] Mode>=1: a worker thread collects (the sim thread stopped on either side)
static DWORD WINAPI TslForeignCollect(void*) { g_tslSeen = 0; ClSlGcPush(); return 0; }
static int TslForeign() {
    HANDLE t = CreateThread(NULL, 0, TslForeignCollect, NULL, 0, NULL);
    assert(t);
    WaitForSingleObject(t, INFINITE);
    CloseHandle(t);
    return g_tslSeen;
}
static void TslBodyGc() {
    volatile DWORD mark = 0xFEEDF00D;
    g_tslMarkFiber = (DWORD)(uintptr_t)&mark;
    TslRegCall();  // served on main: TslServeGc collects with the fiber dormant
    g_tslSeen = 0;
    ClSlGcPush();  // a collection on the fiber: the main stack is pushed too
    assert((g_tslSeen & 4) && mark == 0xFEEDF00D);
    assert((TslForeign() & 6) == 6);  // a worker collects while the sim thread is on the fiber: the fiber whole, the dormant main side
}
static DWORD TslServeGc(int kind, const DWORD*) {
    if (kind == CL_SL_PROGRESS) {
        g_tslSeen = 0;
        ClSlGcPush();
        assert((g_tslSeen & 3) == 3);  // the fiber's marker local and its spilled ebx
        assert((TslForeign() & 3) == 3);  // a worker collects with the fiber dormant: the same
    }
    return 0;
}
// docs/384 §14.2 Model hide: fake hidden-flag store for object ids 0..7 (lo)
static DWORD g_tslHid[8];
static DWORD __cdecl TslHidGet(DWORD lo, DWORD) { return lo < 8 ? g_tslHid[lo] : 0; }
static void __cdecl TslHidSet(DWORD lo, DWORD, DWORD f) { if (lo < 8) g_tslHid[lo] = f; }
static DWORD g_tslVtCalls;
static DWORD __fastcall TslSlot30(DWORD self, DWORD, DWORD a) { return g_tslVtCalls++, self + a; }
static void TestClSliced() {
    // pure: a begin or drain cuts before itself only after work in this slice; budget 0 (flush) never cuts
    assert(ClSlCutBefore(CL_SL_BEGIN, true, 8000) == 1 && ClSlCutBefore(CL_SL_END, true, 8000) == 1 && ClSlCutBefore(CL_SL_BEGIN, false, 8000) == 0);
    assert(ClSlCutBefore(CL_SL_CREATE, true, 8000) == 0 && ClSlCutBefore(CL_SL_END, true, 0) == 0);
    assert(ClSlCutAfter(CL_SL_CREATE, 8000, 8000) == 1 && ClSlCutAfter(CL_SL_CREATE, 7999, 8000) == 0 && ClSlCutAfter(CL_SL_CREATE, 99999, 0) == 0);
    assert(ClSlCutAfter(CL_SL_PROGRESS, 99999, 1) == 0 && ClSlCutAfter(CL_SL_DESTROY, 99999, 1) == 0 && ClSlCutAfter(CL_SL_LOT30, 99999, 1) == 0);
    assert(ClSlCutAfter(CL_SL_BEGIN, 9000, 8000) == 1 && ClSlCutAfter(CL_SL_END, 9000, 8000) == 1);
    // lot+0xD0 between slices: the recursion count on this thread is left whole and entered again
    {
        CRITICAL_SECTION cs;
        InitializeCriticalSection(&cs);
        assert(ClSlCsLeaveAll(&cs) == 0);  // not ours: nothing left
        EnterCriticalSection(&cs), EnterCriticalSection(&cs), EnterCriticalSection(&cs);
        const LONG n = ClSlCsLeaveAll(&cs);
        assert(n == 3 && cs.RecursionCount == 0 && cs.OwningThread == NULL);
        ClSlCsEnterN(&cs, n);
        assert(cs.RecursionCount == 3 && (DWORD)(uintptr_t)cs.OwningThread == GetCurrentThreadId());
        assert(ClSlCsLeaveAll(&cs) == 3);
        DeleteCriticalSection(&cs);
    }
    assert(!ClSlOnFiber());  // no fiber yet: every proxy passes through
    // one call (budget 0 = flush): one slice, order begin, (create, progress) x N, drain, destroys
    const int kAll = 1 + 2 * kTslCreates + 1 + kTslDestroys;
    void* fiber0 = NULL;
    for (int pass = 0; pass < 2; pass++) {  // the second pass reuses the converted main fiber and the page-in fiber (never deleted)
        g_tslN = g_tslGotN = 0, g_tslBody = 0, g_tslSpinUs = 0;
        assert(ClSlStart(TslBody, TslServe) == NULL && ClSlStart(TslBody, TslServe) != NULL);  // one in flight
        if (pass == 0) fiber0 = g_clSlc.fiber;
        assert(g_clSlc.fiber && g_clSlc.fiber == fiber0);
        assert(TslRunAll(0) == 1 && g_clSlc.done && !g_clSlc.faulted && g_tslN == kAll && !g_clSlc.live && g_clSlc.fiber == fiber0);
        assert(g_tslOrder[0] == CL_SL_BEGIN && g_tslOrder[1] == CL_SL_CREATE && g_tslOrder[2] == CL_SL_PROGRESS && g_tslOrder[kAll - kTslDestroys - 1] == CL_SL_END && g_tslOrder[kAll - 1] == CL_SL_DESTROY);
        assert(g_tslGotN == kTslCreates + 2 && g_tslGot[0] == CL_SL_BEGIN * 10 && g_tslGot[1] == 100 && g_tslGot[kTslCreates] == 100 + kTslCreates - 1 && g_tslGot[kTslCreates + 1] == CL_SL_END * 10);
    }
    // a small budget with every served call over it: begin; one create per slice; the drain in a slice of its own; then the tail
    g_tslN = g_tslGotN = 0, g_tslSpinUs = 300;
    assert(ClSlStart(TslBody, TslServe) == NULL);
    assert(!ClSlRun(100) && g_tslN == 1 && g_tslOrder[0] == CL_SL_BEGIN);
    assert(!ClSlRun(100) && g_tslN == 2 && g_tslOrder[1] == CL_SL_CREATE && g_clSlc.slices == 2);
    const int rest = TslRunAll(100);
    assert(2 + rest == kTslCreates + 4 && g_tslN == kAll && g_tslGotN == kTslCreates + 2 && g_tslGot[2] == 101);  // slices = N creates + begin + drain + tail + start
    assert(g_clSlc.slices == (DWORD)(kTslCreates + 4) && g_clSlc.maxUs >= 300);
    // a flush in the middle finishes it in one more slice
    g_tslN = g_tslGotN = 0;
    assert(ClSlStart(TslBody, TslServe) == NULL && !ClSlRun(100) && !ClSlRun(100));
    assert(ClSlRun(0) && g_tslN == kAll);
    ClSlEnd(false);
    // a fault on the fiber ends it (handled by ClFault), the state resets for the next one
    const LONG faults = ts3native_clouded.faults;
    g_tslN = g_tslGotN = 0, g_tslBody = 1;
    assert(ClSlStart(TslBody, TslServe) == NULL && ClSlRun(0) && g_clSlc.faulted && g_tslN == 0 && ts3native_clouded.faults == faults + 1);
    volatile LONG markState = 1;  // docs/384 §16: a collection in progress first (the dropped fiber stays), then none
    volatile LONG* const markWas = g_clSlMarkState;
    g_clSlMarkState = &markState;
    volatile DWORD markStk[3] = {0x1000, 0, 0x0FFC};  // base, -, top = base - 4: empty
    volatile DWORD* const stkWas = g_clSlMarkStk;
    g_clSlMarkStk = markStk;
    const LONG freed0 = ts3native_counters.spFiberFreed;
    ClSlEnd(true);  // dropped: never switched to again, freed by ClSlDropFree
    assert(g_clSlc.fiber == NULL && g_clSlc.nDropped == 1 && g_clSlc.dropped[0] == fiber0 && !g_clSlc.live && !g_clSlc.inSlice && !ClSlOnFiber());
    assert(ClSlDropFree() == 0 && g_clSlc.nDropped == 1 && g_clSlc.dropped[0] == fiber0 && ts3native_counters.spFiberFreed == freed0);  // mark in progress: kept
    g_tslBody = 0, g_tslSpinUs = 0;
    assert(ClSlStart(TslBody, TslServe) == NULL && g_clSlc.fiber && g_clSlc.fiber != fiber0 && g_clSlc.nDropped == 1 && g_clSlc.dropped[0] == fiber0 && TslRunAll(0) == 1 && !g_clSlc.faulted && g_tslN == kAll);
    markState = 0;
    assert(ClSlDropFree() == 1 && g_clSlc.nDropped == 0 && ts3native_counters.spFiberFreed == freed0 + 1 && g_clSlc.fiber);  // the live one stays
    // quit cancel (docs/384 §16): one slice in, the fiber dropped mid-body (never resumed); with no collection it is freed at the
    // next start, which gets a new fiber and runs whole; the fiber in flight is never freed
    {
        void* const f1 = g_clSlc.fiber;
        const LONG reuse = ts3native_counters.spFiberReuse;
        g_tslN = g_tslGotN = 0, g_tslSpinUs = 300;
        assert(ClSlStart(TslBody, TslServe) == NULL && g_clSlc.fiber == f1 && ts3native_counters.spFiberReuse == reuse + 1);
        assert(!ClSlRun(100) && g_tslN == 1 && g_clSlc.live);
        ClSlEnd(true);
        assert(!g_clSlc.live && g_clSlc.fiber == NULL && g_clSlc.nDropped == 1 && g_clSlc.dropped[0] == f1);
        g_tslN = g_tslGotN = 0, g_tslSpinUs = 0;
        assert(ClSlStart(TslBody, TslServe) == NULL && g_clSlc.nDropped == 0 && ts3native_counters.spFiberFreed == freed0 + 2);
        assert(g_clSlc.fiber && TslRunAll(0) == 1 && !g_clSlc.faulted && g_tslN == kAll && g_tslGotN == kTslCreates + 2);
        void* const f2 = g_clSlc.fiber;
        g_clSlc.dropped[g_clSlc.nDropped++] = f2;  // never the fiber in flight (a stale entry naming it is kept)
        assert(ClSlDropFree() == 0 && g_clSlc.nDropped == 1 && g_clSlc.dropped[0] == f2);
        g_clSlc.nDropped = 0;
    }
    // no-leak: 7 drops inside one collection (the old 4-slot list kept the 5th+ allocated) all stay listed while marking,
    // all freed once it ends; the list grows past its first 4 slots
    {
        markState = 1;
        const LONG freedA = ts3native_counters.spFiberFreed;
        void* made[7];
        for (int i = 0; i < 7; i++) {
            g_tslN = g_tslGotN = 0, g_tslSpinUs = 300;
            assert(ClSlStart(TslBody, TslServe) == NULL && g_clSlc.fiber && !ClSlRun(100));
            made[i] = g_clSlc.fiber;
            ClSlEnd(true);
            assert(g_clSlc.fiber == NULL && g_clSlc.nDropped == (DWORD)i + 1 && g_clSlc.dropped[i] == made[i]);
            assert(ClSlDropFree() == 0);
        }
        assert(g_clSlc.capDropped >= 7 && ts3native_counters.spFiberFreed == freedA);
        markState = 0, markStk[2] = 0x1000;  // state idle but an entry on the mark stack: still kept
        assert(ClSlDropFree() == 0 && g_clSlc.nDropped == 7);
        markStk[2] = 0x0FFC;
        for (int i = 0; i < 7; i++)
            for (int j = 0; j < i; j++) assert(made[i] != made[j]);
        markState = 0;
        assert(ClSlDropFree() == 7 && g_clSlc.nDropped == 0 && ts3native_counters.spFiberFreed == freedA + 7);
        g_tslN = g_tslGotN = 0, g_tslSpinUs = 0;
        assert(ClSlStart(TslBody, TslServe) == NULL && TslRunAll(0) == 1 && !g_clSlc.faulted && g_tslN == kAll && !g_clSlc.live);
    }
    g_clSlMarkState = markWas, g_clSlMarkStk = stkWas;
    // GC root hook: from the main side the dormant fiber (marker local + spilled ebx), from the fiber the main stack; EA's push
    // first every time; nothing extra once the body is over
    {
        volatile DWORD mainMark = 0xA11CE5ED;
        g_tslMarkMain = (DWORD)(uintptr_t)&mainMark;
        void(__cdecl* const orig)() = g_clSlGcOrig;
        void(__cdecl* const push)(DWORD, DWORD) = g_clSlPushStack;
        g_clSlGcOrig = TslGcOrig, g_clSlPushStack = TslPush, g_tslOrigN = 0;
        const LONG pm = ts3native_counters.spGcPushMain, pf = ts3native_counters.spGcPushFiber;
        assert(ClSlStart(TslBodyGc, TslServeGc) == NULL && g_clSlc.fiberTop);
        const LONG pw = ts3native_counters.spGcPushForeign;
        assert(TslRunAll(0) == 1 && !g_clSlc.faulted && g_tslOrigN == 4 && mainMark == 0xA11CE5ED);
        assert(ts3native_counters.spGcPushMain == pm + 1 && ts3native_counters.spGcPushFiber == pf + 1 && ts3native_counters.spGcPushForeign == pw + 2);
        g_tslPushes = 0;
        ClSlGcPush();  // no body in flight: EA's push only
        assert(g_tslPushes == 0 && g_tslOrigN == 5);
        g_clSlGcOrig = orig, g_clSlPushStack = push;
    }
    // SlicedGcStress: one collection per slice on the fiber, one after each served create
    {
        void(__cdecl* const coll)() = g_clSlCollect;
        g_clSlCollect = TslCollect, g_clSlGcStress = true, g_tslCollects = 0, g_tslN = g_tslGotN = 0;
        const LONG st = ts3native_counters.spGcStress;
        assert(ClSlStart(TslBody, TslServe) == NULL && TslRunAll(0) == 1 && g_tslN == kAll);
        assert(g_tslCollects == 1 && ts3native_counters.spGcStress == st + 1);  // TslServe is not ClSlServeEa: only the on-fiber one
        g_clSlGcStress = false, g_clSlCollect = coll;
    }
    // Model hide: hidden once per object not hidden already, Model cleared where still set, other bits kept
    {
        DWORD(__cdecl* const get)(DWORD, DWORD) = g_clSlHidGet;
        void(__cdecl* const set)(DWORD, DWORD, DWORD) = g_clSlHidSet;
        g_clSlHidGet = TslHidGet, g_clSlHidSet = TslHidSet;
        g_tslHid[1] = 0, g_tslHid[2] = CL_HID_MODEL, g_tslHid[3] = 2, g_tslHid[4] = 0;
        const LONG h = ts3native_counters.spHidden, u = ts3native_counters.spUnhidden;
        ClSlHide(1, 0), ClSlHide(2, 0), ClSlHide(3, 0), ClSlHide(4, 0);
        assert(g_tslHid[1] == 1 && g_tslHid[2] == 1 && g_tslHid[3] == 3 && g_tslHid[4] == 1 && g_clSlHidN == 3 && ts3native_counters.spHidden == h + 3);
        g_tslHid[4] = 2, g_tslHid[1] = 5;  // a script set them meanwhile
        ClSlUnhideAll();
        assert(g_tslHid[1] == 4 && g_tslHid[2] == 1 && g_tslHid[3] == 2 && g_tslHid[4] == 2 && g_clSlHidN == 0 && ts3native_counters.spUnhidden == u + 2);
        g_clSlHidGet = get, g_clSlHidSet = set;
    }
    // the lot vtable copy: RTTI word and every slot EA's, +0x30 a proxy that passes straight through off our fiber; removal restores
    {
        static DWORD vt[1 + CL_SL_VT_SLOTS];
        for (int i = 0; i <= CL_SL_VT_SLOTS; i++) vt[i] = 0x1000 + (DWORD)i;
        vt[1 + 0x30 / 4] = (DWORD)(uintptr_t)TslSlot30;
        DWORD obj[4] = {(DWORD)(uintptr_t)&vt[1], 0, 0, 0};
        const DWORD o = (DWORD)(uintptr_t)obj;
        assert(!ClIsLotVt(obj[0]) && ClSlVtInstall(o, CL_SL_VT_SLOTS) && !ClSlVtInstall(o, CL_SL_VT_SLOTS));  // one at a time
        assert(obj[0] == (DWORD)(uintptr_t)&g_clSlVt[1] && g_clSlVt[0] == 0x1000 && g_clSlVt[1 + 0x24 / 4] == vt[1 + 0x24 / 4] && ClIsLotVt(obj[0]));
        assert(g_clSlVt[1 + 0x30 / 4] == (DWORD)(uintptr_t)ClSlLot30 && g_clSlVt30Ea == (DWORD)(uintptr_t)TslSlot30);
        g_tslVtCalls = 0;
        assert(((DWORD(__fastcall*)(DWORD, DWORD, DWORD))(uintptr_t)CL_RD(obj[0] + 0x30))(o, 0, 5) == o + 5 && g_tslVtCalls == 1);
        ClSlVtRemove();
        assert(obj[0] == (DWORD)(uintptr_t)&vt[1] && !ClIsLotVt(obj[0]) && g_clSlVtObj == 0);
        assert(!ClSlVtInstall(o, 0x30 / 4));  // too few slots to hold +0x30
    }
    // a lot gone between slices, and a refused quit cancel: dropped, the lot (address 1: any touch faults) never written
    void (*const teardown)(ClLayerState&) = g_clSlTeardown;
    g_clSlTeardown = [](ClLayerState&) {};
    for (int pass = 0; pass < 5; pass++) {  // 2: quit cancel refused inside a slice; 3: accepted, lot gone; 4: a quit pending at the next ask
        g_tslN = g_tslGotN = 0, g_tslSpinUs = 300;
        assert(ClSlStart(TslBody, TslServe) == NULL && !ClSlRun(100));
        memset(&g_clSlL, 0, sizeof g_clSlL);
        g_clSlL.on = true, g_clSlL.id = 0x1234, g_clSlL.ls.lot = 1;
        if (pass == 1) {
            g_clSlL.ls.lot = 0;  // found (no world answers 0): only the pending quit drops it
            g_clSlc.inSlice = true;
            assert(!ClSlCancel("quit") && g_clSlL.quit);
            g_clSlc.inSlice = false;
        }
        if (pass == 2) {  // the first ClFindLot passes (lot 0 = not found), the cancel comes from a served call
            g_clSlL.ls.lot = 0, g_clSlL.held = true;  // held: no lot+0xD0 enter or leave on lot 0
            g_clSlc.serve = [](int kind, const DWORD* a) -> DWORD { assert(!ClSlCancel("quit")); g_clSlL.held = false; return TslServe(kind, a); };
        }
        if (pass == 3) assert(ClSlCancel("quit"));
        else if (pass == 4) g_clSlL.ls.lot = 0, g_clSlL.quit = true, assert(ClSliceImpl(0x5555, -1) != -50);  // the old world's goes first
        else assert(ClSlSlice(0));
        assert(!g_clSlL.on && g_clSlL.rcReady == !pass && g_clSlL.rc == CL_PI_LOTGONE && !g_clSlc.live);
        g_clSlL.rcReady = false, g_tslSpinUs = 0;
        ClSlDropFree();
    }
    // docs/384 §17: an abandoned page-in destroys the objects it made (by their own ids); a gone, replaced or otherwise owned one stays
    {
        static DWORD o[4][16];
        static DWORD dead[4], nDead;
        const ClBesideOps ops = g_clBesideOps;
        g_clBesideOps.find = [](DWORD, ClU64 id) -> DWORD { return id == 3 ? 0 : (DWORD)(uintptr_t)o[(int)id - 1]; };
        static DWORD bad;  // destroying this id faults
        bad = 0;
        g_clBesideOps.destroy = [](DWORD, ClU64 id) { if (id == bad) *(volatile int*)0 = 1; else dead[nDead++] = (DWORD)id; };
        g_clSlMadeN = 0, nDead = 0;
        for (int i = 0; i < 4; i++) o[i][2] = i + 1, o[i][3] = 0, o[i][0x30 / 4] = i == 3 ? 7 : 0, ClSlMadeAdd(1, (DWORD)(uintptr_t)o[i]);
        g_tslN = g_tslGotN = 0, g_tslSpinUs = 300;
        assert(ClSlStart(TslBody, TslServe) == NULL && !ClSlRun(100));
        memset(&g_clSlL, 0, sizeof g_clSlL);
        g_clSlL.on = true, g_clSlL.id = 0x1234;
        assert(ClSlCancel("quit"));
        assert(nDead == 2 && dead[0] == 2 && dead[1] == 1 && !g_clSlMadeN);
        assert(!strcmp(g_clSlReapText, "made=4 destroyed=2 zero-record-skips=0 owned-elsewhere=1 faults=0 when=mid-create"));
        // one faulting destroy leaves the others; a cancel after the drain says so
        nDead = 0, bad = 2, g_clSlSkipN = 1;
        for (int i = 0; i < 4; i++) ClSlMadeAdd(1, (DWORD)(uintptr_t)o[i]);
        g_tslN = g_tslGotN = 0, g_clSlc.holdAtDrain = true;
        assert(ClSlStart(TslBody, TslServe) == NULL);
        for (int i = 0; i < 20; i++) assert(!ClSlRun(100000));  // held after the drain: no destroys, not done
        assert(g_clSlc.drained && g_tslOrder[g_tslN - 1] == CL_SL_END);
        memset(&g_clSlL, 0, sizeof g_clSlL);
        g_clSlL.on = true, g_clSlL.id = 0x1234;
        assert(ClSlCancel("quit"));
        assert(nDead == 1 && dead[0] == 1);
        assert(!strcmp(g_clSlReapText, "made=4 destroyed=1 zero-record-skips=1 owned-elsewhere=1 faults=1 when=after-drain"));
        assert(ClSlStart(TslBody, TslServe) == NULL && !g_clSlc.drained);
        for (int i = 0; i < 20; i++) ClSlRun(100000);
        assert(!g_clSlc.done && ClSlRun(0));  // a flush passes the hold
        ClSlEnd(false);
        g_clSlc.holdAtDrain = false, bad = 0;
        ClSlDropFree();
        // the lot-gone drop (ClSlDrop) reaps the same way
        nDead = 0;
        for (int i = 0; i < 4; i++) ClSlMadeAdd(1, (DWORD)(uintptr_t)o[i]);
        g_tslN = g_tslGotN = 0;
        assert(ClSlStart(TslBody, TslServe) == NULL && !ClSlRun(100));
        memset(&g_clSlL, 0, sizeof g_clSlL);
        g_clSlL.on = true, g_clSlL.id = 0x1234;
        ClSlDrop("lot left the world tree");
        assert(nDead == 2 && dead[0] == 2 && dead[1] == 1 && !g_clSlMadeN);
        g_clBesideOps = ops, g_tslSpinUs = 0;
        ClSlDropFree();
    }
    g_clSlTeardown = teardown;
    memset(&g_clSlL, 0, sizeof g_clSlL);
    // docs/370 §113 stubs: every CloudedNative icall of the live table has exactly one stub row, every row a live icall, and
    // each value has a stub function returning it (64-bit, so int / uint / ulong callers all read it)
    {
        const int nLive = (int)(sizeof kClIcs / sizeof kClIcs[0]), nStub = (int)(sizeof kClStubs / sizeof kClStubs[0]);
        int live = 0;
        for (int i = 0; i < nLive; i++) {
            if (strncmp(kClIcs[i].name, "Ts3Fixes.CloudedNative::", 24)) continue;
            live++;
            int hits = 0;
            for (int j = 0; j < nStub; j++) hits += !strcmp(kClIcs[i].name, kClStubs[j].name);
            assert(hits == 1);
        }
        assert(live == nStub);
        for (int j = 0; j < nStub; j++) {
            const void* f = ClStubFn(kClStubs[j].value);
            assert(f && ((unsigned __int64(__cdecl*)())f)() == (unsigned __int64)(__int64)kClStubs[j].value);
        }
        assert(ClStubFn(7) == NULL);
    }
}
#else
static void TestClSliced() {}
#endif
