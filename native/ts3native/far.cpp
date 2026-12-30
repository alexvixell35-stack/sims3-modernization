// docs/900 FX-1 far call surface, native side ([Far] Surface, code default 0; the shipped ts3native.ini sets 1 since 2026-12-16). Exports `ts3native_far`: scope and park READS for
// native callers (another module finds it with GetProcAddress(GetModuleHandleW(L"ts3native.asi"), "ts3native_far"), the
// pattern of ts3native_caps). Size first, append-only; every pointer is non-null and answers 0 ("not available": FarScope
// Unknown / not parked / not held) unless ALL of this holds:
//   - [Far] Surface=1 and the caller is on the game's sim thread (another thread always gets 0);
//   - ts3fixes pushed the asked id into the mirror (UserDiag op 56, FarSurface.cs: each managed scope answer is one row);
//   - the mirror is current: the sim tick, lhLotGen and lhWorldGen that this file stamped itself when the generation opened
//     are still the ones it reads now, and the game is live (SimLiveNow: not paused, CAS, Build/Buy, Edit Town, travel).
// The switch generation, the selected Sim and the active household are the managed half of the key: ts3fixes opens a new
// generation when one of them (or its own tick) differs, which forgets every row here. ts3fixes never pushes while paused.
// Nothing here decides a scope: a row is ts3fixes' answer, and anything stale, missing or unreadable is 0 (docs/900 Q2,
// Q17, Q19). No counters, no hook, no thread. Rows live in one table that grows with the ids asked per generation.
// The sim tick is SimClock.sSimTickCnt through the script host's pointer +0xC24 (satb.cpp row 1); it needs [MonoThread]'s
// Simulate stub for the host pointer: no host = no tick = 0.
struct Ts3nFar {
    DWORD size;                                 // sizeof(Ts3nFar) of the build that made it
    DWORD version;                              // surface version; 0 = [Far] Surface=0
    int (__cdecl* ScopeOfSim)(u64 simId);       // FarScope as int: 0 Unknown, 1 Household, 2 Selected, 3 Other
    int (__cdecl* ScopeOfLot)(u64 lotId);
    int (__cdecl* ScopeOfObject)(u64 objectId);
    u64 (__cdecl* ScopeGeneration)(void);
    int (__cdecl* IsLotParked)(u64 lotId);      // 1 / 0
    int (__cdecl* IsSimHeld)(u64 simId);        // 1 / 0
};

enum { FAR_SIM = 0, FAR_LOT = 1, FAR_OBJECT = 2, FAR_LOTPARKED = 3, FAR_SIMHELD = 4, FAR_KINDS = 5 };
struct FarKey { u64 tick, sel, hh; LONG lotGen, worldGen; DWORD swGen; };
struct FarRow { u64 id; DWORD gen; u8 kind, val; };
static FarKey g_farKey;  // g_farValid (ts3native.cpp, beside g_farOn): a generation is open; LhOp clears it on a not-live state push
static FarRow* g_farRows;
static DWORD g_farCap, g_farN, g_farGen = 1, g_farIdLo;  // a row belongs to the open generation when its gen == g_farGen (0 = never used)

static bool FarOnSim() { return *g_rtSimTidSlot && GetCurrentThreadId() == *g_rtSimTidSlot; }

static bool FarTick(u64* tick) {
    const DWORD host = g_mtHostThis;
    if (!host) return false;
    __try {
        const DWORD p = *(const DWORD*)(uintptr_t)(host + 0xC24);
        if (p < 0x10000) return false;
        *tick = *(const u64*)(uintptr_t)p;
        return true;
    } __except (EXCEPTION_EXECUTE_HANDLER) { return false; }
}

// The native half of the key as it is now; false = it cannot be read, so nothing may be answered or opened.
static bool FarNow(FarKey* now) {
    const Ts3nCounters& k = ts3native_counters;
    if (!g_farOn || !FarOnSim() || !k.lhReady || !SimLiveNow() || !FarTick(&now->tick)) return false;
    now->lotGen = k.lhLotGen, now->worldGen = k.lhWorldGen;
    return true;
}

static bool FarCurrent() {
    if (!g_farOn || !FarOnSim()) return false;  // another thread gets 0 and never touches the mirror
    FarKey now;
    if (g_farValid && FarNow(&now) && now.tick == g_farKey.tick && now.lotGen == g_farKey.lotGen && now.worldGen == g_farKey.worldGen) return true;
    g_farValid = false;  // moved or unreadable, seen on the sim thread: the generation is over, a later read cannot revive it
    return false;
}

static u64 FarMix(u64 z) {
    z += 0x9E3779B97F4A7C15ull;
    z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9ull;
    z = (z ^ (z >> 27)) * 0x94D049BB133111EBull;
    return z ^ (z >> 31);
}

