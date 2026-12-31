// [ObjectPoseCache]: EA's own pose cache also for animated objects that are not Sims. Included by ts3native.cpp (after savewrite.cpp).
//
// Facts this relies on [verified disassembly, Steam 1.67; compared and run in the game, docs/12654]:
//   - A drawn frame evaluates the animation trees of one or two simulation records (tick, tick + 1) in 0x9420E0 (main thread) and
//     blends them. Ticks come about 30 times a second, frames more often, so the same trees give the same pose several times.
//   - EA keeps the last two evaluated poses in the rig instance: slots {buffer, tick} at +0x10 and +0x18. Read 0x573DA0 (drops
//     slots more than 2 ticks old), store 0x573E20, clear 0x573E80. The reads and stores have three calls each, all in 0x9420E0.
//   - 0x9420E0 uses the slots only when record flag 2 is set. 0x93F920 (simulation thread, writes the record) sets it at 0x93FA74,
//     but only behind "the owner is a Sim" (byte [esp+0xF], also record flag 8). Everything else evaluates on every drawn frame.
//   - Buffer (0x3860 bytes, count of references at +4, main thread, not atomic): bones at +0x10, 0x30 bytes each, at most 300;
//     +0x3850 = vector of blend shape weights or NULL.
// What an object needs here before its record gets flag 2 (ObjPoseCacheable):
//   - record state (+0x2C) without bit 31 (EA's rule for Sims too), 0x1000 (node 0x55C8E0 reads the clock and keeps state) and
//     0x400 (the IK nodes of Sims);
//   - no chest bone in its rig: for that bone 0x93FA88 adds the breathing node 0x565220, which reads the clock;
//   - no track that says "not cacheable" (EA's test 0x582870);
//   - no steering node 0x73BB514 (0x55E4E0: wheel, rudder and lean of a vehicle): it turns by the time since the last evaluation.
//     0x93F920 builds the tree (call at 0x93FA32) just before the decision, and the track that adds the node does so at 0x56EED8.
// Differences from what EA does for Sims, for objects only:
//   - with two records EA uses the slots when ONE of them has flag 2; here each record needs its own;
//   - a new skeleton in the same instance (0x574020) clears the slots only when the instance has blend shape weights; here always;
//   - at most MaxObjects instances get buffers (two of 14 KB each, freed with the instance, destructor 0x573F50).
// Enabled: 1 = on; 2 = shadow: a pose found in the slots is held back, the game evaluates again, both are compared. Sims go through
// the same comparison as a control group (their breathing reads the clock, so differences are normal there).
// No Apex switch covers these places; changed bytes or call targets at any of them mean "not installed".
#include <intrin.h>
static const DWORD OPC_DECIDE = TS3A(0x0093FA59), OPC_TO_SIM = TS3A(0x0093FA60), OPC_TO_YES = TS3A(0x0093FA74), OPC_TO_NO = TS3A(0x0093FA79);
static const DWORD OPC_DECIDE_CHECK = TS3A(0x0093FA54), OPC_YES_CHECK = TS3A(0x0093FA70);
static const DWORD OPC_GET = TS3A(0x00573DA0), OPC_PUT = TS3A(0x00573E20), OPC_CLEAR = TS3A(0x00573E80), OPC_DTOR = TS3A(0x00573F50);
static const DWORD OPC_GET_A = TS3A(0x00942705), OPC_GET_B = TS3A(0x009427EF), OPC_GET_ONE = TS3A(0x009429B1);
static const DWORD OPC_PUT_A = TS3A(0x009427C2), OPC_PUT_B = TS3A(0x009428AE), OPC_PUT_ONE = TS3A(0x00942A57);
static const DWORD OPC_FLAGS_CHECK = TS3A(0x009426E1), OPC_FLAG_ONE_CHECK = TS3A(0x0094295C);
static const DWORD OPC_TRACKS = TS3A(0x00582870), OPC_BONE_AT = TS3A(0x00575E30), OPC_BONES = TS3A(0x00575650);
static const DWORD OPC_CHEST_KEY = TS3A(0x0114F550);
static const DWORD OPC_STEER = TS3A(0x0056EED8), OPC_NODE = TS3A(0x0054C770);

