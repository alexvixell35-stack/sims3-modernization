// pkgwalk.cpp: the hooks against a stand-in manager whose packages switch state, change contents and move in the list.
enum { kPwtDb = 24, kPwtKeys = 32 };
struct PwtData { DWORD vt; DWORD keys; };  // a key set or an index: bit per key
struct PwtDb { union { DWORD vt; u8 raw[0x100]; }; };
static PwtDb g_pwtDb[kPwtDb];
static DWORD g_pwtHas[kPwtDb];  // contents of the packages that are always asked
static PwtData g_pwtData[kPwtDb];
static PwPair g_pwtList[kPwtDb];
static u8 g_pwtMgr[0x80];
static LONG g_pwtAsks, g_pwtLocks;
static LONG g_pwtDropOnAsk = -1;  // the question to this package takes the last one off the list
static DWORD g_pwtSeed;
static DWORD PwtRand(DWORD n) { return (g_pwtSeed = g_pwtSeed * 1664525u + 1013904223u, (g_pwtSeed >> 12) % n); }
static DWORD& PwtField(int i, DWORD at) { return *(DWORD*)(g_pwtDb[i].raw + at); }
static LONG PwtN() { return (LONG)(*(PwPair**)(g_pwtMgr + 0x34) - g_pwtList); }

static LONG __fastcall PwtLock(void*, void*, const DWORD*) { return ++g_pwtLocks; }
static LONG __fastcall PwtUnlock(void*, void*) { assert(g_pwtLocks > 0); return --g_pwtLocks; }
static DWORD __fastcall PwtRegister(u8* m, void*, DWORD add, u8* db, LONG prio) {
    PwPair*& e = *(PwPair**)(m + 0x34);
    PwPair* p = g_pwtList;
    if (add) {
        while (p < e && (LONG)p->prio >= prio) ++p;
        memmove(p + 1, p, (u8*)e - (u8*)p);
        p->db = db, p->prio = (DWORD)prio, ++e;
    } else {
        while (p->db != db) ++p;
        memmove(p, p + 1, (u8*)e - (u8*)(p + 1));
        --e;
    }
    return 1;
}
static u8 __fastcall PwtAsk(u8* db, void*, const DWORD* key, DWORD a, DWORD b, DWORD c, DWORD d, DWORD e) {
    assert(a == 0 && b == 1 && c == 6 && d == 1 && e == 0 && g_pwtLocks == 0);
    ++g_pwtAsks;
    const int i = (int)((PwtDb*)db - g_pwtDb);
    if (i == g_pwtDropOnAsk) g_pwtDropOnAsk = -1, PwRegisterHook(g_pwtMgr, NULL, 0, g_pwtList[PwtN() - 1].db, 0);
    const PwtData* s = *(PwtData**)(db + 0xB0);
    if (!s) s = *(PwtData**)(db + 0x70);
    return (u8)((s ? s->keys : g_pwtHas[i]) >> key[2] & 1);
}
static u8* __fastcall PwtGame(u8* m, void*, const DWORD* key, DWORD* prio) {
    for (PwPair* p = g_pwtList; p < *(PwPair**)(m + 0x34); ++p)
        if (PwtAsk(p->db, NULL, key, 0, 1, 6, 1, 0)) { *prio = p->prio; return p->db; }
    return NULL;
}
static DWORD __fastcall PwtFill(u8* s, void*, DWORD keys) { ((PwtData*)s)->keys = keys; return 0; }
static DWORD __fastcall PwtLoad(u8* s, void*, DWORD keys, DWORD) { ((PwtData*)s)->keys = keys; return 1; }
static DWORD __fastcall PwtIdxLoad(u8* s, void*, DWORD keys, DWORD, DWORD) { ((PwtData*)s)->keys = keys; return 1; }
static DWORD __fastcall PwtEnd(u8* s, void*, DWORD, DWORD) { ((PwtData*)s)->keys = 0; return 0; }
static DWORD __fastcall PwtFree(u8* s, void*) { ((PwtData*)s)->keys = 0; return 0; }
static DWORD PwtSparse() { return PwtRand(4) ? 0 : 1u << PwtRand(kPwtKeys); }

