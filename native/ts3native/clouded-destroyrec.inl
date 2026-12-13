// docs/384 §4.1 r2k [Clouded] DestroyRecord (default 0; needs Born=1): a ring of script-object destroy requests, so the sliced
// re-cloud drop's absorb (ts3fixes RcSliceAbsorb) reads "what died since my last step, mine or the game's" instead of asking
// the engine once per live outside object (~12.6k on SV, ~16 ms a step). Included by clouded.cpp (Steam 1.67 part).
//
// Site [verified capstone, Steam 1.67]: host interface vtable 0x0108B690 slot +0x10C (0x0108B79C) = 0x00D745A0,
// thiscall(iface; idLo, idHi), returns al. Its one caller by that slot is host destroy 0x00D70B80 (IC_Simulator_DestroyObjectImpl
// 0x0076D120 -> host slot +0xC, after ObjectService_DestroyById for the world object); no E8/E9 call and no absolute reference to
// 0x00D745A0 in .text. It puts the id on the pending-destroy list (iface +0xBFC = host +0xC04) when the id has a handle (map iface
// +0x1658 or +0x1678), or marks a pending-add entry (+0xBDC, byte +0x2D), and returns 1 then; 0 = nothing to destroy. The handle
// maps that Simulator_GetTaskImpl 0x0076CA60 -> 0x00D74240 reads (HasBeenDestroyed = GetProxy == null) are erased later, by the
// ScriptTick drain of that list (docs/51 V-631-10), so a record is written at the request, before the object reads as dead.
// Prologue: sub esp,8; push ebx; push ebp; push esi (6 bytes, no relative operand).
//
// Ring: CL_DR_CAP records {seq, idLo, idHi, flags}; flags bit 0 = ours (the sim thread inside ts3fixes' drop window, op 2).
// A record is written only when the game's call returned 1. Readers check the slot's seq (overwritten = gone, the caller
// falls back to the full walk). Writers: any thread (InterlockedIncrement); the window and the reader are the sim thread.

static const DWORD CL_DR_SITE = TS3A(0x00D745A0);
static const u8 kClDrPro[6] = {0x83, 0xEC, 0x08, 0x53, 0x55, 0x56};
enum { CL_DR_CAP = 4096 };  // power of two; ~16 destroys a tick in play, the reader drains every step
struct ClDrRec { volatile LONG seq; DWORD lo, hi, flags; };
static ClDrRec g_clDr[CL_DR_CAP];
static volatile LONG g_clDrHead;  // records written so far (next seq)
static bool g_clDrOn;
static LONG g_clDrOurs;  // window depth (op 2), sim thread
static DWORD g_clDrTid;  // the thread that opened the window
typedef u8(__fastcall* ClDrFn)(void* iface, void* edx, DWORD lo, DWORD hi);
static ClDrFn g_clDrOrig;

static void ClDrPut(DWORD lo, DWORD hi, DWORD flags) {
    const LONG seq = InterlockedIncrement(&g_clDrHead) - 1;
    ClDrRec& r = g_clDr[seq & (CL_DR_CAP - 1)];
    r.seq = -1;
    MemoryBarrier();
    r.lo = lo, r.hi = hi, r.flags = flags;
    MemoryBarrier();
    r.seq = seq;
}
// the record seq: 1 = ours, 0 = the game's, -1 = not written yet or overwritten; id out (0 when -1)
static int ClDrGet(LONG seq, unsigned __int64* id) {
    *id = 0;
    if (seq < 0 || seq >= g_clDrHead) return -1;
    const ClDrRec& r = g_clDr[seq & (CL_DR_CAP - 1)];
    if (r.seq != seq) return -1;
    MemoryBarrier();
    const unsigned __int64 v = ((unsigned __int64)r.hi << 32) | r.lo;
    const int f = (int)(r.flags & 1);
    MemoryBarrier();
    if (r.seq != seq) return -1;
    *id = v;
    return f;
}
static volatile LONG g_clDrOursN;  // ours records this world (the quit summary)
// gated by clouding: no clouded world open (Born off, refused, between worlds) = the game's call only, no ring write
static u8 __fastcall ClDrHook(void* iface, void* edx, DWORD lo, DWORD hi) {
    const u8 r = g_clDrOrig(iface, edx, lo, hi);
    if (!g_clLive || !g_clDrWorld) return r;
    if (r && g_clDrOurs > 0 && GetCurrentThreadId() == g_clDrTid) InterlockedIncrement(&g_clDrOursN);
    if (r) ClDrPut(lo, hi, g_clDrOurs > 0 && GetCurrentThreadId() == g_clDrTid ? 1 : 0);
    return r;
}
// op 0: next seq (-1 = off); 1: flags of record arg (ClDrGet); 2: window open (arg 1) / close (arg 0), returns the depth;
// 3: capacity
static int ClDrOpImpl(int op, int arg) {
    if (!g_clDrOn) return -1;
    unsigned __int64 id;
    switch (op) {
    case 0: return (int)g_clDrHead;
    case 1: return ClDrGet(arg, &id);
    case 2:
        if (arg) g_clDrTid = GetCurrentThreadId(), ++g_clDrOurs;
        else if (g_clDrOurs > 0) --g_clDrOurs;
        return (int)g_clDrOurs;
    case 3: return CL_DR_CAP;
    }
    return -1;
}
static int __cdecl ClIcDestroyRec(int op, int arg) { return ClDrOpImpl(op, arg); }
static ClU64 __cdecl ClIcDestroyRecId(int seq) {
    unsigned __int64 id;
    return g_clDrOn && ClDrGet(seq, &id) >= 0 ? id : 0;
}
// one line per world at quit (light: the ring head and ours count), then the world gate closes
static void ClDrQuit() {
    if (g_clDrOn && g_clDrWorld) Log("clouded: destroy-ring world end records=%ld ours=%ld cap=%d", (long)g_clDrHead, (long)g_clDrOursN, (int)CL_DR_CAP);
    g_clDrWorld = false, g_clDrOurs = 0, g_clDrOursN = 0;
}
static void ClDrApply() {
    g_clDrOrig = (ClDrFn)InstallDetour("host destroy enqueue 0xD745A0 (clouded destroy record)", CL_DR_SITE, kClDrPro, sizeof(kClDrPro), (void*)ClDrHook, &g_clDrOrig);
    g_clDrOn = g_clDrOrig != NULL;
    if (g_clDrOn) Log("OK   clouded: destroy record DestroyRecord=1 (0xD745A0 detoured, ring %d, ours = sim thread inside the drop window)", (int)CL_DR_CAP);
}
