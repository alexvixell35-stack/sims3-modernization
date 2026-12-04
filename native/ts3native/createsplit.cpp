// [CreateSplit] (ME-7 of docs/340, docs/332 ME-7 row; docs/325 §3 "needs a native split of the create"): measurement only,
// default off. Splits the instprobe `native` row (docs/325: the Sim's CreateObjectWithOverrides minus Sim.OnCreation and
// Sim.OnStartup) into parts, so FS-12 prebuild and FS-18 build spacing know which part to warm or spread across frames.
// ts3fixes instprobe opens one window per timed create (UserDiag op 60) and names its two managed parts; the native parts
// are call-site timers on the script create path (docs/50 row A, docs/344 §2.2) [verified disassembly, Steam 1.67, 2026-12-04]:
//   0xD7BADB  call 0x937F60 ObjectFactory_CreateFromKey (script-create host, OBJK keys 0x2DC343F), thiscall, 4 args, `ret 0x10`
//   0xD7BB0A  call 0xC6F170 (same host, every other key type: the catalog path), thiscall, 2 args, `ret 8`
//   0x93A21C  call 0x9361D0 Object_Allocate (in ObjectService_CreateObject 0x93A1E0), cdecl, 4 args (caller `add esp, 0x18`)
//   0x93A23F  call 0x9358E0 Object_InitComponents (in 0x93A1E0), thiscall, 1 arg, `ret 4`, al read by the caller
//   0x94F58B  call 0x94F1C0 ScriptComponent_CreateScriptObject (event-0 handler 0x94F570, runs inside the component pass),
//             thiscall, 1 arg, `ret 4`, eax unused
// Parts, exclusive time (a part's time leaves out every part that runs inside it, so no two overlap):
//   host      Simulator.CreateObject (ts3fixes names it) minus the parts below: IC thunk 0x76D0E0, the host's conversion of
//             the override Hashtable (outfit / CAS overrides) into native values, the script handle lookup after the create
//   resolve   the host's create call minus the parts below: key / catalog / spec resolve, object resource reads
//             (ObjectResource_Load 0x93B9A0, ResolveSpec 0x93BD50), ReserveId, component mask, AddObject
//   alloc     Object_Allocate: the engine object block and every component constructor in place
//   compinit  Object_InitComponents minus ctor: each component's init (model, rig, footprint, slots), event-0 handlers
//   ctor      ScriptComponent_CreateScriptObject: managed proxy, ScriptProxy.CreateLogic (class lookup + constructor)
//   place     GlobalFunctions.GetInitializedScriptObject (ts3fixes names it): proxy lookup + SetPosition
//   other     the row minus all of the above: CreateObjectWithOverrides' own managed code (init data, product key, failure
//             check) and the probe's channel calls; signed, < 0 = the parts add up to more than the managed row ("over")
//   excl      Sim.OnCreation / Sim.OnStartup inside the window (ts3fixes names them): the row already leaves them out
// CsSplit makes the parts sum to the row exactly; the selftest asserts it. Sim thread only: a window belongs to the thread
// that opened it, every other thread passes straight through. Every hook calls EA with the same registers and arguments.
// shortcut: compinit is one part (model vs rig vs footprint are per-component vtable calls at 0x935944, not rel32 sites);
// a per-component split needs a vtable-slot timer, next step if compinit dominates.

enum { CS_OTHER, CS_HOST, CS_RESOLVE, CS_ALLOC, CS_COMPINIT, CS_CTOR, CS_PLACE, CS_EXCL, CS_N, CS_DEPTH = 16, CS_LINES = 4000 };
static const char* const kCsName[CS_N] = {"other", "host", "resolve", "alloc", "compinit", "ctor", "place", "excl"};
struct CsWin {
    LONGLONG tk[CS_N], at;   // ticks per part (exclusive), last switch
    int top, depth, lost, unbal, nest, stack[CS_DEPTH];
    DWORD tid, id;
    bool open;
};
static CsWin g_cs;
static bool g_csOn;  // [CreateSplit] Enabled=1 and all five sites hooked
static LONG g_csWins, g_csOver, g_csBad, g_csNested, g_csLines;
static LONGLONG g_csSumUs[CS_N], g_csRowUs;
static LONGLONG CsQpc() { LARGE_INTEGER t; QueryPerformanceCounter(&t); return t.QuadPart; }
static LONGLONG (*g_csNow)() = CsQpc;  // selftest swaps it