// state 0 = other class, 1 = closed, 2 = open big, 3 = open small
static void PwtState(int i, int state, DWORD keys, const void* otherVt) {
    u8* const d = (u8*)&g_pwtData[i];
    if (PwtField(i, 0xB0)) PwSetEndHook(d, NULL, 0, 0), PwtField(i, 0xB0) = 0;
    if (PwtField(i, 0x70)) PwIdxFreeHook(d, NULL), PwtField(i, 0x70) = 0;
    if (state == 0) { g_pwtDb[i].vt = (DWORD)(uintptr_t)otherVt, g_pwtHas[i] = keys; return; }
    g_pwtDb[i].vt = g_pwShadowVt;
    PwtField(i, 0x14) = 1, PwtField(i, 0xD8) = state != 1, PwtField(i, 0xFC) = state != 2;
    g_pwtData[i].vt = g_pwIndexVt;
    if (state == 1) {
        if (keys & 1) PwSetFillHook(d, NULL, keys); else PwSetLoadHook(d, NULL, keys, 0);
        PwtField(i, 0xB0) = (DWORD)(uintptr_t)d;
    } else {
        PwIdxLoadHook(d, NULL, keys, 0, 0);
        PwtField(i, 0x70) = (DWORD)(uintptr_t)d;
    }
}
static u8* PwtSame(DWORD k) {  // ours against the game's walk
    const DWORD key[4] = {0, 0, k, 7};
    DWORD a = 0xAAAA, b = 0xAAAA;
    u8* const mine = PwWalkHook(g_pwtMgr, NULL, key, &a);
    u8* const game = PwtGame(g_pwtMgr, NULL, key, &b);
    assert(mine == game && a == b && g_pwtLocks == 0);
    return mine;
}
static LONG PwtAsks(DWORD k) {  // questions of one lookup through the hook
    const DWORD key[4] = {0, 0, k, 7};
    DWORD p;
    const LONG was = g_pwtAsks;
    PwWalkHook(g_pwtMgr, NULL, key, &p);
    return g_pwtAsks - was;
}
static void PwtReset(bool shadow) {
    memset(g_pwT, 0, kPwSlots * sizeof(PwEntry));
    memset(g_pwRec, 0, sizeof(g_pwRec));
    memset(&g_pwS, 0, sizeof(g_pwS));
    memset(g_pwtDb, 0, sizeof(g_pwtDb));
    memset(g_pwtMgr, 0, sizeof(g_pwtMgr));
    g_pwRecN = 0, g_pwGen = 0x7FFFFF00, g_pwList = 0, g_pwMgr = NULL, g_pwWrong = 0, g_pwDead = 0, g_pwCalls = 0;  // the counter wraps on the way
    g_pwShadow = shadow;
    *(PwPair**)(g_pwtMgr + 0x30) = *(PwPair**)(g_pwtMgr + 0x34) = g_pwtList;
}

