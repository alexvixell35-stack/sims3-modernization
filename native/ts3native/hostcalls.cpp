// Route job host-call wait (docs/159), counters v96. Included by ts3native.cpp after cellmemo.cpp, installed after
// [RouteJobPhases] (needs rjpReady) and after P4 / [ProbeValues] (door call chain).
//
// 1. [RouteJobPhases] HostSplit=1 (docs/159 §5, observe only): every managed call the route worker proxies to the sim thread
//    while it runs a job (Proxy -> ServeInvoke) is split into queue (post -> pick-up, per serve site), service (pick-up -> done,
//    nested plans taken out), return (done -> worker awake) and nested plans; queue time that fell inside the frame-limiter
//    window (sim pump return -> Simulate loop-back, simloop.cpp) is summed apart. The door stub below counts asks per key:
//    repeats within a job, their wait, answer changes, and the same key from another job within 1 s.
// 2. [RouteAsync] DoorMemo (docs/159 §4 H2): within one job, a door ask at 0x64F4D3 whose key (P4DoorKey, p4.cpp: lot, Sim and
//    portal owner ids, room pair low words, initialLocked low byte) was already asked returns the first answer; no proxy round
//    trip. Exact-or-fall-through: only the worker inside a job and not inside a plan nested in a managed call; a clone run, a full
//    table or any other thread asks as today. The caller's code after the call (the lot+0x8F clear for 0 / > 3) still runs with the
//    same value. Mode 2 (shadow) asks anyway and counts answer changes (dmMismatch, must stay 0). Switch dmMode (+0x408C, --ab doormemo).
// 3. [RouteSnap] DoorMemoX (docs/189 phase 3, counters v126): across jobs, an ask whose key another ask answered "unlocked" (2)
//    within DoorMemoXMs (default 250) gets that answer while the door generation is unchanged: the portal ICs (routesnap IC
//    slots 4-14, AddPortal .. SetPortalLockStatus 0x74B490), the epoch / lot world events (5, 7, 9, 0x0A, 0x0D-0x10) and the
//    event 59 delegate slot 0x11D72C4 (a mod's += re-registers it, docs/104 P1). Only answer 2 is kept: a "locked" answer has a
//    managed side effect per plan (LockedDoorsDuringPlan.Add, docs/159 §4.1) that a skipped ask in a new plan would lose.
//    Same pass-through rules as 2. Mode 2 (shadow) asks anyway and counts answer changes (dmxMismatch, must stay 0). Switch
//    dmxMode (+0x5014, --ab doormemox); a flip clears the table on the worker's next ask.
//    Mode 3 = mode 1 (acting, every 8th valid row asked anyway, a mismatch turns it off) with the managed door inputs in the
//    generation too: ts3fixes' DoorGen.cs (switch doorgen) sends UserDiag op 36 after every lock / owner-list / greeting /
//    lot portal-handler / household-membership / fire / IgnoreDoorLocks / occult / role / resort VIP or closing / gender,
//    age or pregnancy change (lo 0 = bump; DoorGen.cs header lists the hooks) and arms it at world load (lo 1). Until armed, mode 3
//    memoizes nothing (an old package or the switch off never gets a memo whose inputs are not tracked).
// The door stub sits in the chain like P4's (docs/68 rule 3): behind P4DoorStub when P4 owns the call (its jump slot
// g_p4DoorJmp now names ours), else in [ProbeValues]' jump slot, else on the call's own rel32.

static volatile LONG g_hcOn;       // HostSplit stamps
static volatile LONG g_hcPending;  // a stamped call posted and not picked up yet (read at the limiter's end)
static __declspec(thread) LONG t_hcDoor;  // worker: inside the door stub's own ask (Proxy: not an "other" call)

static LONGLONG HcNow() { LARGE_INTEGER q; QueryPerformanceCounter(&q); return q.QuadPart; }
static LONG HcUs(LONGLONG ticks) { return (LONG)(ticks * 1000000 / g_qpf.QuadPart); }

// --- limiter window ring: written and read on the sim thread only ---
struct HcSleep { LONGLONG in, out; };
static HcSleep g_hcRing[4];
static int g_hcRingI;
static DWORD g_hcRingTid;
static volatile LONG g_hcRingOn;
static void __cdecl HcLimiterIn() {  // SimPumpAdd: right before IdleSimulationCycle
    if (!g_hcRingOn) return;
    g_hcRingTid = GetCurrentThreadId();
    g_hcRing[g_hcRingI].in = HcNow();
    g_hcRing[g_hcRingI].out = 0;
}
static void __cdecl HcLimiterOut() {  // SimLoopAdd: the loop-back after the limiter
    if (!g_hcRingOn) return;
    HcSleep& s = g_hcRing[g_hcRingI];
    if (!s.in || s.out) return;  // no pump callback this iteration (no sim job record)
    s.out = HcNow();
    g_hcRingI = (g_hcRingI + 1) & 3;
    if (g_hcPending) InterlockedIncrement(&ts3native_counters.hcSleepN);
}
// shortcut: 4 entries = ~90 ms at the measured 43-53 iterations/s; a queue older than that loses its early sleeps (max seen 96 ms)
static LONGLONG HcSleepOverlap(LONGLONG post, LONGLONG pick) {
    if (GetCurrentThreadId() != g_hcRingTid) return 0;
    LONGLONG sum = 0;
    for (int i = 0; i < 4; i++) {
        const HcSleep& s = g_hcRing[i];
        if (!s.in) continue;
        const LONGLONG a = s.in > post ? s.in : post, e0 = s.out ? s.out : pick, e = e0 < pick ? e0 : pick;
        if (e > a) sum += e - a;
    }
    return sum;
}