// The row of (kind, id) in the open generation, or the free slot where it would go. The table is never more than half full.
static FarRow* FarSlot(u8 kind, u64 id) {
    for (DWORD i = (DWORD)(FarMix(id ^ kind) >> 32) & (g_farCap - 1);; i = (i + 1) & (g_farCap - 1)) {
        FarRow* r = &g_farRows[i];
        if (r->gen != g_farGen || (r->id == id && r->kind == kind)) return r;
    }
}

static bool FarPut(u8 kind, u64 id, u8 val) {
    if (kind >= FAR_KINDS || val > 3) return false;
    if ((g_farN + 1) * 2 > g_farCap) {
        const DWORD oldCap = g_farCap, cap = oldCap ? oldCap * 2 : 256;
        FarRow* const old = g_farRows;
        FarRow* const rows = cap > oldCap ? (FarRow*)HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, (SIZE_T)cap * sizeof(FarRow)) : NULL;
        if (!rows) return false;  // no memory: the id is not mirrored and answers 0
        g_farRows = rows, g_farCap = cap;
        for (DWORD i = 0; i < oldCap; i++)
            if (old[i].gen == g_farGen) *FarSlot(old[i].kind, old[i].id) = old[i];
        if (old) HeapFree(GetProcessHeap(), 0, old);
    }
    FarRow* r = FarSlot(kind, id);
    if (r->gen != g_farGen) g_farN++;
    r->id = id, r->gen = g_farGen, r->kind = kind, r->val = val;
    return true;
}

static int FarGet(u8 kind, u64 id) {
    if (!FarCurrent() || !g_farCap) return 0;
    const FarRow* r = FarSlot(kind, id);
    return r->gen == g_farGen ? r->val : 0;
}

static int __cdecl FarScopeOfSim(u64 id) { return FarGet(FAR_SIM, id); }
static int __cdecl FarScopeOfLot(u64 id) { return FarGet(FAR_LOT, id); }
static int __cdecl FarScopeOfObject(u64 id) { return FarGet(FAR_OBJECT, id); }
static int __cdecl FarIsLotParked(u64 id) { return FarGet(FAR_LOTPARKED, id); }
static int __cdecl FarIsSimHeld(u64 id) { return FarGet(FAR_SIMHELD, id); }
// Differs whenever a mirrored answer may differ; 0 = no current mirror.
static u64 __cdecl FarScopeGeneration(void) {
    if (!FarCurrent()) return 0;
    const FarKey& q = g_farKey;
    const u64 g = FarMix(FarMix(FarMix(FarMix(FarMix(q.tick) ^ (DWORD)q.lotGen) ^ (DWORD)q.worldGen) ^ q.swGen) ^ q.sel) ^ q.hh;
    return g ? g : 1;
}

extern "C" __declspec(dllexport) Ts3nFar ts3native_far = {sizeof(Ts3nFar), 0, FarScopeOfSim, FarScopeOfLot, FarScopeOfObject,
                                                          FarScopeGeneration, FarIsLotParked, FarIsSimHeld};

// UserDiag op 56 (ts3fixes FarSurfaceCore.Mirror; sim thread). hi & 0xFF: 1 begin a generation (lo = switch generation;
// the old rows are forgotten at once), 2 / 3 selected Sim id low / high, 4 / 5 active household id low / high, 6 open (the
// native half of the key is stamped here; 0 = it cannot be read now, nothing opens), 7 row id low, 8 row (lo = id high,
// hi >> 8 = kind | value << 4; 0 = the mirror is not current, ts3fixes begins again), 9 drop. 0 with [Far] Surface=0.
static u8 FarOp(DWORD lo, DWORD hi) {
    if (!g_farOn || !FarOnSim()) return 0;
    const DWORD arg = (hi >> 8) & 0xFF;
    switch (hi & 0xFF) {
        case 1: g_farValid = false, g_farKey.swGen = lo, g_farKey.sel = g_farKey.hh = 0; return 1;
        case 2: g_farKey.sel = lo; return 1;
        case 3: g_farKey.sel |= (u64)lo << 32; return 1;
        case 4: g_farKey.hh = lo; return 1;
        case 5: g_farKey.hh |= (u64)lo << 32; return 1;
        case 6: {
            FarKey now;
            g_farValid = false;
            if (!FarNow(&now)) return 0;
            g_farKey.tick = now.tick, g_farKey.lotGen = now.lotGen, g_farKey.worldGen = now.worldGen;
            if (!++g_farGen) {  // wrapped: no row of an old generation may look current
                if (g_farRows) memset(g_farRows, 0, (size_t)g_farCap * sizeof(FarRow));
                g_farGen = 1;
            }
            g_farN = 0, g_farValid = true;
            return 1;
        }
        case 7: g_farIdLo = lo; return 1;
        case 8: return FarCurrent() && FarPut((u8)(arg & 15), (u64)lo << 32 | g_farIdLo, (u8)(arg >> 4)) ? 1 : 0;
        case 9: g_farValid = false; return 1;
    }
    return 0;
}