static void TestPkgWalk() {
    const DWORD sShadowVt = g_pwShadowVt, sIndexVt = g_pwIndexVt;
    const PwArg2Fn sClear = g_pwSetClear;
    LONG(__fastcall* const sLock)(void*, void*, const DWORD*) = g_pwLock;
    LONG(__fastcall* const sUnlock)(void*, void*) = g_pwUnlock;
    static void *vtShadow[16], *vtOther[16];
    vtShadow[0x34 / 4] = vtOther[0x34 / 4] = (void*)PwtAsk;
    g_pwShadowVt = (DWORD)(uintptr_t)vtShadow, g_pwIndexVt = 0x1234;
    g_pwLock = PwtLock, g_pwUnlock = PwtUnlock, g_pwSetClear = PwtEnd;
    g_pwWalkOrig = PwtGame, g_pwRegisterOrig = PwtRegister, g_pwSetFillOrig = PwtFill, g_pwSetLoadOrig = PwtLoad;
    g_pwIdxLoadOrig = PwtIdxLoad, g_pwIdxFreeOrig = PwtFree;
    assert(PwSetup());

    // empty list: no answer, priority untouched
    PwtReset(false);
    assert(!PwtSame(3));
    // 0 closed, 1 open big, 2 open small, 3 other class, 4 closed with key 5
    for (int i = 0; i < 5; i++) PwRegisterHook(g_pwtMgr, NULL, 1, (u8*)&g_pwtDb[i], 100 - i), PwtState(i, i == 0 ? 1 : i == 1 ? 2 : i == 2 ? 3 : i == 3 ? 0 : 1, i == 4 ? 1u << 5 : 0, vtOther);
    assert(PwtAsks(5) == 5 && PwtAsks(5) == 5);           // the first walk sees the packages, the second is the first to learn from
    assert(PwtAsks(5) == 3 && PwtSame(5) == (u8*)&g_pwtDb[4]);  // small, other class and the winner are asked
    PwtAsks(6);
    assert(PwtAsks(6) == 2 && !PwtSame(6));               // nowhere: the winner rule does not apply
    PwSetFillHook((u8*)&g_pwtData[0], NULL, 1u << 5);     // new contents in place, same address
    assert(PwtSame(5) == (u8*)&g_pwtDb[0] && PwtSame(6) == NULL);
    PwIdxLoadHook((u8*)&g_pwtData[1], NULL, 1u << 6, 0, 0);
    assert(PwtSame(6) == (u8*)&g_pwtDb[1]);
    g_pwtHas[3] = 1u << 9;                                // no hook sees this: the class is always asked
    assert(PwtSame(9) == (u8*)&g_pwtDb[3]);
    PwtField(1, 0x14) = 2;                                // not readable: asked
    PwtAsks(7), PwtAsks(7);
    assert(PwtAsks(7) == 3);
    // the list changes while a package is asked: the game's walk answers
    PwtAsks(8);
    g_pwtDropOnAsk = 2;
    assert(PwtSame(8) == NULL && g_pwS.handed == 1 && PwtN() == 4);
    // key 11 nowhere in 4 packages; then one that has it comes back to a position whose record still fits it
    PwtAsks(11), PwtAsks(11);
    PwtState(4, 1, 1u << 11, vtOther);
    PwRegisterHook(g_pwtMgr, NULL, 1, (u8*)&g_pwtDb[4], 96);
    PwtAsks(12);  // records position 4
    PwRegisterHook(g_pwtMgr, NULL, 0, (u8*)&g_pwtDb[4], 0);
    PwtAsks(11), PwtAsks(11);
    PwRegisterHook(g_pwtMgr, NULL, 1, (u8*)&g_pwtDb[4], 96);
    assert(PwtSame(11) == (u8*)&g_pwtDb[4]);
    PwRegisterHook(g_pwtMgr, NULL, 0, (u8*)&g_pwtDb[4], 0);
    // another manager is never remembered
    g_pwMgr = g_pwtMgr + 4;
    assert(PwtSame(9) == (u8*)&g_pwtDb[3] && g_pwS.handed == 2);

    for (int mode = 1; mode <= 2; mode++) {  // random life, more than 1024 lookups so that the built-in check runs too
        PwtReset(mode == 2);
        g_pwtSeed = 77 + (DWORD)mode;
        bool in[kPwtDb];
        for (int i = 0; i < kPwtDb; i++) PwtState(i, (int)PwtRand(4), PwtSparse(), vtOther), PwRegisterHook(g_pwtMgr, NULL, 1, (u8*)&g_pwtDb[i], (LONG)PwtRand(6)), in[i] = true;
        for (int step = 0; step < 30000; step++) {
            if (PwtRand(12) == 0) {
                const int i = (int)PwtRand(kPwtDb);
                if (PwtRand(3) == 0) PwRegisterHook(g_pwtMgr, NULL, !in[i], (u8*)&g_pwtDb[i], (LONG)PwtRand(6)), in[i] = !in[i];
                else if (!in[i] || g_pwtDb[i].vt == g_pwShadowVt) PwtState(i, in[i] ? 1 + (int)PwtRand(3) : (int)PwtRand(4), PwtSparse(), vtOther);  // the class changes off the list only
                else g_pwtHas[i] = PwtSparse();
            }
            PwtSame(PwtRand(kPwtKeys));
        }
        assert(!g_pwWrong && !g_pwDead && !g_pwS.handed && g_pwS.skipClosed && g_pwS.skipOpen && g_pwS.checks);
    }
    // a change that no hook reports is found: shadow counts it, "on" switches itself off
    for (int mode = 1; mode <= 2; mode++) {
        PwtReset(mode == 2);
        PwRegisterHook(g_pwtMgr, NULL, 1, (u8*)&g_pwtDb[0], 1);
        PwtState(0, 1, 0, vtOther);
        PwtAsks(4), PwtAsks(4), PwtAsks(4);
        g_pwtData[0].keys = 1u << 4;
        g_pwCalls = mode == 2 ? 0 : kPwCheckEvery - 1;
        assert(PwtSame(4) == (u8*)&g_pwtDb[0] && g_pwWrong == 1 && g_pwDead == (mode == 1 ? 1 : 0));
    }
    g_pwDead = 0, g_pwShadow = false;
    g_pwShadowVt = sShadowVt, g_pwIndexVt = sIndexVt, g_pwSetClear = sClear, g_pwLock = sLock, g_pwUnlock = sUnlock;
    g_pwWalkOrig = NULL, g_pwRegisterOrig = NULL, g_pwSetFillOrig = NULL, g_pwSetLoadOrig = NULL, g_pwIdxLoadOrig = NULL, g_pwIdxFreeOrig = NULL;
    memset(g_pwRec, 0, sizeof(g_pwRec)), g_pwRecN = 0, g_pwMgr = NULL;
}
