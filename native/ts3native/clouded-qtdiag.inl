// docs/67 §49 [Clouded] QtDiag=1 (default 0): log-only detector for the France 1212 hang (~167 s sim-thread stall in the
// recursive leaf insert, EA 0x666516 / 0x6667FF = Steam 0x6653A0 +0x86 / +0x36F, right after a born page-in of 1829
// objects). Enter-only taps on ApplyInsert 0x665C50 (site 0) and the leaf insert 0x6653A0 (site 1), sim thread of the page-in
// only: when [SteerRO] holds the sites, its W1 stub calls g_qtTap (ApplyInsert only: its T4 stub skips the counting path while
// unarmed); otherwise QtDiag installs its own pass-through stubs. Per window (load: prep .. ClDone; post: ClDone .. next
// page-in = managed PostLoad inserts): calls, stack span (deepest - shallowest return-address slot: recursion depth in bytes),
// same footprint again in a row. A watcher thread samples the sim thread once a second (suspend, eip/esp, resume; nothing else
// while it is held) and names a stall while it runs: eip inside ApplyInsert / the leaf insert in 5+ samples in a row.
static struct {
    volatile ClU64 lot;
    volatile DWORD tid;
    const char* volatile phase;
    volatile LONGLONG t0;
    volatile DWORD ins, leaf, sameFp, maxSameFp, slotLo, slotHi, lastFp, la, lb, lc, stalls;
} g_clQt;
static void ClQtTap(int site, DWORD* slot) {  // slot: the return address; [1..] the stack arguments
    if (!g_clQt.lot || GetCurrentThreadId() != g_clQt.tid) return;
    const DWORD s = (DWORD)(uintptr_t)slot;
    if (s < g_clQt.slotLo) g_clQt.slotLo = s;
    if (s > g_clQt.slotHi) g_clQt.slotHi = s;
    if (site == 1) {
        g_clQt.leaf++, g_clQt.la = slot[1], g_clQt.lb = slot[2], g_clQt.lc = slot[3];
        return;
    }
    g_clQt.ins++;
    g_clQt.sameFp = slot[1] == g_clQt.lastFp ? g_clQt.sameFp + 1 : 1, g_clQt.lastFp = slot[1];
    if (g_clQt.sameFp > g_clQt.maxSameFp) g_clQt.maxSameFp = g_clQt.sameFp;
}
static void ClQtLine(const char* what) {
    if (!g_clQt.lot || !(g_clQt.ins | g_clQt.leaf)) return;
    Log("clouded: qt-diag %s lot=0x%016I64X phase=%s ms=%lu ins=%lu leaf=%lu stack-span=%lu same-fp-max=%lu", what, (ClU64)g_clQt.lot, g_clQt.phase,
        ClUs(ClQpc() - g_clQt.t0) / 1000, g_clQt.ins, g_clQt.leaf, g_clQt.slotHi > g_clQt.slotLo ? g_clQt.slotHi - g_clQt.slotLo : 0, g_clQt.maxSameFp);
}
static void ClQtReset(ClU64 lot, const char* phase) {
    g_clQt.lot = 0;  // the taps stand aside while the counters reset
    g_clQt.ins = g_clQt.leaf = g_clQt.sameFp = g_clQt.maxSameFp = g_clQt.lastFp = g_clQt.stalls = 0;
    g_clQt.slotLo = 0xFFFFFFFF, g_clQt.slotHi = 0;
    g_clQt.phase = phase, g_clQt.t0 = ClQpc(), g_clQt.tid = GetCurrentThreadId(), g_clQt.lot = lot;
}
static bool g_clQtOn;
static void ClQtBegin(ClU64 id) {  // page-in start: the previous lot's post window first
    if (!g_clQtOn) return;
    ClQtLine("end");
    ClQtReset(id, "load");
}
static void ClQtDone(ClU64 id) {  // ClDone: the load window's line, then the post window on the same lot
    if (!g_clQtOn || g_clQt.lot != id) return;
    ClQtLine("end");
    ClQtReset(id, "post");
}
static bool ClQtIn(DWORD eip, DWORD fn, DWORD len) { return fn && eip - fn < len; }
static DWORD WINAPI ClQtWatch(void*) {  // racy reads: log only
    HANDLE h = NULL;
    DWORD hTid = 0, inRow = 0, espLo = 0xFFFFFFFF, last = 0;
    for (;;) {
        Sleep(1000);
        const DWORD tid = g_clQt.lot ? g_clQt.tid : 0, n = g_clQt.ins + g_clQt.leaf, per = n - last;
        last = n;
        if (!tid) { inRow = 0; continue; }
        if (tid != hTid) {
            if (h) CloseHandle(h);
            h = OpenThread(THREAD_SUSPEND_RESUME | THREAD_GET_CONTEXT, FALSE, tid), hTid = tid, inRow = 0;
        }
        if (!h) continue;
        CONTEXT c = {};
        c.ContextFlags = CONTEXT_CONTROL;
        if (SuspendThread(h) == (DWORD)-1) continue;
        const BOOL got = GetThreadContext(h, &c);  // nothing else while the sim thread is held (it may own the heap lock)
        ResumeThread(h);
        const bool leaf = got && ClQtIn(c.Eip, TS3A(0x006653A0), 0x43E), apply = got && ClQtIn(c.Eip, TS3A(0x00665C50), 0x3B3);
        if (!leaf && !apply) { inRow = 0, espLo = 0xFFFFFFFF; continue; }
        if (c.Esp < espLo) espLo = c.Esp;
        if (++inRow < (5u << g_clQt.stalls) || g_clQt.stalls >= 6) continue;  // 5, 10, 20 ... 160 s in the insert
        g_clQt.stalls++;
        Log("clouded: qt-diag STALL lot=0x%016I64X phase=%s in=%s s=%lu eip=0x%08lX esp=0x%08lX esp-min=0x%08lX stack-span=%lu per-s=%lu ins=%lu leaf=%lu same-fp=%lu fp=0x%08lX fp-vt=0x%08lX last-leaf-args=%08lX %08lX %08lX",
            (ClU64)g_clQt.lot, g_clQt.phase, leaf ? "leaf" : "apply", inRow, c.Eip, c.Esp, espLo, g_clQt.slotHi > espLo ? g_clQt.slotHi - espLo : 0, per, g_clQt.ins,
            g_clQt.leaf, g_clQt.sameFp, g_clQt.lastFp, Readable((const void*)(uintptr_t)g_clQt.lastFp, 4) ? *(DWORD*)(uintptr_t)g_clQt.lastFp : 0, g_clQt.la, g_clQt.lb, g_clQt.lc);
    }
}
// own stubs when [SteerRO] does not hold the sites
static void* g_clQtTramp[2];
static void __cdecl ClQtEnter(int site, DWORD* slot) { ClQtTap(site, slot); }
#define CL_QT_STUB(i) static __declspec(naked) void ClQtStub##i() { __asm pushad __asm pushfd __asm lea eax, [esp + 36] \
    __asm push eax __asm push i __asm call ClQtEnter __asm add esp, 8 __asm popfd __asm popad __asm jmp dword ptr [g_clQtTramp + i * 4] }