static const u8 kOpcDecideCheck[] = {0x80, 0x7C, 0x24, 0x0F, 0x00, 0x74, 0x1E, 0x83, 0x4C, 0x24, 0x14, 0x08,         // cmp byte [esp+0F],0; je; or [esp+14],8
                                     0xF7, 0x46, 0x2C, 0x00, 0x00, 0x00, 0x80, 0x75, 0x10, 0x8B, 0xCF};             // test [esi+2C],80000000; jne; mov ecx,edi
static const u8 kOpcDecide[] = {0x74, 0x1E, 0x83, 0x4C, 0x24, 0x14, 0x08};
static const u8 kOpcYesCheck[] = {0x84, 0xC0, 0x75, 0x05, 0x83, 0x4C, 0x24, 0x14, 0x02, 0x8B, 0x5C, 0x24, 0x20};     // test al,al; jne; or [esp+14],2; mov ebx,[esp+20]
static const u8 kOpcFlagsCheck[] = {0x8B, 0x44, 0x24, 0x20, 0x0B, 0x44, 0x24, 0x1C, 0xA8, 0x02};                     // mov eax,[esp+20]; or eax,[esp+1C]; test al,2
static const u8 kOpcFlagOneCheck[] = {0xF6, 0x44, 0x24, 0x20, 0x02};                                                 // test byte [esp+20],2
static const u8 kOpcClearBytes[] = {0x56, 0x57, 0x8D, 0x71, 0x10, 0x8D, 0x79, 0x20, 0x3B, 0xF7};
static const u8 kOpcTracksBytes[] = {0x56, 0x8B, 0x71, 0x04, 0x57, 0x8D, 0x79, 0x04, 0x3B, 0xF7};
static const u8 kOpcBoneAtBytes[] = {0x8B, 0x44, 0x24, 0x04, 0x83, 0xEC, 0x08, 0x85, 0xC0, 0x56, 0x8B, 0xF1};
static const u8 kOpcBonesBytes[] = {0x56, 0x8B, 0x71, 0x08, 0x2B, 0x71, 0x04};
static const u8 kOpcDtorBytes[] = {0x51, 0x53, 0x56, 0x8B, 0xF1};                                                    // push ecx/ebx/esi; mov esi,ecx

enum { kOpcCacheable = 2, kOpcIsSim = 8 };                       // record flags
enum { kOpcSlots = 4096, kOpcMaxObjects = 2048, kOpcMaxBones = 300 };
struct OpcBuf { void** vt; LONG refs; DWORD pad[2]; float bone[kOpcMaxBones * 12]; float** weights; };  // weights: {begin, end}
typedef OpcBuf*(__fastcall* OpcGetFn)(u8* inst, void* edx, DWORD tick);
typedef void(__fastcall* OpcPutFn)(u8* inst, void* edx, OpcBuf* buf, DWORD tick);
typedef void(__fastcall* OpcInstFn)(u8* inst, void* edx);
typedef bool(__fastcall* OpcTracksFn)(void* tracks, void* edx);
typedef int(__fastcall* OpcBoneAtFn)(const u8* bones, void* edx, DWORD key);
typedef DWORD(__fastcall* OpcBonesFn)(const u8* bones, void* edx);
typedef void*(__fastcall* OpcNodeFn)(void* tree, void* edx, DWORD id);
typedef void*(__fastcall* OpcFreeFn)(OpcBuf* buf, void* edx, DWORD del);
static OpcGetFn g_opcGet = (OpcGetFn)(uintptr_t)OPC_GET;
static OpcPutFn g_opcPut = (OpcPutFn)(uintptr_t)OPC_PUT;
static OpcInstFn g_opcClear = (OpcInstFn)(uintptr_t)OPC_CLEAR;
static OpcInstFn g_opcDtorOrig;
static OpcTracksFn g_opcTracks = (OpcTracksFn)(uintptr_t)OPC_TRACKS;
static OpcBoneAtFn g_opcBoneAt = (OpcBoneAtFn)(uintptr_t)OPC_BONE_AT;
static OpcBonesFn g_opcBones = (OpcBonesFn)(uintptr_t)OPC_BONES;
static const DWORD* g_opcChestKey = (const DWORD*)(uintptr_t)OPC_CHEST_KEY;
static DWORD g_opcToSim = OPC_TO_SIM, g_opcToYes = OPC_TO_YES, g_opcToNo = OPC_TO_NO;
static bool g_opcShadow;

