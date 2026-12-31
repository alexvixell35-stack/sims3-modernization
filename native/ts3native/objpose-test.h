// objpose.cpp: decision stub, reads and stores against a copy of the game's two slots, comparison, instance table.
struct OpcTInst { DWORD head[4]; struct { OpcBuf* buf; DWORD tick; } slot[2]; u8* rig; DWORD rest[7]; };  // the game's rig instance
static LONG g_opcTFreed, g_opcTClears, g_opcTDtors;
static DWORD g_opcTBones;
static int g_opcTChest;
static bool g_opcTTrackNo;

static void* __fastcall OpcTFree(OpcBuf* b, void*, DWORD) { ++g_opcTFreed; free(b); return NULL; }
static void* g_opcTVt[1] = {(void*)OpcTFree};
static OpcBuf* OpcTNew(float v) {  // one reference, the caller's
    OpcBuf* const b = (OpcBuf*)calloc(1, sizeof(OpcBuf));
    b->vt = g_opcTVt, b->refs = 1;
    for (int i = 0; i < kOpcMaxBones * 12; i++) b->bone[i] = v + (float)i;
    return b;
}
static OpcBuf* __fastcall OpcTGet(u8* p, void*, DWORD tick) {
    OpcTInst* const o = (OpcTInst*)p;
    for (int i = 0; i < 2; i++) {
        if (tick > o->slot[i].tick + 2) {
            if (o->slot[i].buf) OpcRelease(o->slot[i].buf);
            o->slot[i].buf = NULL, o->slot[i].tick = 0;
        }
        if (o->slot[i].tick == tick) return o->slot[i].buf;
    }
    return NULL;
}
static void __fastcall OpcTPut(u8* p, void*, OpcBuf* b, DWORD tick) {
    OpcTInst* const o = (OpcTInst*)p;
    const int i = o->slot[1].tick <= o->slot[0].tick;
    if (o->slot[i].buf) OpcRelease(o->slot[i].buf);
    ++b->refs;
    o->slot[i].buf = b, o->slot[i].tick = tick;
}
static void __fastcall OpcTClear(u8* p, void*) {
    OpcTInst* const o = (OpcTInst*)p;
    ++g_opcTClears;
    for (int i = 0; i < 2; i++) {
        if (o->slot[i].buf) OpcRelease(o->slot[i].buf);
        o->slot[i].buf = NULL, o->slot[i].tick = 0;
    }
}
static void __fastcall OpcTDtor(u8*, void*) { ++g_opcTDtors; }
static bool __fastcall OpcTTracks(void*, void*) { return g_opcTTrackNo; }
static int __fastcall OpcTBoneAt(const u8*, void*, DWORD key) { assert(key == 0xCE57); return g_opcTChest; }
static DWORD __fastcall OpcTBoneCount(const u8*, void*) { return g_opcTBones; }

// the frame of 0x93F920 around the decision; returns [esp+14] | way << 8 (1 Sim, 2 cacheable, 3 not)
static __declspec(naked) void OpcTWayEnd() {
    __asm {
        or eax, [esp + 0x14]
        add esp, 0x20
        pop edi
        pop esi
        ret
    }
}
static __declspec(naked) void OpcTWaySim() { __asm { mov eax, 0x100 } __asm { jmp OpcTWayEnd } }
static __declspec(naked) void OpcTWayYes() { __asm { mov eax, 0x200 } __asm { jmp OpcTWayEnd } }
static __declspec(naked) void OpcTWayNo() { __asm { mov eax, 0x300 } __asm { jmp OpcTWayEnd } }
static __declspec(naked) DWORD __cdecl OpcTDecide(const u8*, void*, DWORD) {
    __asm {
        push esi
        push edi
        sub esp, 0x20
        mov esi, [esp + 0x2C]
        mov edi, [esp + 0x30]
        mov eax, [esp + 0x34]
        mov byte ptr [esp + 0xF], al
        mov dword ptr [esp + 0x14], 1
        cmp byte ptr [esp + 0xF], 0
        jmp OpcDecideStub
    }
}

