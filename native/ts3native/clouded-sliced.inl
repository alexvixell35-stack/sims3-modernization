// docs/384 §13 P2: the fiber core of the sliced page-in ([Clouded] SlicedPageIn=1, default 0). Included by clouded.cpp (Steam 1.67
// part) before the proxies that use it; the page-in side (Begin / Step / Flush, the icalls) is clouded-sliced-ops.inl.
//
// EA's lot load 0xC70320 runs unchanged on a fiber of the sim thread (same OS thread: TLS, thread id, critical-section owner).
// Every callee that can reach the script VM is a proxy: on our fiber it posts a request and switches to the main fiber, where
// the step loop runs the real call on the sim thread's own stack (Mono / Boehm scan that stack from its sp) and switches back
// with the result. The step loop ends a slice after a create / begin / drain that passed the budget, and gives a begin or a
// drain a slice of its own. Pure parts and the request / serve round trip are host-tested (clouded-sliced-test.h).
//
// GC (docs/384 §14.2): EA's root push ([0x11949CC] -> 0xD71820) scans only the collecting thread from its sp to the end of
// that stack's committed region [verified capstone 1.67]. While a body is in flight ClSlGcPush (chained in front of it at the
// first sliced page-in) also pushes the other stack: the dormant fiber [fiberSp, fiberTop) from the main side, the main stack
// [mainSp, mainTop) from the fiber. Every switch goes through ClSlSwitch, which spills ebx/esi/edi/ebp onto the stack it
// leaves and records that sp. One fiber for the session, reused. A fiber dropped by a fault or a quit cancel (docs/384 §16) is
// never switched to again and is DeleteFiber'd at the next safe point (ClSlDropFree: no collection in progress, so Boehm's lazy
// interior-pointer path holds no range pushed from it on its mark stack; never the fiber in flight).