// ---- simulation thread: which records may be cached ----
static LONG g_opcYes, g_opcNoState, g_opcNoClock, g_opcNoIk, g_opcNoChest, g_opcNoTrack, g_opcNoSteer;
static OpcNodeFn g_opcNode = (OpcNodeFn)(uintptr_t)OPC_NODE;
static volatile LONG g_opcSteer;  // a steering node was added since the last decision (a Sim's tree too: then one object is refused once)

static void* __fastcall OpcSteerHook(void* tree, void* edx, DWORD id) {
    g_opcSteer = 1;
    return g_opcNode(tree, edx, id);
}

static bool __fastcall ObjPoseCacheable(const u8* anim, void* tracks) {
    const LONG steer = g_opcSteer;
    g_opcSteer = 0;
    if (steer) { ++g_opcNoSteer; return false; }
    const DWORD state = *(const DWORD*)(anim + 0x2C);
    if (state & 0x80000000u) { ++g_opcNoState; return false; }
    if (state & 0x1000) { ++g_opcNoClock; return false; }
    if (state & 0x400) { ++g_opcNoIk; return false; }
    if (g_opcTracks(tracks, NULL)) { ++g_opcNoTrack; return false; }
    const u8* const rig = *(const u8* const*)(anim + 0x20);
    if (rig && g_opcBoneAt(rig + 0x28, NULL, *g_opcChestKey) != -1) { ++g_opcNoChest; return false; }
    ++g_opcYes;
    return true;
}

// In place of "je 0x93FA79; or [esp+14],8" with the flags of "cmp byte [esp+0F],0". esi = the animation component, edi = its track
// list (not NULL here). eax, ecx, edx and the xmm registers are free at all three targets.
static __declspec(naked) void OpcDecideStub() {
    __asm {
        jne sim
        mov ecx, esi
        mov edx, edi
        call ObjPoseCacheable
        test al, al
        je no
        jmp dword ptr [g_opcToYes]
    no:
        jmp dword ptr [g_opcToNo]
    sim:
        or dword ptr [esp + 0x14], 8
        jmp dword ptr [g_opcToSim]
    }
}

// ---- the instances that may hold buffers (insert: main thread; removal: the destructor's thread) ----
struct OpcInst { u8* inst; const u8* rig; };  // inst NULL = free
static OpcInst g_opcInst[kOpcSlots];
static LONG g_opcLive, g_opcPeak, g_opcMax = 256;
static SRWLOCK g_opcLock = SRWLOCK_INIT;

static inline DWORD OpcHome(const u8* inst) { return ((DWORD)(uintptr_t)inst >> 4) * 0x9E3779B1u >> 20; }

enum OpcKnown { OPC_FULL, OPC_KNOWN, OPC_NEW_RIG };
static OpcKnown OpcKnow(u8* inst) {
    const u8* const rig = *(const u8* const*)(inst + 0x20);
    OpcKnown r = OPC_KNOWN;
    AcquireSRWLockExclusive(&g_opcLock);
    DWORD i = OpcHome(inst);
    while (g_opcInst[i].inst && g_opcInst[i].inst != inst) i = (i + 1) & (kOpcSlots - 1);
    if (g_opcInst[i].inst) {
        if (g_opcInst[i].rig != rig) g_opcInst[i].rig = rig, r = OPC_NEW_RIG;
    } else if (g_opcLive >= g_opcMax) {
        r = OPC_FULL;
    } else {
        g_opcInst[i].inst = inst, g_opcInst[i].rig = rig;
        if (++g_opcLive > g_opcPeak) g_opcPeak = g_opcLive;
    }
    ReleaseSRWLockExclusive(&g_opcLock);
    return r;
}

static void OpcForget(const u8* inst) {
    const DWORD mask = kOpcSlots - 1;
    AcquireSRWLockExclusive(&g_opcLock);
    DWORD i = OpcHome(inst);
    while (g_opcInst[i].inst && g_opcInst[i].inst != inst) i = (i + 1) & mask;
    if (g_opcInst[i].inst) {
        for (DWORD j = (i + 1) & mask; g_opcInst[j].inst; j = (j + 1) & mask) {  // close the gap
            const DWORD home = OpcHome(g_opcInst[j].inst);
            if (((j - home) & mask) >= ((j - i) & mask)) g_opcInst[i] = g_opcInst[j], i = j;
        }
        g_opcInst[i].inst = NULL;
        --g_opcLive;
    }
    ReleaseSRWLockExclusive(&g_opcLock);
}