// the frame of 0x9420E0 around a read: hook, instance, tick, flags of the first and the second record
static __declspec(naked) OpcBuf* __cdecl OpcTRead(void*, u8*, DWORD, DWORD, DWORD) {
    __asm {
        push ebx
        sub esp, 0x40
        mov ebx, [esp + 0x48]
        mov ecx, [esp + 0x4C]
        mov edx, [esp + 0x54]
        mov [esp + 0x1C], edx
        mov edx, [esp + 0x58]
        mov [esp + 0x20], edx
        mov eax, [esp + 0x50]
        push eax
        call ebx
        add esp, 0x40
        pop ebx
        ret
    }
}

// one record as 0x9420E0 handles it: from the slots, or evaluated (value v) and stored. True = evaluated.
static bool OpcTDraw(void* hook, OpcTInst& o, DWORD tick, DWORD f1, DWORD f2, float v) {
    if (OpcTRead(hook, (u8*)&o, tick, f1, f2)) return false;
    OpcBuf* const b = OpcTNew(v);
    OpcPutHook((u8*)&o, NULL, b, tick);
    OpcRelease(b);
    return true;
}

static void* __fastcall OpcTNode(void* tree, void*, DWORD id) { return id == 0x73BB514 ? (char*)tree + 1 : NULL; }