enum { CL_SL_NONE, CL_SL_BEGIN, CL_SL_END, CL_SL_CREATE, CL_SL_PROGRESS, CL_SL_DESTROY, CL_SL_LOT30, CL_SL_KINDS };
typedef DWORD (*ClSlServeFn)(int kind, const DWORD* a);
typedef void (*ClSlBodyFn)();
struct ClSlCore {
    void* main;   // the sim thread as a fiber (converted once, never back)
    void* fiber;  // the page-in fiber, NULL when none
    DWORD tid;
    ClSlBodyFn body;
    ClSlServeFn serve;
    volatile int req;  // request posted by the fiber, not yet served
    DWORD a[12], ret;
    volatile bool done, faulted;
    bool inSlice;
    bool live;      // a body in flight (started, not ended)
    bool stressed;  // [Clouded] SlicedGcStress: the on-fiber collection of this slice ran
    bool drained;       // the script drain (CL_SL_END) of this load is served
    bool holdAtDrain;   // harness "quitwant:drain" only (docs/384 §17): budgeted slices stop right after the drain
    DWORD slices, maxUs, busyUs;  // of the current / last sliced load
    volatile DWORD mainSp, fiberSp;  // sp each side left at its last switch (ClSlSwitch: callee-saved registers below it)
    DWORD mainTop, fiberTop;         // TIB StackBase of each side (exclusive end)
    volatile LONG onFiber;           // 1 while the sim thread runs on the fiber (read by a foreign collector)
    void** dropped;                  // fibers dropped by a fault or a cancel, DeleteFiber'd by ClSlDropFree (docs/384 §16);
    DWORD nDropped, capDropped;      // growable (process heap, kept for the session): any number of drops in one collection
};
static ClSlCore g_clSlc;
static int ClFault(const EXCEPTION_POINTERS* x);  // clouded.cpp: logs "native fault", counts it
static bool ClSlOnFiber() { return g_clSlc.fiber && GetCurrentFiber() == g_clSlc.fiber; }  // a non-fiber thread reads 0x1E00 there: never equal
static void(WINAPI* const g_clSlStf)(void*) = SwitchToFiber;
// every switch: the callee-saved registers go onto the stack being left (SwitchToFiber keeps them only in the heap fiber
// record, which no GC scans), then that sp is stored for ClSlGcPush; stdcall (to, &sp)
static __declspec(naked) void __stdcall ClSlSwitch(void* /*to*/, volatile DWORD* /*sp*/) {
    __asm {
        push ebx
        push esi
        push edi
        push ebp
        mov eax, [esp + 24]   // &sp (4 regs + return address + to)
        mov [eax], esp
        push dword ptr [esp + 20]  // to
        call dword ptr [g_clSlStf]
        pop ebp
        pop edi
        pop esi
        pop ebx
        ret 8
    }
}
static DWORD ClStackBase() { return (DWORD)(uintptr_t)((NT_TIB*)NtCurrentTeb())->StackBase; }
// [Clouded] SlicedGcStress (diagnostic, default 0): GC_gcollect 0xE4A0B0 (cdecl, no args [verified capstone]) after each served
// create (fiber dormant) and once per slice on the fiber before its switch (sp on the fiber); the selftest swaps the target
static bool g_clSlGcStress;
static void(__cdecl* g_clSlCollect)() = (void(__cdecl*)())(uintptr_t)TS3A(0x00E4A0B0);
static void ClSlStressCollect() {
    if (!g_clSlGcStress) return;
    InterlockedIncrement(&ts3native_counters.spGcStress);
    g_clSlCollect();
}
// fiber side: post the request, run the main fiber, return what it served
static DWORD ClSlCall(int kind, const DWORD* a, int n) {
    ClSlCore& s = g_clSlc;
    for (int i = 0; i < n && i < 12; i++) s.a[i] = a[i];
    if (!s.stressed) s.stressed = true, ClSlStressCollect();  // a collection with sp on the fiber: the main stack must be pushed too
    s.req = kind;
    s.onFiber = 0;
    ClSlSwitch(s.main, &s.fiberSp);
    s.onFiber = 1;
    return s.ret;
}
static void WINAPI ClSlFiberProc(void*) {  // runs one body per start, forever (the fiber is reused; a dropped one is freed, never resumed)
    ClSlCore& s = g_clSlc;
    s.fiberTop = ClStackBase();
    MEMORY_BASIC_INFORMATION m = {};  // docs/67 §50: names the fiber stack's allocation for an off-stack esp at quit (China 1212)
    if (VirtualQuery((void*)(uintptr_t)(s.fiberTop - 1), &m, sizeof m))
        Log("sliced-pagein: fiber %p stack top %08lX alloc %08lX (sim tid %lu)", GetCurrentFiber(), s.fiberTop, (DWORD)(uintptr_t)m.AllocationBase, s.tid);
    for (;;) {
        __try {
            s.body();
        } __except (ClFault(GetExceptionInformation())) {
            s.faulted = true;
        }
        s.done = true;
        s.onFiber = 0;
        ClSlSwitch(s.main, &s.fiberSp);  // the next start switches back here (a faulted fiber is abandoned: never again)
        s.onFiber = 1;
    }
}
// GC root hook (docs/384 §14.2): chained in front of EA's root push. Runs inside the mark (other threads may be suspended
// holding the CRT heap or a game lock): no allocation, no Log, no lock, no CRT call.
static void(__cdecl* g_clSlGcOrig)();
static void(__cdecl* g_clSlPushStack)(DWORD lo, DWORD hi) = (void(__cdecl*)(DWORD, DWORD))(uintptr_t)TS3A(0x00E4CEE0);  // GC_push_all_stack, hi exclusive [verified capstone]
static bool g_clSlGcHook;
static void __cdecl ClSlGcPush() {
    g_clSlGcOrig();
    const ClSlCore& s = g_clSlc;
    if (!s.live) return;
    Ts3nCounters& k = ts3native_counters;
    if (GetCurrentThreadId() == s.tid) {
        if (GetCurrentFiber() == s.fiber) {  // on the fiber: EA pushed the fiber stack; add the main stack
            if (s.mainSp && s.mainSp < s.mainTop) g_clSlPushStack(s.mainSp, s.mainTop), k.spGcPushMain++;
        } else if (s.fiberSp && s.fiberSp < s.fiberTop) g_clSlPushStack(s.fiberSp, s.fiberTop), k.spGcPushFiber++;  // the dormant fiber
        return;
    }
    // another thread collects with the sim thread stopped ([MonoThread] Mode>=1: the worker; vanilla: only the sim thread, docs/29
    // §4.5). MtPushOtherRoots (chained behind us) pushes the sim thread's registers and its registered main stack ([ESP, base)
    // when ESP is on it, else the whole committed main stack). Here: the fiber's whole committed range, whichever side runs (onFiber
    // and fiberSp may be one switch stale when the thread was suspended inside ClSlSwitch), and the dormant main side
    k.spGcPushForeign++;
    if (s.mainSp && s.mainSp < s.mainTop) g_clSlPushStack(s.mainSp, s.mainTop);
    MEMORY_BASIC_INFORMATION mbi;
    if (s.fiberTop && VirtualQuery((const void*)(uintptr_t)(s.fiberTop - 4), &mbi, sizeof mbi) && mbi.State == MEM_COMMIT)
        g_clSlPushStack((DWORD)(uintptr_t)mbi.BaseAddress, s.fiberTop);
}
// at the first sliced page-in (sim thread, after every Apply: chains [MonoThread]'s hook when that one is in): EA's tail
// `mov eax,[0x11949CC]; test eax,eax; jz; jmp eax` at 0xE4D9DC and GC_push_all_stack's head checked first; NULL = installed
static const u8 kClSlGcTail[11] = {0xA1, 0xCC, 0x49, 0x19, 0x01, 0x85, 0xC0, 0x74, 0x02, 0xFF, 0xE0};
static const u8 kClSlPushStack[7] = {0x83, 0x3D, 0xB4, 0x49, 0x19, 0x01, 0x00};  // cmp [0x11949B4],0 (all interior pointers: lazy push)
static const char* ClSlGcInstall() {
    if (g_clSlGcHook) return NULL;
    DWORD* hook = (DWORD*)(uintptr_t)TS3A(0x011949CC);
    if (!Readable(hook, 4) || !*hook || !Matches((void*)(uintptr_t)TS3A(0x00E4D9DC), kClSlGcTail, sizeof kClSlGcTail) ||
        !Matches((void*)(uintptr_t)TS3A(0x00E4CEE0), kClSlPushStack, sizeof kClSlPushStack))
        return "GC root push bytes differ (0xE4D9DC / 0xE4CEE0 / [0x11949CC])";
    g_clSlGcOrig = (void(__cdecl*)())(uintptr_t)*hook;
    const DWORD mine = (DWORD)(uintptr_t)ClSlGcPush;
    if (!Write(hook, &mine, 4)) return "GC root push hook not written";
    g_clSlGcHook = true;
    ts3native_counters.spGcHook = 1;
    Log("OK   clouded: sliced page-in GC root push [0x011949CC] 0x%08lX -> ClSlGcPush (chained; pushes the other stack while a body is in flight)",
        (DWORD)(uintptr_t)g_clSlGcOrig);
    return NULL;
}
// pure (selftest): 1 = end the slice before serving this request (a begin or drain runs at the start of a slice of its own);
// budget 0 = a flush, never cut
static int ClSlCutBefore(int kind, bool did, DWORD budgetUs) { return budgetUs && did && (kind == CL_SL_BEGIN || kind == CL_SL_END) ? 1 : 0; }
// pure (selftest): 1 = end the slice after serving (the budget is checked after each create, begin and drain only: the tail
// after the drain runs in one slice, so the lot vtable copy is only installed inside a slice)
static int ClSlCutAfter(int kind, DWORD elapsedUs, DWORD budgetUs) {
    return budgetUs && elapsedUs >= budgetUs && (kind == CL_SL_CREATE || kind == CL_SL_BEGIN || kind == CL_SL_END) ? 1 : 0;
}
// docs/384 §16: free the dropped fibers once no collection is in progress (EA's mark state [0x11F3078] 0 = MS_NONE, read by
// GC_collection_in_progress 0xE4C060 [verified, gcgate.cpp]) and the mark stack is empty (top [0x1234340] < base [0x1234338]).
// State 0 already implies the empty stack: its only store of 0 (0xE4D38F, MS_ROOTS_PUSHED in GC_mark_some 0xE4D270) runs
// after top < base, nothing pushes a stack range while it is 0 [verified 1.67, docs/51 §790]; the stack test is belt and
// braces for a foreign collector (MonoThread worker). Sim thread, main fiber, outside a slice only. Freed count.
static volatile LONG* g_clSlMarkState = (volatile LONG*)(uintptr_t)TS3A(0x011F3078);  // the selftest points both at locals
static volatile DWORD* g_clSlMarkStk = (volatile DWORD*)(uintptr_t)TS3A(0x01234338);  // [0] base, [2] top (0x1234340)
static int ClSlDropFree() {
    ClSlCore& s = g_clSlc;
    if (s.inSlice || (s.main && GetCurrentFiber() != s.main) || !Readable((const void*)g_clSlMarkState, 4) || *g_clSlMarkState) return 0;
    if (!Readable((const void*)g_clSlMarkStk, 12) || g_clSlMarkStk[2] >= g_clSlMarkStk[0]) return 0;
    int n = 0;
    DWORD keep = 0;
    for (DWORD i = 0; i < s.nDropped; i++) {
        void* const f = s.dropped[i];
        if (f == s.fiber || f == GetCurrentFiber()) {
            s.dropped[keep++] = f;  // never the fiber in flight (a stale entry naming it stays)
            continue;
        }
        DeleteFiber(f);
        n++;
        InterlockedIncrement(&ts3native_counters.spFiberFreed);
    }
    s.nDropped = keep;
    return n;
}
// room for one more drop, taken before a body starts so ClSlEnd(true) never allocates (and never fails); doubles, never shrinks
static bool ClSlDropReserve() {
    ClSlCore& s = g_clSlc;
    if (s.nDropped < s.capDropped) return true;
    const DWORD cap = s.capDropped ? s.capDropped * 2 : 4;
    void* const p = s.dropped ? HeapReAlloc(GetProcessHeap(), 0, s.dropped, cap * sizeof(void*)) : HeapAlloc(GetProcessHeap(), 0, cap * sizeof(void*));
    if (!p) return false;
    s.dropped = (void**)p, s.capDropped = cap;
    return true;
}
static const char* ClSlStart(ClSlBodyFn body, ClSlServeFn serve) {
    ClSlCore& s = g_clSlc;
    if (s.live) return "a sliced load in flight";
    if (!s.main) {
        s.main = IsThreadAFiber() ? GetCurrentFiber() : ConvertThreadToFiberEx(NULL, FIBER_FLAG_FLOAT_SWITCH);
        if (!s.main) return "ConvertThreadToFiberEx failed";
        s.tid = GetCurrentThreadId();
    } else if (GetCurrentThreadId() != s.tid || GetCurrentFiber() != s.main) return "not on the sim thread's main fiber";
    ClSlDropFree();
    if (!ClSlDropReserve()) return "no memory for the drop list";
    if (!s.fiber) {  // once per session (again only after a fault or a cancel dropped the last one)
        s.fiber = CreateFiberEx(64 * 1024, 1024 * 1024, FIBER_FLAG_FLOAT_SWITCH, ClSlFiberProc, NULL);
        if (!s.fiber) return "CreateFiberEx failed";
        s.fiberSp = s.fiberTop = 0;
    } else InterlockedIncrement(&ts3native_counters.spFiberReuse);
    s.mainTop = ClStackBase();
    s.body = body, s.serve = serve, s.req = CL_SL_NONE, s.done = s.faulted = false, s.inSlice = false;
    s.slices = s.maxUs = s.busyUs = 0;
    s.drained = false;
    s.live = true;
    return NULL;
}
// main side: one slice; true when the fiber is done (or faulted). A fault while serving propagates to the caller (it aborts).
static bool ClSlRun(DWORD budgetUs) {
    ClSlCore& s = g_clSlc;
    if (!s.live || s.inSlice || GetCurrentFiber() != s.main) return s.done;
    if (s.holdAtDrain && s.drained && budgetUs) return s.done;  // held until a quit cancel or a flush (budget 0)
    s.inSlice = true, s.stressed = false;
    const LONGLONG t0 = ClQpc();
    bool did = false;
    for (;;) {
        if (s.req) {
            const int kind = s.req;
            if (ClSlCutBefore(kind, did, budgetUs)) break;
            s.req = CL_SL_NONE;
            s.ret = s.serve(kind, s.a);
            did = true;
            if (kind == CL_SL_END) {
                s.drained = true;
                if (s.holdAtDrain && budgetUs) break;
            }
            if (ClSlCutAfter(kind, ClUs(ClQpc() - t0), budgetUs)) break;  // the fiber waits for s.ret until the next slice
        }
        s.onFiber = 1;
        ClSlSwitch(s.fiber, &s.mainSp);
        s.onFiber = 0;
        if (s.done) break;
    }
    const DWORD us = ClUs(ClQpc() - t0);
    s.slices++, s.busyUs += us;
    if (us > s.maxUs) s.maxUs = us;
    s.inSlice = false;
    return s.done;
}
// the body is over: the fiber stays for the next one. abandon (a fault on the fiber or in a served call, a quit cancel): EA's
// frame on it is dropped without unwinding (logged by the caller); the fiber is never switched to again and waits in
// s.dropped for ClSlDropFree (a range pushed from it may still be on Boehm's mark stack until the collection ends)
static void ClSlEnd(bool abandon) {
    ClSlCore& s = g_clSlc;
    s.live = false;
    if (abandon && s.fiber) {
        s.dropped[s.nDropped++] = s.fiber;  // room reserved by ClSlStart (ClSlDropReserve) before the body began
        s.fiber = NULL, s.fiberSp = s.fiberTop = 0;
        MemoryBarrier();  // the clears above visible to a foreign collector's ClSlGcPush before ClSlDropFree reads the mark state
    }
    s.body = NULL, s.serve = NULL, s.req = CL_SL_NONE, s.inSlice = false, s.onFiber = 0;
}
// lot+0xD0 between slices: left completely, its recursion count on this thread kept and entered again at the next slice
static LONG ClSlCsLeaveAll(CRITICAL_SECTION* cs) {
    if ((DWORD)(uintptr_t)cs->OwningThread != GetCurrentThreadId()) return 0;
    const LONG n = cs->RecursionCount;
    for (LONG i = 0; i < n; i++) LeaveCriticalSection(cs);
    return n;
}
static void ClSlCsEnterN(CRITICAL_SECTION* cs, LONG n) {
    for (LONG i = 0; i < n; i++) EnterCriticalSection(cs);
}
// the lot's private vtable copy (from the drain's return until the fiber ends): every slot EA's, +0x30 a proxy that passes
// straight through off our fiber. Lot vtable 0x01065268 has 30 slots (slot 30 is string data) [verified, bytes 1.67].
enum { CL_SL_VT_SLOTS = 30 };
static DWORD g_clSlVt[1 + CL_SL_VT_SLOTS];  // [0] = the word before EA's table (the RTTI slot)
static DWORD g_clSlVtObj, g_clSlVtEa, g_clSlVt30Ea;
static DWORD __fastcall ClSlLot30(DWORD self, DWORD, DWORD a) {  // lot vtable +0x30 0xACDFC0: thiscall, 1 stack arg, ret 4 [verified capstone]
    if (ClSlOnFiber()) {
        const DWORD v[2] = {self, a};
        return ClSlCall(CL_SL_LOT30, v, 2);
    }
    return ((DWORD(__fastcall*)(DWORD, DWORD, DWORD))(uintptr_t)g_clSlVt30Ea)(self, 0, a);  // kept after removal: a stale copy still works
}
static bool ClSlVtInstall(DWORD obj, int slots) {
    const DWORD vt = *(const DWORD*)(uintptr_t)obj;
    if (g_clSlVtObj || slots > CL_SL_VT_SLOTS || slots <= 0x30 / 4 || !Readable((const void*)(uintptr_t)(vt - 4), (size_t)(slots + 1) * 4)) return false;
    memcpy(g_clSlVt, (const void*)(uintptr_t)(vt - 4), (size_t)(slots + 1) * 4);
    g_clSlVt30Ea = g_clSlVt[1 + 0x30 / 4], g_clSlVt[1 + 0x30 / 4] = (DWORD)(uintptr_t)ClSlLot30;
    g_clSlVtObj = obj, g_clSlVtEa = vt;
    *(volatile DWORD*)(uintptr_t)obj = (DWORD)(uintptr_t)&g_clSlVt[1];
    return true;
}
static void ClSlVtRemove() {
    if (g_clSlVtObj && *(volatile DWORD*)(uintptr_t)g_clSlVtObj == (DWORD)(uintptr_t)&g_clSlVt[1]) *(volatile DWORD*)(uintptr_t)g_clSlVtObj = g_clSlVtEa;
    g_clSlVtObj = 0;
}
static bool ClIsLotVt(DWORD vt) { return vt == CL_LOT_VT || (g_clSlVtObj && vt == (DWORD)(uintptr_t)&g_clSlVt[1]); }
// the two patched E8 sites of the create loop / tail (pass through off our fiber)
static const DWORD CL_PROGRESS_FN = TS3A(0x00C5FB60), CL_PROGRESS_SITE = TS3A(0x00C7112C), CL_DESTROY_FN = TS3A(0x00939420), CL_DESTROY_SITE = TS3A(0x00C7122A);
static void __cdecl ClSlProgress() {  // 0xC5FB60: cdecl, no args, calls the global callback [0x11ECBC8] [verified capstone]
    if (ClSlOnFiber()) {
        ClSlCall(CL_SL_PROGRESS, NULL, 0);
        return;
    }
    ((void(__cdecl*)())(uintptr_t)CL_PROGRESS_FN)();
}
static DWORD __fastcall ClSlDestroy(DWORD self, DWORD, DWORD lo, DWORD hi) {  // 0x939420: thiscall, 2 stack args, ret 8 [verified capstone]
    if (g_clTwinN) ClTwinTail(lo | (ClU64)hi << 32);  // docs/370 §219.8 (Verbose only)
    if (ClSlOnFiber()) {
        const DWORD v[3] = {self, lo, hi};
        return ClSlCall(CL_SL_DESTROY, v, 3);
    }
    return ((DWORD(__fastcall*)(DWORD, DWORD, DWORD, DWORD))(uintptr_t)CL_DESTROY_FN)(self, 0, lo, hi);
}
static const CallSite kClSlSites[] = {{CL_PROGRESS_SITE, CL_PROGRESS_FN, (void*)ClSlProgress}, {CL_DESTROY_SITE, CL_DESTROY_FN, (void*)ClSlDestroy}};
// the layer-load state of one page-in (sync: on the caller's stack; sliced: g_clSlL, it outlives the slices)
struct ClLayerState {
    DWORD lot, pkg;
    ClU64 id;
    int keepGate, rsMode;
    DWORD r, script, swapped, loadUs;
    u8 flag, ctxOk;
    bool locked, table;
    int err;
    LONGLONG t0, tLoad;
    unsigned __int64 ea0, ea1;
    bool def;  // a save-load deferred row: script context in save-load mode, rows bound in ClLayerPost (docs/370 §10.1)
    int before;  // objects on the lot before the slot
    DWORD last;  // the last of them
    DWORD n0;  // rows in its script context row vector before the slot (a count: the push at 0x94FCE0 may reallocate, docs/370 §10.2)
};
static bool ClSlFlush(const char* why);  // clouded-sliced-ops.inl: finish the sliced page-in in flight now; false when none (or refused)
static bool ClSlCancel(const char* why);  // clouded-sliced-ops.inl: drop the sliced page-in in flight (world quit, docs/384 §16)
static void ClSlQuitReset();  // clouded-sliced-ops.inl: world quit drops an unread rc