static void __fastcall OpcDtorHook(u8* inst, void* edx) {
    OpcForget(inst);
    g_opcDtorOrig(inst, edx);
}

// ---- main thread: the reads and stores in 0x9420E0 ----
struct OpcCount { LONG hits, misses, same, pad, tiny, diff; unsigned __int64 cyc; };
static OpcCount g_opcN[2];  // 0 objects, 1 Sims
static LONG g_opcMixed, g_opcFull, g_opcNewRig, g_opcLost, g_opcForeign, g_opcLogged;
static float g_opcWorst[2];
static DWORD g_opcTick, g_opcCalls, g_opcFlagsB;
// the last read that found nothing usable, until its store
enum OpcAct { OPC_STORE, OPC_SKIP, OPC_COMPARE };
static struct { u8* inst; DWORD tick; OpcAct act; int sim; OpcBuf* held; unsigned __int64 t0; } g_opcLast;

static void OpcRelease(OpcBuf* b) {  // as 0x55CFA0
    if (--b->refs) return;
    b->refs = 1;
    ((OpcFreeFn)b->vt[0])(b, NULL, 1);
}

static void OpcLine() {
    const DWORD now = GetTickCount();
    if (now - g_opcTick < 60000u) return;
    g_opcTick = now;
    Log("objpose: %s: object records: %ld may be cached; not: state bit %ld, clock %ld, IK %ld, track %ld, chest %ld, steering %ld",
        g_opcShadow ? "shadow" : "on", g_opcYes, g_opcNoState, g_opcNoClock, g_opcNoIk, g_opcNoTrack, g_opcNoChest, g_opcNoSteer);
    Log("objpose: drawn: objects %ld poses from the cache, %ld evaluated; Sims %ld and %ld; %ld objects hold at most %ld KB (peak %ld, limit %ld, "
        "refused %ld); one record of two not cacheable %ld, new skeleton %ld, other threads %ld",
        g_opcN[0].hits, g_opcN[0].misses, g_opcN[1].hits, g_opcN[1].misses, g_opcLive, g_opcLive * 28, g_opcPeak, g_opcMax, g_opcFull,
        g_opcMixed, g_opcNewRig, g_opcForeign);
    if (!g_opcShadow) return;
    for (int s = 0; s < 2; s++) {
        const OpcCount& c = g_opcN[s];
        Log("objpose: compared, %s: same %ld, only the 4th lane of position/scale differs %ld, below 0.0001 %ld, DIFFERENT %ld (worst %ld/1000000); "
            "%lu K cycles of evaluation repeated%s",
            s ? "Sims (control)" : "objects", c.same, c.pad, c.tiny, c.diff, (LONG)(g_opcWorst[s] < 2000.0f ? g_opcWorst[s] * 1e6f : 2e9f),
            (DWORD)(c.cyc / 1000), s ? "" : " (what Enabled=1 saves)");
    }
    if (g_opcLost) Log("objpose: %ld reads without their store", g_opcLost);
}

static OpcBuf* OpcRead(u8* inst, DWORD tick, DWORD flags) {
    if (__readfsdword(0x24) != g_mainTid) {
        InterlockedIncrement(&g_opcForeign);
        return g_opcGet(inst, NULL, tick);
    }
    if ((++g_opcCalls & 0xFF) == 0) OpcLine();
    if (g_opcLast.held) {
        ++g_opcLost;
        OpcRelease(g_opcLast.held);
        g_opcLast.held = NULL;
    }
    const int sim = (flags & kOpcIsSim) != 0;
    g_opcLast.inst = inst, g_opcLast.tick = tick, g_opcLast.sim = sim, g_opcLast.act = OPC_STORE;
    if (!sim) {
        g_opcLast.act = OPC_SKIP;
        if (!(flags & kOpcCacheable)) { ++g_opcMixed; return NULL; }
        const OpcKnown k = OpcKnow(inst);
        if (k == OPC_FULL) { ++g_opcFull; return NULL; }
        if (k == OPC_NEW_RIG) {
            ++g_opcNewRig;
            g_opcClear(inst, NULL);
        }
        g_opcLast.act = OPC_STORE;
    }
    OpcBuf* const b = g_opcGet(inst, NULL, tick);
    if (!b) { ++g_opcN[sim].misses; return NULL; }
    ++g_opcN[sim].hits;
    if (!g_opcShadow) return b;
    ++b->refs;
    g_opcLast.held = b, g_opcLast.act = OPC_COMPARE;
    g_opcLast.t0 = __rdtsc();
    return NULL;
}