static void TestObjectPoseCache() {
    static_assert(offsetof(OpcBuf, bone) == 0x10 && offsetof(OpcBuf, weights) == 0x3850, "the game's pose buffer");
    static_assert(offsetof(OpcTInst, slot) == 0x10 && offsetof(OpcTInst, rig) == 0x20, "the game's rig instance");
    const DWORD savedMain = g_mainTid, key = 0xCE57, sim = g_opcToSim, yes = g_opcToYes, no = g_opcToNo;
    const DWORD* const savedKey = g_opcChestKey;
    const LONG savedMax = g_opcMax;
    g_mainTid = GetCurrentThreadId();
    g_opcGet = OpcTGet, g_opcPut = OpcTPut, g_opcClear = OpcTClear, g_opcDtorOrig = OpcTDtor;
    g_opcTracks = OpcTTracks, g_opcBoneAt = OpcTBoneAt, g_opcBones = OpcTBoneCount, g_opcChestKey = &key;
    g_opcTick = GetTickCount();
    void* const readA = (void*)OpcGetAHook;
    void* const readB = (void*)OpcGetBHook;
    void* const readOne = (void*)OpcGetOneHook;

    // decision
    g_opcToSim = (DWORD)(uintptr_t)OpcTWaySim, g_opcToYes = (DWORD)(uintptr_t)OpcTWayYes, g_opcToNo = (DWORD)(uintptr_t)OpcTWayNo;
    static u8 rig[2][0x100];
    DWORD anim[16] = {0};
    const u8* const a = (const u8*)anim;
    g_opcTChest = -1, g_opcTTrackNo = false;
    assert(OpcTDecide(a, anim, 0) == 0x201);      // object without a skeleton
    anim[8] = (DWORD)(uintptr_t)rig[0];
    assert(OpcTDecide(a, anim, 0) == 0x201);
    assert(OpcTDecide(a, anim, 1) == 0x109);      // Sim: flag 8 and EA's way on
    static const DWORD kNo[] = {0x80000000u, 0x1000, 0x400};
    for (int i = 0; i < 3; i++) {
        anim[11] = kNo[i];
        assert(OpcTDecide(a, anim, 0) == 0x301 && OpcTDecide(a, anim, 1) == 0x109);
    }
    anim[11] = 0x7FFFEBFF;                       // every other bit
    assert(OpcTDecide(a, anim, 0) == 0x201);
    g_opcTChest = 0;
    assert(OpcTDecide(a, anim, 0) == 0x301);
    g_opcTChest = -1, g_opcTTrackNo = true;
    assert(OpcTDecide(a, anim, 0) == 0x301);
    g_opcTTrackNo = false;
    static char tree;
    const OpcNodeFn savedNode = g_opcNode;
    g_opcNode = OpcTNode;
    assert(OpcSteerHook(&tree, NULL, 0x73BB514) == &tree + 1);  // a steering node: this object is refused, the next one not
    g_opcNode = savedNode;
    assert(OpcTDecide(a, anim, 0) == 0x301 && g_opcNoSteer == 1 && g_opcYes == 3);
    assert(OpcTDecide(a, anim, 0) == 0x201 && g_opcYes == 4);
    g_opcYes = 3;
    assert(g_opcYes == 3 && g_opcNoState == 1 && g_opcNoClock == 1 && g_opcNoIk == 1 && g_opcNoChest == 1 && g_opcNoTrack == 1);

    // on: the second frame of a tick takes both poses from the slots
    static OpcTInst o, o2;
    o.rig = rig[0], o2.rig = rig[0];
    g_opcTBones = 5, g_opcTFreed = 0, g_opcShadow = false, g_opcMax = 1;
    assert(OpcTDraw(readA, o, 10, 2, 2, 1) && OpcTDraw(readB, o, 11, 2, 0, 2));  // B's flags are those seen at A
    assert(!OpcTDraw(readA, o, 10, 2, 2, 1) && !OpcTDraw(readB, o, 11, 0, 0, 2) && !OpcTDraw(readOne, o, 11, 0, 2, 2));
    assert(g_opcN[0].hits == 3 && g_opcN[0].misses == 2 && g_opcLive == 1 && g_opcTFreed == 0);
    // one record of two not cacheable: always evaluated, never stored, the good one stays
    assert(OpcTDraw(readA, o, 11, 0, 2, 9) && OpcTDraw(readA, o, 11, 0, 2, 9) && g_opcMixed == 2 && g_opcTFreed == 2);
    assert(!OpcTDraw(readA, o, 11, 2, 0, 2) && OpcTDraw(readB, o, 12, 2, 2, 9) && o.slot[0].tick == 11 && o.slot[1].tick == 10);
    // another skeleton: the slots are cleared
    o.rig = rig[1];
    assert(OpcTDraw(readOne, o, 11, 0, 2, 3) && g_opcNewRig == 1 && g_opcTClears == 1 && !OpcTDraw(readOne, o, 11, 0, 2, 3));
    // limit reached: a second object is evaluated on each frame and stores nothing; a Sim is never refused
    assert(OpcTDraw(readOne, o2, 5, 0, 2, 1) && OpcTDraw(readOne, o2, 5, 0, 2, 1) && g_opcFull == 2 && !o2.slot[0].buf && !o2.slot[1].buf);
    assert(OpcTDraw(readOne, o2, 5, 0, 10, 1) && !OpcTDraw(readOne, o2, 5, 0, 10, 1) && g_opcN[1].hits == 1 && g_opcLive == 1);
    // EA's rule for a Sim with one cacheable record of two is left alone
    assert(OpcTDraw(readA, o2, 6, 8, 10, 1) && !OpcTDraw(readA, o2, 6, 8, 10, 1));
    // the destructor makes room
    OpcDtorHook((u8*)&o, NULL);
    assert(g_opcTDtors == 1 && g_opcLive == 0);
    OpcTClear((u8*)&o, NULL), OpcTClear((u8*)&o2, NULL);
    assert(OpcTDraw(readOne, o2, 5, 0, 2, 1) && g_opcLive == 1);
    OpcTClear((u8*)&o2, NULL);

    // shadow: evaluated on every frame, compared, one slot per tick, nothing leaks
    g_opcShadow = true, g_opcMax = 4;
    memset(g_opcN, 0, sizeof(g_opcN));
    g_opcTFreed = 0;
    assert(OpcTDraw(readOne, o, 20, 0, 2, 1) && OpcTDraw(readOne, o, 20, 0, 2, 1));
    assert(g_opcN[0].same == 1 && g_opcTFreed == 1 && o.slot[1].buf && o.slot[1].buf->refs == 1 && !o.slot[0].buf);
    assert(OpcTDraw(readOne, o, 20, 0, 2, 2) && g_opcN[0].diff == 1 && g_opcWorst[0] == 1.0f && !g_opcLast.held);
    OpcBuf* const kept = OpcTGet((u8*)&o, NULL, 20);
    kept->bone[60] += 5;  // behind the 5 bones: not looked at
    assert(OpcTDraw(readOne, o, 20, 0, 2, 1) && g_opcN[0].same == 2);
    kept->bone[3] += 1, kept->bone[11] += 1;
    assert(OpcTDraw(readOne, o, 20, 0, 2, 1) && g_opcN[0].pad == 1);
    kept->bone[0] = 1.00001f;
    assert(OpcTDraw(readOne, o, 20, 0, 2, 1) && g_opcN[0].tiny == 1);
    float w[2] = {0.5f, 0.25f};
    float* wv[2] = {w, w + 2};
    kept->weights = wv;
    assert(OpcTDraw(readOne, o, 20, 0, 2, 1) && g_opcN[0].diff == 2);  // weights on one side only
    kept->weights = NULL;
    // a read without its store is given back at the next read
    assert(!OpcTRead(readOne, (u8*)&o, 20, 0, 2) && kept->refs == 2 && !OpcTRead(readOne, (u8*)&o, 20, 0, 2) && kept->refs == 2 && g_opcLost == 1);
    assert(!OpcTRead(readOne, (u8*)&o2, 90, 0, 2) && kept->refs == 1 && g_opcLost == 2);
    // the slots are cleared while the pose is held: freed after the comparison
    assert(!OpcTRead(readOne, (u8*)&o, 20, 0, 2));
    OpcTClear((u8*)&o, NULL);
    const LONG freed = g_opcTFreed;
    OpcBuf* const late = OpcTNew(1);
    OpcPutHook((u8*)&o, NULL, late, 20);
    assert(g_opcTFreed == freed + 1);
    OpcRelease(late);
    // another thread: the game alone
    g_mainTid = GetCurrentThreadId() + 1;
    assert(OpcTDraw(readOne, o, 30, 0, 2, 1) && !OpcTDraw(readOne, o, 30, 0, 2, 1) && g_opcForeign == 2);
    g_mainTid = GetCurrentThreadId();
    OpcTClear((u8*)&o, NULL);
    OpcLine();

    // instance table: many, in and out
    static OpcTInst many[kOpcMaxObjects];
    memset(g_opcInst, 0, sizeof(g_opcInst));
    g_opcLive = 0, g_opcMax = kOpcMaxObjects;
    for (int i = 0; i < kOpcMaxObjects; i++) assert(OpcKnow((u8*)&many[i]) == OPC_KNOWN);
    assert(g_opcLive == kOpcMaxObjects && OpcKnow((u8*)&o) == OPC_FULL);
    for (int i = 0; i < kOpcMaxObjects; i += 3) OpcForget((const u8*)&many[i]);
    OpcForget((const u8*)&o);  // never known
    LONG left = g_opcLive;
    for (int i = 0; i < kOpcMaxObjects; i++)
        if (i % 3) assert(OpcKnow((u8*)&many[i]) == OPC_KNOWN && g_opcLive == left);  // still found
    for (int i = 0; i < kOpcMaxObjects; i++) OpcForget((const u8*)&many[i]);
    assert(g_opcLive == 0);
    for (int i = 0; i < kOpcSlots; i++) assert(!g_opcInst[i].inst);

    memset(g_opcN, 0, sizeof(g_opcN));
    memset(&g_opcLast, 0, sizeof(g_opcLast));
    g_opcYes = g_opcNoState = g_opcNoClock = g_opcNoIk = g_opcNoChest = g_opcNoTrack = g_opcNoSteer = 0;
    g_opcMixed = g_opcFull = g_opcNewRig = g_opcLost = g_opcForeign = g_opcLogged = g_opcPeak = 0;
    g_opcWorst[0] = g_opcWorst[1] = 0.0f;
    g_opcShadow = false, g_opcMax = savedMax, g_opcChestKey = savedKey, g_mainTid = savedMain;
    g_opcToSim = sim, g_opcToYes = yes, g_opcToNo = no;
}