// --- stamps (Proxy / ServeInvoke in ts3native.cpp) ---
static void HcPost(InvokeJob& v) {
    if (!g_hcOn || !t_hcJob) return;
    v.tPost = HcNow();
    g_hcPending = 1;
}
static void HcPick(InvokeJob& v, int site) {
    Ts3nCounters& k = ts3native_counters;
    v.tPick = HcNow();
    g_hcPending = 0;
    const LONG q = HcUs(v.tPick - v.tPost);
    if (site < HC_SITES) {  // HC_TASK (taskserve.cpp, docs/637) has no row: its own export counts it
        InterlockedIncrement(&k.hcN[site]);
        InterlockedExchangeAdd(&k.hcQueueUs[site], q);
    }
    Max(&k.hcQueueMaxUs, q);
    const LONGLONG sl = HcSleepOverlap(v.tPost, v.tPick);
    if (sl) InterlockedExchangeAdd(&k.hcQueueSleepUs, HcUs(sl));
}
static void HcWake(InvokeJob& v) {
    Ts3nCounters& k = ts3native_counters;
    if (!v.tPick) return;  // not picked up by a stamped serve (cannot happen: every ServeInvoke stamps)
    const LONGLONG now = HcNow();
    const LONG serve = HcUs(v.tDone - v.tPick - v.nested);
    InterlockedExchangeAdd(&k.hcServeUs, serve);
    Max(&k.hcServeMaxUs, serve);
    InterlockedExchangeAdd(&k.hcReturnUs, HcUs(now - v.tDone));
    InterlockedExchangeAdd(&k.hcNestedUs, HcUs(v.nested));
    if (!t_hcDoor) InterlockedIncrement(&k.hcOtherCalls);
}

// --- door stub at 0x64F4D3 ---
static void* g_hcDoorJmp;            // the next in the chain: 0x791C00, or what P4's / [ProbeValues]' slot held
static volatile DWORD g_hcDoorAns;   // the answer the stub returns (worker only)
struct HcDoorRow { DWORD key[9]; DWORD ans; };
static struct { LONG job; int n; HcDoorRow r[64]; } g_hcTab;  // the running job's first asks (worker only)
struct HcXRow { DWORD key[9]; DWORD ans; LONG job; LONGLONG t; };
static HcXRow g_hcX[256];            // first asks of recent jobs (HostSplit, worker only)
static int g_hcXi;
static volatile LONG g_hcMismatchLog;