static float OpcGap(float a, float b) {  // how far apart; the same bits (also NaN) = 0
    if (!memcmp(&a, &b, sizeof(a))) return 0.0f;
    const float d = a > b ? a - b : b - a;
    return d >= 0.0f ? d : 1e9f;  // NaN on one side
}

static void OpcCompare(const u8* inst, const OpcBuf* kept, const OpcBuf* fresh, DWORD tick, int sim) {
    OpcCount& c = g_opcN[sim];
    const u8* const rig = *(const u8* const*)(inst + 0x20);
    DWORD bones = rig ? g_opcBones(rig + 0x28, NULL) : 0;
    if (bones > kOpcMaxBones) bones = kOpcMaxBones;
    float worst = 0.0f;
    DWORD at = 0;
    bool pad = false;
    if (memcmp(kept->bone, fresh->bone, bones * 0x30))
        for (DWORD i = 0; i < bones * 12; i++) {
            const float d = OpcGap(kept->bone[i], fresh->bone[i]);
            if (d == 0.0f) continue;
            if (i % 12 == 3 || i % 12 == 11) pad = true;
            else if (d > worst) worst = d, at = i;
        }
    const size_t kw = kept->weights ? (size_t)(kept->weights[1] - kept->weights[0]) : 0;
    const size_t fw = fresh->weights ? (size_t)(fresh->weights[1] - fresh->weights[0]) : 0;
    bool shapes = kw != fw;
    for (size_t i = 0; !shapes && i < kw; i++) {
        const float d = OpcGap(kept->weights[0][i], fresh->weights[0][i]);
        if (d > worst) worst = d, at = 0x10000 + (DWORD)i;
    }
    if (worst > g_opcWorst[sim]) g_opcWorst[sim] = worst;
    if (shapes || worst >= 0.0001f) {
        ++c.diff;
        if (!sim && ++g_opcLogged <= 20)
            Log("objpose DIFFERENT: tick %lu, skeleton %08lX %08lX %08lX %08lX, %lu bones, bone %lu value %lu off by %ld/1000000, shape weights %lu / %lu",
                tick, rig ? *(const DWORD*)(rig + 8) : 0, rig ? *(const DWORD*)(rig + 12) : 0, rig ? *(const DWORD*)(rig + 16) : 0,
                rig ? *(const DWORD*)(rig + 20) : 0, bones, at / 12, at % 12, (LONG)(worst < 2000.0f ? worst * 1e6f : 2e9f), (DWORD)kw, (DWORD)fw);
    } else if (worst > 0.0f) {
        ++c.tiny;
    } else if (pad) {
        ++c.pad;
    } else {
        ++c.same;
    }
}

static void __fastcall OpcPutHook(u8* inst, void* edx, OpcBuf* buf, DWORD tick) {
    if (__readfsdword(0x24) != g_mainTid || g_opcLast.inst != inst || g_opcLast.tick != tick || g_opcLast.act == OPC_STORE) {
        g_opcPut(inst, edx, buf, tick);
        return;
    }
    // no store: the caller's release frees its buffer after use, as without the cache
    g_opcLast.inst = NULL;
    OpcBuf* const held = g_opcLast.held;
    if (!held) return;
    g_opcLast.held = NULL;
    g_opcN[g_opcLast.sim].cyc += __rdtsc() - g_opcLast.t0;
    if (buf) OpcCompare(inst, held, buf, tick, g_opcLast.sim);
    OpcRelease(held);
}

// The record flags are locals of 0x9420E0: first record [esp+1C], second [esp+20]. At the entry of these hooks the return address
// and the tick lie below them, so +8. After the first read [esp+20] holds the first buffer: the second record's flags are kept.
static __declspec(noinline) OpcBuf* __fastcall OpcGetAHook(u8* inst, void*, DWORD tick) {
    const DWORD* const sp = (const DWORD*)_AddressOfReturnAddress();
    const DWORD first = sp[9], second = sp[10];
    if (__readfsdword(0x24) == g_mainTid) g_opcFlagsB = second;
    return OpcRead(inst, tick, first);
}
static __declspec(noinline) OpcBuf* __fastcall OpcGetBHook(u8* inst, void*, DWORD tick) { return OpcRead(inst, tick, g_opcFlagsB); }
static __declspec(noinline) OpcBuf* __fastcall OpcGetOneHook(u8* inst, void*, DWORD tick) {
    const DWORD* const sp = (const DWORD*)_AddressOfReturnAddress();
    return OpcRead(inst, tick, sp[10]);
}