CL_QT_STUB(0) CL_QT_STUB(1)
static bool g_clQtWant;
// after every other install ([SteerRO] / [RouteSnap] / [LoadProf] own these sites first; QtDiag never takes one from them)
static void ClQtApplyLate() {
    if (!g_clQtWant) return;
    const char* how;
    if (g_qtSteerHeld) g_qtTap = ClQtTap, how = "[SteerRO] W1 stub (leaf counts 0; the sampler still sees the leaf)";
    else {
        static const u8 kIns[] = {0x81, 0xEC, 0x80, 0x00, 0x00, 0x00}, kLeaf[] = {0x83, 0xEC, 0x68, 0x53, 0x55};  // sub esp,n (+ push x2)
        g_clQtTramp[0] = InstallDetour("LotQuadTree_ApplyInsert (clouded QtDiag, log only)", TS3A(0x00665C50), kIns, sizeof(kIns), (void*)ClQtStub0, &g_clQtTramp[0]);
        g_clQtTramp[1] = InstallDetour("LotQuadTree leaf insert (clouded QtDiag, log only)", TS3A(0x006653A0), kLeaf, sizeof(kLeaf), (void*)ClQtStub1, &g_clQtTramp[1]);
        how = g_clQtTramp[0] && g_clQtTramp[1] ? "own stubs" : g_clQtTramp[0] ? "own ApplyInsert stub (leaf held by another section)"
            : g_clQtTramp[1] ? "own leaf stub (ApplyInsert held by another section)" : "sampler only (both sites held by other sections)";
    }
    g_clQtOn = true;  // the sampler names a stall with or without the taps
    if (g_clQtOn) CloseHandle(CreateThread(NULL, 64 * 1024, ClQtWatch, NULL, STACK_SIZE_PARAM_IS_A_RESERVATION, NULL));
    Log("OK   clouded: quadtree insert detector QtDiag=1 (ApplyInsert 0x665C50 + leaf 0x6653A0 per page-in, sim thread, log only): %s", how);
}