// --- DoorMemoX (worker only) ---
struct DmxRow { DWORD key[9]; DWORD ans, deleg; LONG gen; LONGLONG t; };
// docs/321 M11 (lane C): the ring of 256 overwrote rows still inside their life 368 / 30 / 111 times in 10 min on BP / IP / SV.
// DmxPut now reuses the key's own row, else a dead row (empty or past DoorMemoXMs), else doubles the table (worker only, the
// old block is kept: a reader on this thread never holds a row across a put); only at g_dmxMax does the ring evict a live row (old blocks are not freed: 240 KB at most in all).
// Find answers the newest row of a key, and one row per key is the newest, so every answer equals the ring's.
static DmxRow g_dmx0[256];
static DmxRow* g_dmx = g_dmx0;
static int g_dmxI, g_dmxCap = 256;
static int g_dmxMax = 4096;  // 4096 rows = 240 KB (a test lowers it)
static LONG g_dmxLast;               // the mode the table was filled under
static LONGLONG g_dmxTicks;          // DoorMemoXMs in QPC ticks
static const DWORD* g_dmxDelegate;   // the event 59 delegate slot (0x11D72C4; NULL in tests)
static volatile LONG g_dmxKeyWait;  // 1 = g_dmxKeyOut holds a mismatch ts3fixes has not read yet (DmxKeyOp)
static DWORD g_dmxKeyOut[11];       // key[9], live answer, memo answer
static volatile LONG g_dmxMismatchLog, g_dmxSelf;  // g_dmxSelf: mode-1 hits, every 8th asked anyway (self-check)
// docs/585 §9: test-only [RouteSnap] DoorMemoXCheckEvery (1-8, default 8): every Nth valid row is asked live and compared;
// 1 = every valid row (no memo answer at all, the most compares per job for a verify run)
static LONG g_dmxEvery = 8;
// mode 3 (DoorGen.cs, op 36): the script-side generation and the armed flag; own export, counters layout unchanged
// Lots with an extra PortalPathPlan handler (EA: PrivacySituation, plus mods): its answer reads the asking Sim's current or
// transition interaction (autonomous / priority), which no generation tracks (hhsearch-sv-1116: a household dog's ask flipped
// 2 -> 1 within 79 ms, no bump). DoorGen.cs sends op 36 sub 1 (held) / 2 (free) with the lot id's low dword after each handler
// add / remove and for every lot at arm; asks on a held lot skip the memo (no answer from it, nothing kept, no compare).
// 32 slots; overflow or a lot low dword 0 holds every lot until the next arm (safe side: fewer hits only).
// docs/718 [RouteSnap] DoorHoldSlots (32-256, default 32): Bridgeport has more than 32 non-residential lots with a gender
// door, so every run there overflowed and the memo answered nothing (12 of 300 logs since 12-05: 0 hits in 3.9 M asks).
static const int kDmxHoldMax = 256;
static int g_dmxHoldCap = 32;
static volatile DWORD g_dmxHold[kDmxHoldMax];
static volatile LONG g_dmxHoldAll;
// docs/729 [RouteSnap] DoorHoldRooms (default 0): a hold may name one room of the lot instead of the whole lot. EA's
// PrivacySituation.OnPortalPathPlan returns at once unless the ask's RoomTo is the room its Sim stands in [verified, decompiled
// C#], so only asks into that room read the asking Sim's interaction; every other ask on the lot is answered by
// Sim.OnPortalPathPlan alone, as on a lot with no situation. ts3fixes DoorGen.cs sends the rooms (op 36 sub 9-11) when this
// switch answers its question (sub 8), follows the Sim's room (kRoomChanged) and no longer holds a lot for a single-gender
// door (that door's own answer is never vouched for, docs/585 §9, and no other door on the lot reads the clock). A lot with a
// handler that is not EA's, or with more rooms than a list holds, stays held whole.
// g_dmxHoldRoom[i]: 0 = the whole lot g_dmxHold[i], else room + 1 (the ask's RoomTo low word). Writers (sim thread) bracket a
// change with g_dmxHoldSeq (odd = in progress); a reader that sees a write in progress or finished under it answers "held".
static volatile DWORD g_dmxHoldRoom[kDmxHoldMax];
static volatile LONG g_dmxHoldSeq;
static int g_dhRooms, g_dhHh;        // [RouteSnap] DoorHoldRooms, DoorMemoXHh (read once at start)
static const DWORD kDhAnyRoom = 0xFFFFFFFF;
static const int kDhStageMax = 8;    // rooms of one lot's list; one more = the whole lot
static struct { DWORD lot; int n; bool over; WORD room[kDhStageMax]; } g_dhStage;  // sim thread only (op 36 sub 9-11)
// minute log line "door hold rooms:" (no Ts3nCounters fields: the layout is reserved per version)
static volatile LONG g_dhLists, g_dhListRooms, g_dhWhole, g_dhHeldRoom, g_dhPassed, g_dhHhHit, g_dhRace;
static volatile LONG g_dhAsks[4], g_dhLive[4];  // by the job's scope: 0 unknown, 1 household / selected, 2 unseen, 3 seen NPC
// roomTo = the ask's RoomTo low word, or kDhAnyRoom = "is anything of this lot held" (tests).
// *how (optional): DH_WHOLE = the lot, the overflow or a list changing under the walk; DH_ROOM = a room entry holds the ask;
// DH_PASSED = not held, on a lot that has room entries (the ask the room list frees); DH_NONE = not held, no entry.
enum { DH_NONE, DH_WHOLE, DH_ROOM, DH_PASSED };
static bool DmxHeld(DWORD lot, DWORD roomTo = kDhAnyRoom, int* how = NULL) {
    if (how) *how = DH_WHOLE;
    if (g_dmxHoldAll) return true;
    if (!lot) { if (how) *how = DH_NONE; return false; }
    const LONG seq = g_dmxHoldSeq;
    if (seq & 1) { InterlockedIncrement(&g_dhRace); return true; }
    bool held = false, byRoom = false, lotHasRooms = false;
    for (int i = 0; i < g_dmxHoldCap && !held; i++) {
        if (g_dmxHold[i] != lot) continue;
        const DWORD r = g_dmxHoldRoom[i];
        if (!r) held = true;
        else if (roomTo == kDhAnyRoom || r == (roomTo & 0xFFFF) + 1) held = byRoom = true;
        else lotHasRooms = true;
    }
    if (g_dmxHoldSeq != seq) { InterlockedIncrement(&g_dhRace); return true; }  // a list changed under the walk: live, the safe side
    if (how) *how = byRoom ? DH_ROOM : held ? DH_WHOLE : lotHasRooms ? DH_PASSED : DH_NONE;
    return held;
}
static void DmxHoldCount() {
    LONG held = 0;
    for (int i = 0; i < g_dmxHoldCap; i++) held += g_dmxHold[i] != 0;
    CapSee(CAP_DMXHOLD, held, g_dmxHoldCap);
}
// sim thread, inside a g_dmxHoldSeq bracket: every entry of the lot goes
static void DmxHoldDrop(DWORD lot) {
    for (int i = 0; lot && i < g_dmxHoldCap; i++)
        if (g_dmxHold[i] == lot) g_dmxHold[i] = 0, g_dmxHoldRoom[i] = 0;
}
// sim thread, inside a bracket: one entry (room1 0 = the whole lot). No free slot or lot 0: every lot is held until the next arm
static void DmxHoldAdd(DWORD lot, DWORD room1) {
    for (int i = 0; lot && i < g_dmxHoldCap; i++) {
        if (g_dmxHold[i]) continue;
        g_dmxHoldRoom[i] = room1;  // the room first: a slot is never seen as "lot, whole" by a stale room of its last use
        g_dmxHold[i] = lot;
        return;
    }
    InterlockedExchange(&g_dmxHoldAll, 1), CapFull(CAP_DMXHOLD);
}
static void DmxHoldClear() {  // sim thread: the arm at world load, LaneA's world quit
    InterlockedIncrement(&g_dmxHoldSeq);
    for (int i = 0; i < kDmxHoldMax; i++) g_dmxHold[i] = 0, g_dmxHoldRoom[i] = 0;
    InterlockedExchange(&g_dmxHoldAll, 0);
    g_dhStage.lot = 0, g_dhStage.n = 0, g_dhStage.over = false;
    InterlockedIncrement(&g_dmxHoldSeq);
}
static void DmxHoldSet(DWORD lot, bool on) {  // sim thread: the whole lot held / free (op 36 sub 1 / 2)
    InterlockedIncrement(&ts3native_doorgen.gen);  // rows kept before the change are another generation
    InterlockedIncrement(&g_dmxHoldSeq);
    DmxHoldDrop(lot);
    if (on) DmxHoldAdd(lot, 0), InterlockedIncrement(&g_dhWhole);
    InterlockedIncrement(&g_dmxHoldSeq);
    if (on && !g_dmxHoldAll) DmxHoldCount();
}
// sim thread (op 36 sub 11): the lot's holds become the staged rooms. No room = the lot is free; more than a list holds = whole.
static void DmxHoldRooms(DWORD lot, const WORD* rooms, int n, bool over) {
    InterlockedIncrement(&ts3native_doorgen.gen);  // a room newly held: rows kept for it before are another generation
    InterlockedIncrement(&g_dmxHoldSeq);
    DmxHoldDrop(lot);
    if (over || !lot) DmxHoldAdd(lot, 0), InterlockedIncrement(&g_dhWhole);
    else
        for (int i = 0; i < n; i++) {
            bool dup = false;
            for (int j = 0; j < i; j++) dup |= rooms[j] == rooms[i];
            if (!dup) DmxHoldAdd(lot, (DWORD)rooms[i] + 1), InterlockedIncrement(&g_dhListRooms);
        }
    InterlockedIncrement(&g_dmxHoldSeq);
    InterlockedIncrement(&g_dhLists);
    if (!g_dmxHoldAll) DmxHoldCount();
}
// op 36 sub 8-11 (ts3fixes DoorGen.cs, sim thread). sub 8 asks "room lists on?" and answers 0 for yes: a ts3native without this
// code answers 1 to every op 36 call, so 1 must mean no. sub 9 (lo = lot) starts a list, sub 10 (lo = room) adds a room, sub 11
// (lo = lot) commits it. A commit that does not match its start, or any of them with the switch off, holds the whole lot.
static u8 DmxRoomOp(DWORD lo, DWORD sub) {
    if (sub == 8) return g_dhRooms ? 0 : 1;
    if (!g_dhRooms) { if (sub == 11) DmxHoldSet(lo, true); return 1; }
    if (sub == 9) { g_dhStage.lot = lo, g_dhStage.n = 0, g_dhStage.over = false; return 1; }
    if (sub == 10) {
        if (g_dhStage.n < kDhStageMax) g_dhStage.room[g_dhStage.n++] = (WORD)lo;
        else g_dhStage.over = true;
        return 1;
    }
    DmxHoldRooms(lo, g_dhStage.room, g_dhStage.n, g_dhStage.over || g_dhStage.lot != lo);
    g_dhStage.lot = 0, g_dhStage.n = 0, g_dhStage.over = false;
    return 1;
}
// minute log (LogCounters): who asks and what the room lists and the household switch did. Printed whenever the stub counted an ask.
static void DhLog() {
    LONG lots = 0, rooms = 0;
    for (int i = 0; i < g_dmxHoldCap; i++) {
        if (!g_dmxHold[i]) continue;
        if (g_dmxHoldRoom[i]) rooms++; else lots++;
    }
    if (!g_dhRooms && !g_dhHh && !(g_dhAsks[0] | g_dhAsks[1] | g_dhAsks[2] | g_dhAsks[3])) return;
    Log("door hold rooms: mode %d hh %d; held now: whole lots %ld, rooms %ld; room lists set %ld (rooms %ld), whole-lot holds set %ld; "
        "asks into a held room (live) %ld, asks on a lot with held rooms that passed to the memo %ld, read during a change (live) %ld; "
        "household memo answers %ld", g_dhRooms, g_dhHh, lots, rooms, g_dhLists, g_dhListRooms, g_dhWhole, g_dhHeldRoom, g_dhPassed,
        g_dhRace, g_dhHhHit);
    Log("door asks by asker: unknown scope %ld (live %ld), household / selected %ld (live %ld), unseen %ld (live %ld), seen NPC %ld "
        "(live %ld)", g_dhAsks[0], g_dhLive[0], g_dhAsks[1], g_dhLive[1], g_dhAsks[2], g_dhLive[2], g_dhAsks[3], g_dhLive[3]);
}
// sub >= DS_SRC_OP_BASE (docs/674 §9, DoorGen.cs with DoorShare): a bump from source sub - DS_SRC_OP_BASE (DS_SRC_*), lo =
// DsIdHash of the door or lot it names (0 = neither). DoorMemoX's generation moves on every one; DoorShare's stamps by the
// source's scope (doorshare.cpp). sub 0 = an older package: lo 1 arms, lo 0 is a plain bump (DoorShare: every row goes).
// docs/585 §9: sub 3 / 4 = the "unlocked" answer just given (inside the served call, from ts3fixes' hook after
// LotManager.PortalLockedCallback) depends only on inputs doorgen tracks (3) or not (4); lo = DsNoteHash of the ask. Mode 3
// keeps a row only when the worker's own live ask got a sub 3 note with its hash (DmxNoted): a single-gender door (its
// answer follows Lot.IsOpenVenue, i.e. the clock), any other own door rule, special portals, a router that is no Sim, a Sim
// outside DoorShare's ordinary class, a resort lot and a lot with extra handlers are never kept. No note (an older package):
// nothing kept, the memo answers nothing.
static volatile LONG g_dmxNoteHash, g_dmxNoteOk;
static void DmxNoteClear() { InterlockedExchange(&g_dmxNoteOk, 0), InterlockedExchange(&g_dmxNoteHash, 0); }
static bool DmxNoted(const DWORD* key) {
    return g_dmxNoteOk == 1 && (uint32_t)g_dmxNoteHash == DsNoteHashKey((const uint32_t*)key);
}
static u8 DmxScriptOp(DWORD lo, DWORD sub) {  // sim thread (UserDiag); sub = DiagSend's hi
    if (sub == 1 || sub == 2) { DmxHoldSet(lo, sub == 1); return 1; }  // DoorShare: DoorGen.cs sends its lot-handler bump right after
    if (sub == 3 || sub == 4) {
        InterlockedExchange(&g_dmxNoteOk, sub == 3 ? 1 : 2);
        InterlockedExchange(&g_dmxNoteHash, (LONG)lo);
        return 1;
    }
    if (sub >= 5 && sub <= 7) { InterlockedIncrement(&ts3native_doorgen.writers[sub - 5]); return 1; }  // §9 writer hook ran (count only)
    if (sub >= 8 && sub <= 11) return DmxRoomOp(lo, sub);  // docs/729 [RouteSnap] DoorHoldRooms
    if (sub >= DS_SRC_OP_BASE) {
        InterlockedIncrement(&ts3native_doorgen.gen);
        InterlockedIncrement(&ts3native_doorgen.bumps);
        DsSrcBump((int)(sub - DS_SRC_OP_BASE), lo);
        return 1;
    }
    if (lo == 1) {
        DmxHoldClear();  // a new world: DoorGen.cs sends every held lot right after
        InterlockedIncrement(&ts3native_doorgen.gen);
        InterlockedExchange(&ts3native_doorgen.armed, 1);
        DsSrcBump(DS_SRC_ARM, 0);
        Log("door memo x: ts3fixes doorgen armed (DoorMemoX=3 inputs tracked)");
        return 1;
    }
    InterlockedIncrement(&ts3native_doorgen.gen);
    InterlockedIncrement(&ts3native_doorgen.bumps);
    DsSrcBump(DS_SRC_UNKNOWN, 0);
    return 1;
}
static LONG DmxGen() {
    const Ts3nCounters& k = ts3native_counters;
    static const int kEv[] = {5, 7, 9, 0x0A, 0x0D, 0x0E, 0x0F, 0x10};
    LONG g = 0;
    for (int i = 4; i <= 14; i++) g += k.snIc[i];
    // docs/585 §8: also DestroyPortalHandle (16), OnExitBuildBuy (22: rooms may have new numbers, DoorShare's own rule),
    // DoorLockStateChanged (24: RotatingWallDoor calls it without SetLockTypeAndOwner), BuildRoutingData (29), BulldozeLot
    // (30) and the houseboat lot create / delete (31, 32); all rare, so the hit rate does not move
    static const int kIc[] = {16, 22, 24, 29, 30, 31, 32};
    for (int i : kIc) g += k.snIc[i];
    for (int e : kEv) g += k.snWev[e];
    if (k.dmxMode == 3) g += ts3native_doorgen.gen;  // mode 3: the managed inputs (DoorGen.cs) too
    return g;
}
static DWORD DmxDeleg() { return g_dmxDelegate ? *(volatile const DWORD*)g_dmxDelegate : 0; }
// the newest row for the key, NULL = none; *stale = a row existed but its generation, delegate or age no longer holds
static volatile LONG g_dmxFound;  // valid rows (the miss split's other side; not logged)
static const DmxRow* DmxFind(const DWORD* key, LONG gen, DWORD deleg, LONGLONG now, bool* stale) {
    const DmxRow* best = NULL;
    for (int i = 0; i < g_dmxCap; i++) {
        const DmxRow& r = g_dmx[i];
        if (r.t && !memcmp(r.key, key, sizeof(r.key)) && (!best || r.t > best->t)) best = &r;
    }
    const bool other = best && (best->gen != gen || best->deleg != deleg), old = best && !other && now - best->t > g_dmxTicks;
    *stale = other || old;
    InterlockedIncrement(!best ? &ts3native_doorgen.missCold : other ? &ts3native_doorgen.missGen : old ? &ts3native_doorgen.missAge : &g_dmxFound);
    return *stale ? NULL : best;
}
static void DmxPut(const DWORD* key, DWORD ans, LONG gen, DWORD deleg, LONGLONG now) {
    if (ans != 2) { InterlockedIncrement(&ts3native_doorgen.notUnlocked); return; }  // only "unlocked": see the header
    DmxRow* w = NULL;
    int live = 0;
    for (int i = 0; i < g_dmxCap; i++) {
        DmxRow& r = g_dmx[g_dmxI = (g_dmxI + 1) % g_dmxCap];  // ring order from the last write: the oldest dead row first
        const bool alive = r.t && now - r.t <= g_dmxTicks;
        if (r.t && !memcmp(r.key, key, sizeof(r.key))) { w = &r; break; }
        if (!alive && !w) w = &r;
        live += alive;
    }
    if (!w && g_dmxCap < g_dmxMax) {
        DmxRow* g = (DmxRow*)HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, sizeof(DmxRow) * g_dmxCap * 2);
        if (g) memcpy(g, g_dmx, sizeof(DmxRow) * g_dmxCap), w = &g[g_dmxCap], g_dmx = g, g_dmxI = g_dmxCap, g_dmxCap *= 2;
    }
    if (!w) w = &g_dmx[g_dmxI = (g_dmxI + 1) % g_dmxCap], CapFull(CAP_DMX);  // at the ceiling: the ring evicts a live row
    CapSee(CAP_DMXROWS, live + 1, g_dmxMax);
    memcpy(w->key, key, sizeof(w->key));
    w->ans = ans, w->gen = gen, w->deleg = deleg, w->t = now;
}
static void DmxShadow(const DmxRow* row, DWORD r, const DWORD* key) {  // mode 2: a valid row asked anyway
    Ts3nCounters& k = ts3native_counters;
    InterlockedIncrement(&k.dmxShadow);
    if (r == row->ans) return;
    InterlockedIncrement(&k.dmxMismatch);
    if (k.dmxMode == 1 || k.dmxMode == 3) {  // acting: a wrong memo answer is possible from here on: off for the session (the table clears at the flip)
        k.dmxMode = 0;
        Log("FAIL door memo x: a memo answer differed from the live ask in mode 1: DoorMemoX off for this session");
    }
    if (InterlockedIncrement(&g_dmxMismatchLog) <= 20)
        Log("door memo x shadow: answer %lu, other job's %lu (%ld ms before), key %08lX %08lX %08lX %08lX %08lX %08lX %04lX %04lX %02lX",
            r, row->ans, (LONG)((HcNow() - row->t) * 1000 / g_qpf.QuadPart), key[0], key[1], key[2], key[3], key[4], key[5], key[6],
            key[7], key[8]);
    if (!g_dmxKeyWait) {  // for ts3fixes to name the lot, Sim and door (op 42); a mismatch while one waits is not kept
        memcpy(g_dmxKeyOut, key, sizeof(DWORD) * 9);
        g_dmxKeyOut[9] = r, g_dmxKeyOut[10] = row->ans;
        InterlockedExchange(&g_dmxKeyWait, 1);
    }
}
// UserDiag op 42 (sim thread, ts3fixes DoorGen.cs): the last door memo x mismatch, read one bit per call (DiagSend returns a
// bool). sub 0: 1 = one waits; sub 1: bit lo (0-351) of key[9] (lot, Sim, portal owner ids, rooms, initialLocked), the live
// answer and the memo's; sub 2: read, the next mismatch may take the slot. An older ts3native answers 0 to every op 42 call.
static u8 DmxKeyOp(DWORD lo, DWORD sub) {
    if (sub == 0) return (u8)(g_dmxKeyWait != 0);
    if (sub == 1) return lo < 352 ? (u8)((g_dmxKeyOut[lo >> 5] >> (lo & 31)) & 1) : 0;
    if (sub == 2) InterlockedExchange(&g_dmxKeyWait, 0);
    return 1;
}