// the time since the last switch goes to the part on top
static void CsTick(CsWin& w) { const LONGLONG now = g_csNow(); w.tk[w.top] += now - w.at, w.at = now; }
static void CsPush(CsWin& w, int p) {
    CsTick(w);
    if (w.depth == CS_DEPTH) { w.lost++; return; }  // deeper parts stay with their parent
    w.stack[w.depth++] = w.top, w.top = p;
}
static void CsPop(CsWin& w) {
    CsTick(w);
    if (w.lost) w.lost--;
    else if (w.depth) w.top = w.stack[--w.depth];
    else w.unbal++;
}

// Ticks per part -> us; other = row - every part but other and excl, so other .. place sum to the row exactly.
// Returns true when the native parts fit inside the row (other >= 0).
static bool CsSplit(const LONGLONG tk[CS_N], LONGLONG freq, LONG rowUs, LONG us[CS_N]) {
    LONGLONG sum = 0;
    for (int p = CS_HOST; p < CS_N; p++) us[p] = (LONG)(tk[p] * 1000000 / freq);
    for (int p = CS_HOST; p < CS_EXCL; p++) sum += us[p];
    us[CS_OTHER] = (LONG)(rowUs - sum);
    return us[CS_OTHER] >= 0;
}

static u8 CsBegin(DWORD id) {
    if (g_cs.open) { g_csNested++, g_cs.nest++; return 0; }  // a create inside a timed create stays in the outer window
    memset(&g_cs, 0, sizeof g_cs);
    g_cs.id = id, g_cs.tid = GetCurrentThreadId(), g_cs.at = g_csNow(), g_cs.open = true;
    return 1;
}
static u8 CsEnd(DWORD rowUs) {
    if (!g_cs.open || g_cs.tid != GetCurrentThreadId()) return 0;
    if (g_cs.nest) { g_cs.nest--; return 0; }
    CsTick(g_cs);
    g_cs.open = false;
    const LONG row = (LONG)(rowUs > 0x7FFFFFFF ? 0x7FFFFFFF : rowUs);
    LONG us[CS_N];
    const bool fit = CsSplit(g_cs.tk, g_qpf.QuadPart, row, us), bal = !g_cs.depth && !g_cs.lost && !g_cs.unbal;
    LONGLONG sum = 0;
    for (int p = CS_OTHER; p < CS_EXCL; p++) sum += us[p], g_csSumUs[p] += us[p];
    g_csSumUs[CS_EXCL] += us[CS_EXCL], g_csRowUs += row, g_csWins++;
    if (!fit) g_csOver++;
    if (!bal) g_csBad++;
    if (g_csLines < CS_LINES) {
        g_csLines++;
        Log("createsplit #%lu native %.2f ms = host %.2f resolve %.2f alloc %.2f compinit %.2f ctor %.2f place %.2f other %.2f "
            "(excl %.2f, other by native clock %.2f) sum %.2f %s",
            g_cs.id, row / 1000.0, us[CS_HOST] / 1000.0, us[CS_RESOLVE] / 1000.0, us[CS_ALLOC] / 1000.0, us[CS_COMPINIT] / 1000.0,
            us[CS_CTOR] / 1000.0, us[CS_PLACE] / 1000.0, us[CS_OTHER] / 1000.0, us[CS_EXCL] / 1000.0,
            g_cs.tk[CS_OTHER] * 1000.0 / g_qpf.QuadPart, sum / 1000.0, sum != row ? "SUMFAIL" : !bal ? "unbalanced" : fit ? "ok" : "over");
    }
    return fit && bal && sum == row;
}
static void CsSummary() {
    const double n = g_csWins ? (double)g_csWins : 1.0;
    Log("createsplit: summary windows %ld over %ld unbalanced %ld nested %ld lines dropped %ld; mean ms native %.2f = host %.2f "
        "resolve %.2f alloc %.2f compinit %.2f ctor %.2f place %.2f other %.2f (excl %.2f)",
        g_csWins, g_csOver, g_csBad, g_csNested, g_csWins > CS_LINES ? g_csWins - CS_LINES : 0, g_csRowUs / n / 1000.0,
        g_csSumUs[CS_HOST] / n / 1000.0, g_csSumUs[CS_RESOLVE] / n / 1000.0, g_csSumUs[CS_ALLOC] / n / 1000.0,
        g_csSumUs[CS_COMPINIT] / n / 1000.0, g_csSumUs[CS_CTOR] / n / 1000.0, g_csSumUs[CS_PLACE] / n / 1000.0,
        g_csSumUs[CS_OTHER] / n / 1000.0, g_csSumUs[CS_EXCL] / n / 1000.0);
}
// UserDiag op 60 (ts3fixes InstProbe.cs): hi 0 on?, 1 open window lo (id), 2 close with the managed native row lo (us; answer:
// fits, balanced, sums), 3 / 4 push / pop managed part lo (host, place, excl), 5 summary line
static u8 CsOp(DWORD lo, DWORD hi) {
    if (!g_csOn) return 0;
    switch (hi & 0xFFFF) {
        case 0: return 1;
        case 1: return CsBegin(lo);
        case 2: return CsEnd(lo);
        case 3: case 4:
            if (!g_cs.open || g_cs.tid != GetCurrentThreadId() || (lo != CS_HOST && lo != CS_PLACE && lo != CS_EXCL)) return 0;
            if ((hi & 0xFFFF) == 3) CsPush(g_cs, (int)lo); else CsPop(g_cs);
            return 1;
        case 5: CsSummary(); return 1;
        default: return 0;
    }
}