static const CallSite kOpcSites[] = {
    {OPC_STEER, OPC_NODE, (void*)OpcSteerHook},
    {OPC_GET_A, OPC_GET, (void*)OpcGetAHook}, {OPC_GET_B, OPC_GET, (void*)OpcGetBHook}, {OPC_GET_ONE, OPC_GET, (void*)OpcGetOneHook},
    {OPC_PUT_A, OPC_PUT, (void*)OpcPutHook},  {OPC_PUT_B, OPC_PUT, (void*)OpcPutHook},  {OPC_PUT_ONE, OPC_PUT, (void*)OpcPutHook}};

static bool ApplyObjectPoseCache(const wchar_t* ini) {
    const UINT mode = GetPrivateProfileIntW(L"ObjectPoseCache", L"Enabled", 0, ini);
    if (mode != 1 && mode != 2) return false;
    const struct { DWORD at; const u8* bytes; size_t n; } check[] = {
        {OPC_DECIDE_CHECK, kOpcDecideCheck, sizeof(kOpcDecideCheck)}, {OPC_DECIDE, kOpcDecide, sizeof(kOpcDecide)},
        {OPC_YES_CHECK, kOpcYesCheck, sizeof(kOpcYesCheck)},          {OPC_FLAGS_CHECK, kOpcFlagsCheck, sizeof(kOpcFlagsCheck)},
        {OPC_FLAG_ONE_CHECK, kOpcFlagOneCheck, sizeof(kOpcFlagOneCheck)}, {OPC_CLEAR, kOpcClearBytes, sizeof(kOpcClearBytes)},
        {OPC_TRACKS, kOpcTracksBytes, sizeof(kOpcTracksBytes)},       {OPC_BONE_AT, kOpcBoneAtBytes, sizeof(kOpcBoneAtBytes)},
        {OPC_BONES, kOpcBonesBytes, sizeof(kOpcBonesBytes)},          {OPC_DTOR, kOpcDtorBytes, sizeof(kOpcDtorBytes)}};
    for (size_t i = 0; i < sizeof(check) / sizeof(check[0]); i++)
        if (!Matches((const u8*)(uintptr_t)check[i].at, check[i].bytes, check[i].n)) {
            Log("SKIP objpose: bytes at 0x%08lX differ: not installed", check[i].at);
            return false;
        }
    for (size_t i = 0; i < sizeof(kOpcSites) / sizeof(kOpcSites[0]); i++) {
        const u8* const at = (const u8*)(uintptr_t)kOpcSites[i].site;
        if (at[0] != 0xE8 || (DWORD)(uintptr_t)(at + 5) + *(const DWORD*)(at + 1) != kOpcSites[i].target) {
            Log("SKIP objpose: the call at 0x%08lX goes elsewhere: not installed", kOpcSites[i].site);
            return false;
        }
    }
    const UINT most = GetPrivateProfileIntW(L"ObjectPoseCache", L"MaxObjects", 256, ini);
    g_opcMax = most > kOpcMaxObjects ? kOpcMaxObjects : (LONG)most;
    g_opcShadow = mode == 2;
    g_opcTick = GetTickCount();
    // the decision last: until then no object record has the flag, and the other hooks only pass Sims through
    if (!InstallDetour("rig instance destructor (objpose)", OPC_DTOR, kOpcDtorBytes, sizeof(kOpcDtorBytes), (void*)OpcDtorHook, &g_opcDtorOrig)) return false;
    if (!PatchCalls("pose cache reads and stores (objpose)", kOpcSites, sizeof(kOpcSites) / sizeof(kOpcSites[0]))) return true;
    // its trampoline is never run (it would hold a relative jump); the last two bytes stay behind the jmp, nothing jumps to them
    if (!InstallDetour("pose cache decision (objpose)", OPC_DECIDE, kOpcDecide, sizeof(kOpcDecide), (void*)OpcDecideStub)) return true;
    Log("OK   objpose: the game's pose cache for objects too (%s, at most %ld objects)",
        g_opcShadow ? "SHADOW: every pose is evaluated again and compared" : "on", g_opcMax);
    return true;
}