static void HcCross(const DWORD* key, DWORD ans, LONGLONG now) {
    Ts3nCounters& k = ts3native_counters;
    const HcXRow* best = NULL;
    for (int i = 0; i < 256; i++) {
        const HcXRow& x = g_hcX[i];
        if (x.job && x.job != t_hcJob && now - x.t <= g_qpf.QuadPart && !memcmp(x.key, key, sizeof(x.key)) && (!best || x.t > best->t))
            best = &x;
    }
    if (best) {
        InterlockedIncrement(&k.hcDoorRepeatXJob);
        if (best->ans != ans) InterlockedIncrement(&k.hcDoorRepeatXJobDiff);
    }
    HcXRow& w = g_hcX[g_hcXi];
    g_hcXi = (g_hcXi + 1) & 255;
    memcpy(w.key, key, sizeof(w.key));
    w.ans = ans, w.job = t_hcJob, w.t = now;
}

// docs/183 §8: one answered ask of the running job, for its "routefail job:" text (JobDoor, ts3native.cpp). Worker only.
static void HcJobDoorNote(const DWORD* key, DWORD ans, bool live) {
    JobDoor& d = t_jobDoor;
    d.asks++;
    if (live) d.live++;
    if (key[8]) d.nativeLocked++;
    if (ans == 3) d.discouraged++;
    if (ans != 1) return;
    if (!d.locked++) d.first[0] = key[4], d.first[1] = key[5], d.first[2] = key[6], d.first[3] = key[7], d.first[4] = key[8];
}

