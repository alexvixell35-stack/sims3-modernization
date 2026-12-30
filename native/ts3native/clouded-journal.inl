// docs/389 §4 N2 [Clouded] LotJournal (default 0; needs Born=1): a ring of object creates, so ts3fixes' per-frame world-builder
// data-object note (CbWbdNote, a world query Queries.GetObjects<WorldBuilderDataObject> every frame while a page-in waits for its
// replay) reads "what was created since my last note" and queries the world only when a create may be a data object. Included by
// clouded.cpp (Steam 1.67 part, like the destroy ring).
//
// Site, no code detour [verified capstone, Steam 1.67]: object event 4 (ObjectEvents_Fire 0x936C90(4, obj, 0)) fires right after
// each of the two inserts into the object-service map 0x939170: in ObjectService_AddObject 0x939830 (insert 0x939857, fire
// 0x939861; 5 callers 0x93A049 .. 0x93A323, every create path of 0x939FF1 / 0x93A1F2 / 0x93A2AF) and the inline copy at 0x93A8C7
// (fire 0x93A8D0). No other caller of 0x939170: an object enters the service only through these two, so every created object
// fires event 4 once. Fire walks the node list head 0x011DC2A8[4] (node {priority, fn, next}), calls fn(obj, arg) cdecl and stops
// at the first fn returning 0; our node sits at the head priority (routesnap's SnObjRegister pattern, 0x936BC0) and returns 1.
// The object id is obj+8 / +0xC (the id 0xC8A2AB copies into the world event 0x11 record for managed).
// Lot changes (world event 0x11, 0xC8A290 -> World_FireEvent 0x78F2B0) have no native listener list (one managed handler slot
// per id, 0x011D6A78 + id*36), so this ring holds creates only; destroys are the N0 destroy ring (clouded-destroyrec.inl).
//
// Ring: CL_JN_CAP records {seq, idLo, idHi}; a reader checks the slot's seq (overwritten = gone: the caller falls back to the
// full query). Writers: any thread (InterlockedIncrement), only while clouding is live and a clouded world is open.

static const DWORD CL_JN_REG = TS3A(0x00936BC0);    // ObjectEvents_Register(id, fn, priority), al = registered
static const DWORD CL_JN_HEADS = TS3A(0x011DC2A8);  // 42 list heads
enum { CL_JN_CAP = 4096, CL_JN_EV = 4 };            // power of two; the reader drains every frame (a frame of a page-in makes < 4096)
struct ClJnRec { volatile LONG seq; DWORD lo, hi; };
static ClJnRec g_clJn[CL_JN_CAP];
static volatile LONG g_clJnHead;  // records written so far (next seq)
static bool g_clJnOn;
static LONG g_clJnArms, g_clJnArmFails;
typedef char(__cdecl* ClJnRegFn)(DWORD id, void* fn, LONG priority);

static void ClJnPut(DWORD lo, DWORD hi) {
    const LONG seq = InterlockedIncrement(&g_clJnHead) - 1;
    ClJnRec& r = g_clJn[seq & (CL_JN_CAP - 1)];
    r.seq = -1;
    MemoryBarrier();
    r.lo = lo, r.hi = hi;
    MemoryBarrier();
    r.seq = seq;
}
// the record's id, 0 = not written yet or overwritten
static unsigned __int64 ClJnGet(LONG seq) {
    if (seq < 0 || seq >= g_clJnHead) return 0;
    const ClJnRec& r = g_clJn[seq & (CL_JN_CAP - 1)];
    if (r.seq != seq) return 0;
    MemoryBarrier();
    const unsigned __int64 v = ((unsigned __int64)r.hi << 32) | r.lo;
    MemoryBarrier();
    return r.seq == seq ? v : 0;
}
// object event 4 node: gated by clouding (no clouded world open = nothing written); always 1 (the walk goes on)
static char __cdecl ClJnCreate(void* obj, void*) {
    if (!g_clLive || !g_clDrWorld || !obj) return 1;
    const DWORD* o = (const DWORD*)obj;
    ClJnPut(o[2], o[3]);
    return 1;
}
static bool ClJnListed(const DWORD* heads) {
    __try {
        DWORD node = heads[CL_JN_EV];
        for (int n = 0; node && n < 4096; n++) {
            if (((const DWORD*)(uintptr_t)node)[1] == (DWORD)(uintptr_t)ClJnCreate) return true;
            node = ((const DWORD*)(uintptr_t)node)[2];
        }
    } __except (EXCEPTION_EXECUTE_HANDLER) {
    }
    return false;
}
// sim thread, from ts3fixes' CbStep (no object event walk open there): the node goes in once per object service (the lists are
// freed with it, so a later world registers again). 1 = listed, 0 = the register call refused
static int ClJnArm(const DWORD* heads, ClJnRegFn reg) {
    if (ClJnListed(heads)) return 1;
    if (reg(CL_JN_EV, (void*)ClJnCreate, 0x7FFFFFFF)) return ++g_clJnArms, 1;
    return ++g_clJnArmFails, 0;
}
// op 0: next seq (-1 = off); 1: arm (1 listed, 0 refused); 2: capacity
static int ClJnOpImpl(int op, int arg) {
    (void)arg;
    if (!g_clJnOn || !g_clLive) return -1;
    switch (op) {
    case 0: return (int)g_clJnHead;
    case 1: return ClJnArm((const DWORD*)(uintptr_t)CL_JN_HEADS, (ClJnRegFn)(uintptr_t)CL_JN_REG);
    case 2: return CL_JN_CAP;
    }
    return -1;
}
static int __cdecl ClIcLotJournal(int op, int arg) { return ClJnOpImpl(op, arg); }
static ClU64 __cdecl ClIcLotJournalId(int seq) { return g_clJnOn ? ClJnGet(seq) : 0; }
// one line per world at quit (before ClDrQuit closes the world gate)
static void ClJnQuit() {
    if (g_clJnOn && g_clDrWorld) Log("clouded: lot-journal world end creates=%ld arms=%ld arm-fails=%ld cap=%d", (long)g_clJnHead, g_clJnArms, g_clJnArmFails, (int)CL_JN_CAP);
}