typedef DWORD(__fastcall* CsFn4)(void* self, void* edx, DWORD a, DWORD b, DWORD c, DWORD d);
typedef DWORD(__fastcall* CsFn2)(void* self, void* edx, DWORD a, DWORD b);
typedef DWORD(__fastcall* CsFn1)(void* self, void* edx, DWORD a);
typedef DWORD(__cdecl* CsAllocFn)(DWORD idLo, DWORD idHi, DWORD mask, DWORD a);
static CsFn4 g_csFactory = (CsFn4)(uintptr_t)TS3A(0x00937F60);
static CsFn2 g_csCatalog = (CsFn2)(uintptr_t)TS3A(0x00C6F170);
static CsAllocFn g_csAlloc = (CsAllocFn)(uintptr_t)TS3A(0x009361D0);
static CsFn1 g_csInit = (CsFn1)(uintptr_t)TS3A(0x009358E0), g_csScript = (CsFn1)(uintptr_t)TS3A(0x0094F1C0);
static bool CsMine() { return g_cs.open && g_cs.tid == GetCurrentThreadId(); }
static DWORD __fastcall CsFactoryHook(void* self, void* edx, DWORD a, DWORD b, DWORD c, DWORD d) {
    if (!CsMine()) return g_csFactory(self, edx, a, b, c, d);
    DWORD r = 0;
    CsPush(g_cs, CS_RESOLVE);
    __try { r = g_csFactory(self, edx, a, b, c, d); } __finally { CsPop(g_cs); }
    return r;
}
static DWORD __fastcall CsCatalogHook(void* self, void* edx, DWORD a, DWORD b) {
    if (!CsMine()) return g_csCatalog(self, edx, a, b);
    DWORD r = 0;
    CsPush(g_cs, CS_RESOLVE);
    __try { r = g_csCatalog(self, edx, a, b); } __finally { CsPop(g_cs); }
    return r;
}
static DWORD __cdecl CsAllocHook(DWORD idLo, DWORD idHi, DWORD mask, DWORD a) {
    if (!CsMine()) return g_csAlloc(idLo, idHi, mask, a);
    DWORD r = 0;
    CsPush(g_cs, CS_ALLOC);
    __try { r = g_csAlloc(idLo, idHi, mask, a); } __finally { CsPop(g_cs); }
    return r;
}
static DWORD __fastcall CsInitHook(void* self, void* edx, DWORD a) {
    if (!CsMine()) return g_csInit(self, edx, a);
    DWORD r = 0;
    CsPush(g_cs, CS_COMPINIT);
    __try { r = g_csInit(self, edx, a); } __finally { CsPop(g_cs); }
    return r;
}
static DWORD __fastcall CsScriptHook(void* self, void* edx, DWORD a) {
    if (!CsMine()) return g_csScript(self, edx, a);
    DWORD r = 0;
    CsPush(g_cs, CS_CTOR);
    __try { r = g_csScript(self, edx, a); } __finally { CsPop(g_cs); }
    return r;
}

// [CreateSplit] Enabled=1 (default 0): all five sites or none
static void ApplyCreateSplit(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"CreateSplit", L"Enabled", 0, ini)) return;
    if (!g_qpf.QuadPart) QueryPerformanceFrequency(&g_qpf);
    const CallSite sites[] = {{TS3A(0x00D7BADB), TS3A(0x00937F60), (void*)CsFactoryHook}, {TS3A(0x00D7BB0A), TS3A(0x00C6F170), (void*)CsCatalogHook},
                              {TS3A(0x0093A21C), TS3A(0x009361D0), (void*)CsAllocHook}, {TS3A(0x0093A23F), TS3A(0x009358E0), (void*)CsInitHook},
                              {TS3A(0x0094F58B), TS3A(0x0094F1C0), (void*)CsScriptHook}};
    g_csOn = PatchCalls("create split (ME-7): script create resolve, Object_Allocate, Object_InitComponents, script object create", sites, 5);
    if (g_csOn) Log("OK   create split (ME-7): [CreateSplit] Enabled=1, ts3fixes instprobe windows split the native row (createsplit # lines; needs [InstProbe] or instprobe)");
}