// slot = the call's return slot: slot[1..9] = the arguments. 0 = pass through to the next, 1 = return g_hcDoorAns
static int __cdecl HcDoorEnter(DWORD* slot) {
    Ts3nCounters& k = ts3native_counters;
    const LONG mode = k.dmMode, split = g_hcOn, xm0 = k.dmxMode, share = ts3native_doorshare.mode, df = k.dfMode;
    // mode 3 before ts3fixes armed it: no cross-job memo at all (asks go out as with DoorMemoX=0)
    LONG xm = xm0 == 3 && !ts3native_doorgen.armed ? (InterlockedIncrement(&ts3native_doorgen.unarmedAsks), 0) : xm0;
    if (!mode && !split && !xm && !share && !df) return 0;
    if (t_snapRun) { if (mode) InterlockedIncrement(&k.dmFb[3]); return 0; }
    if (!t_hcJob || GetCurrentThreadId() != g_workerTid) { if (mode) InterlockedIncrement(&k.dmFb[0]); return 0; }
    if (g_invJob) { if (mode) InterlockedIncrement(&k.dmFb[1]); return 0; }  // a plan the sim sent back inside a managed call
    DWORD key[9];
    P4DoorKey(slot + 1, key);
    // [DoorFast] (doorfast.cpp, docs/269) first: a prediction it answers needs no memo; one it asks is compared below
    DfPred dfp = {};
    if (df && DfEnter(key, &dfp)) {
        HcJobDoorNote(key, dfp.ans, false);
        g_hcDoorAns = dfp.ans;
        return 1;
    }
    // docs/674 [RouteSnap] DoorShare: a row shared by a class of routers answers first (its own stamps per portal owner and lot;
    // nothing is answered or kept until ts3fixes doorgen armed it). A lot DoorGen.cs holds (an extra PortalPathPlan handler)
    // is left to the live ask, as for DoorMemoX=3.
    // docs/729: one hold test an ask (the lot whole, or the ask's RoomTo with [RouteSnap] DoorHoldRooms), for both memos
    const LONG sc = t_hcScope >= 0 && t_hcScope <= 3 ? t_hcScope : 0;
    int heldHow = DH_NONE;
    const bool held = (share || xm == 3) && DmxHeld(key[0], key[7], &heldHow);
    InterlockedIncrement(&g_dhAsks[sc]);
    if (heldHow == DH_ROOM) InterlockedIncrement(&g_dhHeldRoom);
    else if (heldHow == DH_PASSED) InterlockedIncrement(&g_dhPassed);
    DsAsk ds = {};
    if (share && !held && DsBefore(key, DmxDeleg(), HcNow(), &ds)) {
        HcJobDoorNote(key, 2, false);
        g_hcDoorAns = 2;
        return 1;
    }
    if (xm != g_dmxLast) {  // a flip (either way): nothing filled under the other mode is used
        memset(g_dmx, 0, sizeof(DmxRow) * g_dmxCap);
        g_dmxLast = xm;
        InterlockedIncrement(&k.dmxClear);
    }
    if (xm == 3 && held) InterlockedIncrement(&ts3native_doorgen.held), xm = 0;  // live, as DoorMemoX=0
    const LONG xGen = xm ? DmxGen() : 0;
    const DWORD xDel = xm ? DmxDeleg() : 0;
    const DmxRow* xRow = NULL;
    if (xm) {
        bool stale;
        xRow = DmxFind(key, xGen, xDel, HcNow(), &stale);
        if (stale) InterlockedIncrement(&k.dmxInval);
        // mode 1 self-check (0.36.63, integration review): every 8th valid row is asked anyway and compared like mode 2; a
        // mismatch turns the memo off for the session (DmxShadow), so an acting session can still see a wrong answer
        // household rule (CLAUDE.md): only a job known unseen (2, or uf) or a seen NPC's (3) takes a memo answer; household, selected
        // and unknown scope (0, 1) always get the live host call, exactly as vanilla (its answer is still compared and kept);
        // docs/271 [Experimental] HouseholdToo=1 lets them take the memo too (same answer, cached; the 1-in-8 re-ask stays)
        // docs/729 [RouteSnap] DoorMemoXHh=1 (default 0, mode 3 only): a job ts3fixes marked household or selected (scope 1)
        // takes the memo's answer like a seen NPC's: the same vouched "unlocked" another job's live ask got in this generation,
        // with the 1-in-N re-ask. Unknown scope (0) and a route DoorShare's class op marked a player command stay live.
        const bool hhMemo = xm == 3 && g_dhHh && t_hcScope == 1 && !(t_dsBits & DS_C_COMMAND);
        const bool npc = t_hcScope == 2 || t_hcScope == 3 || hhMemo || ((xm == 1 || xm == 3) && !HhExempt(true));
        if ((xm == 1 || xm == 3) && !npc) InterlockedIncrement(&ts3native_doorgen.exempt);
        if (xRow && (xm == 1 || xm == 3) && npc && ((DWORD)InterlockedIncrement(&g_dmxSelf) % (DWORD)g_dmxEvery)) {
            InterlockedIncrement(&k.dmxHit);
            if (hhMemo) InterlockedIncrement(&g_dhHhHit);
            HcJobDoorNote(key, xRow->ans, false);
            g_hcDoorAns = xRow->ans;
            return 1;
        }
        if (!xRow) InterlockedIncrement(&k.dmxMiss);
    }
    if (g_hcTab.job != t_hcJob) g_hcTab.job = t_hcJob, g_hcTab.n = 0;
    const HcDoorRow* hit = NULL;
    for (int i = 0; i < g_hcTab.n && !hit; i++)
        if (!memcmp(g_hcTab.r[i].key, key, sizeof(key))) hit = &g_hcTab.r[i];
    if (split) {
        InterlockedIncrement(&k.hcDoorQ);
        if (hit) InterlockedIncrement(&k.hcDoorRepeatJob);
    }
    if (hit && mode == 1) {
        InterlockedIncrement(&k.dmHits);
        HcJobDoorNote(key, hit->ans, false);
        g_hcDoorAns = hit->ans;
        return 1;
    }
    DsLive(&ds);
    InterlockedIncrement(&g_dhLive[sc]);
    if (xm == 3) DmxNoteClear();  // the note that counts is the one this ask's own callback sends
    const LONGLONG t0 = HcNow();
    t_hcDoor = 1;
    const DWORD r = ((P4DoorFn)g_hcDoorJmp)(slot[1], slot[2], slot[3], slot[4], slot[5], slot[6], slot[7], slot[8], slot[9]);
    t_hcDoor = 0;
    const LONGLONG now = HcNow();
    const LONG us = HcUs(now - t0);
    HcJobDoorNote(key, r, true);
    DsAfter(&ds, key, r, us);
    DfCompare(key, dfp, r);
    if (split) InterlockedExchangeAdd(&k.hcDoorWaitUs, us);
    if (hit) {
        if (split) {
            InterlockedExchangeAdd(&k.hcDoorRepeatJobWaitUs, us);
            if (r != hit->ans) InterlockedIncrement(&k.hcDoorRepeatDiff);
        }
        if (mode == 2) {
            InterlockedIncrement(&k.dmShadow);
            if (r != hit->ans) {
                InterlockedIncrement(&k.dmMismatch);
                if (InterlockedIncrement(&g_hcMismatchLog) <= 20)
                    Log("door memo shadow: answer %lu, first ask %lu, key %08lX %08lX %08lX %08lX %08lX %08lX %04lX %04lX %02lX (job %ld)",
                        r, hit->ans, key[0], key[1], key[2], key[3], key[4], key[5], key[6], key[7], key[8], t_hcJob);
            }
        }
    } else {
        if (mode) InterlockedIncrement(&k.dmMisses);
        if (g_hcTab.n < 64) {
            HcDoorRow& w = g_hcTab.r[g_hcTab.n++];
            memcpy(w.key, key, sizeof(key));
            w.ans = r;
        } else {
            if (split) InterlockedIncrement(&k.hcDoorFull);
            if (mode) InterlockedIncrement(&k.dmFb[2]);
        }
        if (split) HcCross(key, r, now);
    }
    if (xm) {
        // docs/585 §10: the sim thread serves the posted ask after its own script work (a task run, a pump site), so a change
        // made meanwhile (a PrivacySituation handler add with its hold, a lock set) is in the live answer: a row whose
        // generation, delegate or lot hold moved during the ask is stale, not wrong (DoorShare's DsAfter has the same rule)
        if (xRow && (DmxGen() != xGen || DmxDeleg() != xDel || (xm == 3 && DmxHeld(key[0], key[7])))) {
            InterlockedIncrement(&ts3native_doorgen.staleAsk);
            if (r != xRow->ans) InterlockedIncrement(&ts3native_doorgen.staleDiff);  // the old compare failed the self-check here
            xRow = NULL;
        }
        if (xRow) DmxShadow(xRow, r, key);
        if (xm != 3 || r != 2 || DmxNoted(key)) DmxPut(key, r, xGen, xDel, now);
        else InterlockedIncrement(&ts3native_doorgen.unnoted);  // docs/585 §9: an answer doorgen did not vouch for: live, not kept
    }
    g_hcDoorAns = r;
    return 1;
}

static __declspec(naked) void HcDoorStub() {
    __asm {
        pushad
        pushfd
        lea eax, [esp + 36]
        push eax
        call HcDoorEnter
        add esp, 4
        test eax, eax
        jnz answered
        popfd
        popad
        jmp dword ptr [g_hcDoorJmp]
    answered:
        popfd
        popad
        mov eax, g_hcDoorAns
        ret
    }
}

// 1 = behind P4's stub, 2 = in [ProbeValues]' jump slot, 3 = own call-site redirect, 0 = not installed (bytes differ)
static LONG HcInstallDoor(DWORD at, DWORD target) {
    u8 p4call[5] = {0xE8};
    *(LONG*)(p4call + 1) = (LONG)((DWORD)(uintptr_t)P4DoorStub - (at + 5));
    const bool pvHere = g_pvOn && kPv[PV_QUERY].at == at;
    if (g_p4DoorJmp && ((pvHere && g_pvJmp[PV_QUERY] == (void*)P4DoorStub) || Matches((const void*)(uintptr_t)at, p4call, 5))) {
        g_hcDoorJmp = g_p4DoorJmp;
        InterlockedExchangePointer(&g_p4DoorJmp, (void*)HcDoorStub);
        return 1;
    }
    if (pvHere && g_pvJmp[PV_QUERY] == (void*)(uintptr_t)target) {
        g_hcDoorJmp = g_pvJmp[PV_QUERY];
        InterlockedExchangePointer(&g_pvJmp[PV_QUERY], (void*)HcDoorStub);
        return 2;
    }
    u8 want[5] = {0xE8};
    *(LONG*)(want + 1) = (LONG)(target - (at + 5));
    if (!Matches((const void*)(uintptr_t)at, want, 5)) return 0;
    g_hcDoorJmp = (void*)(uintptr_t)target;
    const LONG rel = (LONG)((DWORD)(uintptr_t)HcDoorStub - (at + 5));
    return Write((u8*)(uintptr_t)at + 1, &rel, 4) ? 3 : 0;
}

static bool ApplyHostCalls(const wchar_t* ini) {
    Ts3nCounters& k = ts3native_counters;
    const bool split = k.rjpReady && GetPrivateProfileIntW(L"RouteJobPhases", L"HostSplit", 0, ini);
    LONG memo = (LONG)GetPrivateProfileIntW(L"RouteAsync", L"DoorMemo", 0, ini);
    if (memo < 0 || memo > 2) { Log("SKIP door memo: DoorMemo=%ld is not 0, 1 or 2", memo); memo = 0; }
    LONG memoX = (LONG)GetPrivateProfileIntW(L"RouteSnap", L"DoorMemoX", -1, ini);  // present (even 0) = stub in, runtime switch
    if (memoX > 3) { Log("SKIP door memo x: DoorMemoX=%ld is not 0, 1, 2 or 3", memoX); memoX = -1; }
    const bool shareAsked = GetPrivateProfileIntW(L"RouteSnap", L"DoorShare", 0, ini) != 0;  // docs/674 (doorshare.cpp)
    const LONG dfMode = DfIniMode(ini);  // [DoorFast] (doorfast.cpp, docs/269) shares the stub
    if (!split && !memo && memoX < 0 && !shareAsked && !dfMode) { Log("host-call split, door memo and door fast off"); return false; }
    if (!g_qpf.QuadPart) QueryPerformanceFrequency(&g_qpf);
    static const char* kHow[4] = {"", "behind P4's stub", "in [ProbeValues]' slot", "on the call's rel32"};
    const LONG how = HcInstallDoor(P4_DOOR_AT, P4_DOOR_TARGET);
    if (how) k.hcReady |= 2, Log("OK   door stub 0x%08lX -> 0x%08lX %s", P4_DOOR_AT, P4_DOOR_TARGET, kHow[how]);
    else Log("SKIP door stub: 0x%08lX is not `call 0x%08lX` and no known owner; door counters and the memo stay off", P4_DOOR_AT, P4_DOOR_TARGET);
    if (Readable((const void*)(uintptr_t)TS3A(0x011D72C4), 4)) g_dmxDelegate = (const DWORD*)(uintptr_t)TS3A(0x011D72C4);  // docs/104 P1
    ApplyDoorShare(ini, how != 0, (ts3native_counters.snReady & 6) == 6);
    // 0.36.63 (integration review): the generation (DmxGen) moves only through routesnap's World_FireEvent hook (snReady bit 1)
    // and IC slots (bit 2); without both a row would never be invalidated by a portal or lot change
    if (memoX >= 0 && how && (ts3native_counters.snReady & 6) != 6)
        Log("SKIP door memo x: DoorMemoX=%ld needs the route snapshot's World_FireEvent hook and IC slots (snReady 0x%lX)", memoX,
            ts3native_counters.snReady), memoX = -1;
    if (memoX >= 0 && how) {
        const LONG ms = Clamp((LONG)GetPrivateProfileIntW(L"RouteSnap", L"DoorMemoXMs", 250, ini), 1, 5000);
        g_dmxTicks = g_qpf.QuadPart * ms / 1000;
        k.dmxMode = memoX;
        g_dmxLast = memoX;
        g_dmxEvery = Clamp((LONG)GetPrivateProfileIntW(L"RouteSnap", L"DoorMemoXCheckEvery", 8, ini), 1, 8);
        g_dmxHoldCap = (int)Clamp((LONG)GetPrivateProfileIntW(L"RouteSnap", L"DoorHoldSlots", 32, ini), 32, kDmxHoldMax);  // docs/718
        if (g_dmxHoldCap != 32) Log("door memo x: DoorHoldSlots=%d held-lot slots (default 32; docs/718)", g_dmxHoldCap);
        // docs/729: both need mode 3 (ts3fixes doorgen sends the rooms and vouches for the kept answers); else they stay 0
        g_dhRooms = memoX == 3 && GetPrivateProfileIntW(L"RouteSnap", L"DoorHoldRooms", 0, ini) == 1;
        g_dhHh = memoX == 3 && GetPrivateProfileIntW(L"RouteSnap", L"DoorMemoXHh", 0, ini) == 1;
        if (g_dhRooms || g_dhHh)
            Log("door memo x: DoorHoldRooms=%d (a privacy situation holds its Sim's room, not the lot; a single-gender door holds "
                "no lot) DoorMemoXHh=%d (household jobs take the memo's answer) (default 0 0; docs/729)", g_dhRooms, g_dhHh);
        if (g_dmxEvery != 8) Log("door memo x: test: every %ld. valid row asked live and compared (DoorMemoXCheckEvery)", g_dmxEvery);
        Log("OK   door memo x: DoorMemoX=%ld (%s), max age %ld ms, unlocked answers only (switch dmxMode +0x5014, --ab doormemox)",
            memoX, memoX == 1 ? "answers from other jobs" : memoX == 2 ? "shadow: ask and compare" : memoX == 3 ? "answers from other jobs, ts3fixes doorgen inputs in the generation (acts once armed)" : "off until switched", ms);
    }
    if (memo && how) {
        k.dmMode = memo;
        Log("OK   door memo: DoorMemo=%ld (%s), worker jobs only (switch dmMode +0x408C)", memo, memo == 1 ? "answer repeats from the job's memo" : "shadow: ask and compare");
    }
    DfStart(ini, dfMode, how != 0);
    if (split) {
        g_hcOn = 1;
        k.hcReady |= 1;
        if (SimPumpAdd(HcLimiterIn, "host-call split: limiter entry") && SimLoopAdd(HcLimiterOut, "host-call split: limiter exit"))
            g_hcRingOn = 1, k.hcReady |= 4;
        Log("%s host-call split: serve sites, service, return, nested%s", k.hcReady & 4 ? "OK  " : "PART",
            k.hcReady & 4 ? ", limiter window" : " (no limiter window: a sim loop hook is missing)");
    }
    return true;
}
