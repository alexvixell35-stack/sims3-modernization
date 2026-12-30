// TestClCarry (docs/1001 [Clouded] CarrySave pure part, clouded-carry.inl). Included by clouded-test.h.
static void TcPut(u8* r, int o, int v) { ClCarryWr(r + o, v); }
static void TcPut64(u8* r, int o, ClU64 v) { ClCarryWr(r + o, (int)(DWORD)v), ClCarryWr(r + o + 4, (int)(DWORD)(v >> 32)); }
// a lot record in the layout of real saves (docs/51 V-827-11). One object: header {id, 0xA, nComp types, 3 u16}, filler, script part
// {6, len, class name, u8, script idx, stack idx} when name != NULL, filler; returns the end
static const DWORD kTcPlain = 0x54cb7ebb;  // a known component type that is not the script
static int TcObj(u8* r, int o, ClU64 id, const char* name, int idx, int stack, bool script = true) {
    TcPut64(r, o, id), TcPut(r, o + 8, 0xA), TcPut(r, o + 12, 2), TcPut(r, o + 16, (int)kTcPlain), TcPut(r, o + 20, script ? CL_CARRY_SCRIPT_TYPE : (int)0xc602cd31);
    memset(r + o + 24, 0, 6), o += 30;
    memset(r + o, 0x11, 3), o += 3;
    if (name) {
        const int len = (int)strlen(name);
        TcPut(r, o, 6), TcPut(r, o + 4, len), memcpy(r + o + 8, name, len), r[o + 8 + len] = 1, o += 9 + len;
        TcPut(r, o, idx), TcPut(r, o + 4, stack), o += 8;
    }
    memset(r + o, 0x33, 5);
    return o + 5;
}
// head with one key in the first table: group index at 52, section span at 56, count at 60, objects from 64
enum { TC_GROUP = 4 + 4 + 8 + 12 + 4 + 16 + 8, TC_OBJS = TC_GROUP + 12 };
static int TcHead(u8* r, int group) {
    memset(r, 0x44, TC_OBJS);
    TcPut(r, 0, 20), TcPut(r, 4, 1), TcPut(r, 12, 1), TcPut(r, 28, 0);
    TcPut(r, TC_GROUP - 8, 0), TcPut(r, TC_GROUP - 4, 0), TcPut(r, TC_GROUP, group);
    return TC_OBJS;
}
static DWORD TcTail(u8* r, int e, int count) {  // span, count, two shared sections; the record's size
    TcPut(r, TC_GROUP + 4, e - (TC_GROUP + 8)), TcPut(r, TC_GROUP + 8, count);
    TcPut(r, e, 0x00020101), TcPut(r, e + 4, 0x77), TcPut(r, e + 8, 3), memset(r + e + 12, 0x66, 3), TcPut(r, e + 15, 0x78), TcPut(r, e + 19, 0);
    return (DWORD)e + 23;
}
static void TestClCarryBuild() {
    static u8 rec[1024], keep[1024];
    static ClCarryTab t;
    int e = TcHead(rec, 9);
    const int o1 = e;
    e = TcObj(rec, e, 0x5555666677778888ull, "Sims3.A", 4, 2);
    const int o2 = e;
    e = TcObj(rec, e, 0x1111222233334444ull, NULL, 0, 0, false);  // no script component: no script part, no entry
    const int o3 = e;
    e = TcObj(rec, e, 0x1111222233335555ull, "", -1, -1);         // its script was gone at the save: both -1, no entry
    const int o4 = e;
    e = TcObj(rec, e, 0x1111222233336666ull, "Sims3.B+C`1", 5, 7);
    const DWORD size = TcTail(rec, e, 4);
    memcpy(keep, rec, sizeof rec);
    assert(ClCarryBuild(rec, size, &t) == 0 && t.n == 2 && t.groupOff == TC_GROUP && ClCarryRd(rec + t.groupOff) == 9);
    assert(ClCarryRd(rec + t.off[0]) == 4 && ClCarryRd(rec + t.off[0] + 4) == 2 && ClCarryRd(rec + t.off[1]) == 5 && ClCarryRd(rec + t.off[1] + 4) == 7);
    assert(t.nameLen[0] == 7 && t.nameLen[1] == 11 && ClCarryNameHash(rec, &t, 0) != ClCarryNameHash(rec, &t, 1));
    {   // FNV-1a of "a" is a published value; managed (CloudedCarryCore.NameHash) tests the same one
        static ClCarryTab ta;
        u8 one[3] = {'a', 0, 0};
        ta.off[0] = 2, ta.nameLen[0] = 1, ta.n = 1;
        assert((DWORD)ClCarryNameHash(one, &ta, 0) == 0xE40C292Cu);
    }
    {   // built table feeds the patch; the -1 object keeps its -1s; both stack fields get the shared entry
        const int o[2] = {4, 5}, nw[2] = {40, 50};
        assert(ClCarryPatch(rec, size, &t, 70, 3, o, nw, 2) == 0 && ClCarryRd(rec + TC_GROUP) == 70);
        assert(ClCarryRd(rec + t.off[0]) == 40 && ClCarryRd(rec + t.off[1]) == 50 && ClCarryRd(rec + t.off[0] + 4) == 3 && ClCarryRd(rec + t.off[1] + 4) == 3);
        int diff = 0;
        for (DWORD i = 0; i < size; i++) diff += rec[i] != keep[i];
        assert(diff == 1 + 4);  // one byte in each changed field: group, two scripts, two stacks
        assert(!memcmp(rec + o3, keep + o3, o4 - o3));
        memcpy(rec, keep, sizeof rec);
    }
#define TC_BAD(edit, rc) (edit, assert(ClCarryBuild(rec, size, &t) == (rc)), memcpy(rec, keep, sizeof rec))
    TC_BAD(TcPut(rec, TC_GROUP + 8, 3), -3), TC_BAD(TcPut(rec, TC_GROUP + 8, 5), -3);       // count and headers differ
    TC_BAD(TcPut(rec, o2 + 8, 0xB), -3);                                                       // a header not recognised
    TC_BAD(TcPut(rec, o2 + 16, 0x12345678), -3);                                               // a component type never seen
    TC_BAD(TcPut(rec, o1 + 8, 0xB), -3);                                                       // the first object does not start the section
    TC_BAD(TcPut(rec, o2 + 12, 17), -3), TC_BAD(TcPut(rec, o2 + 12, 0), -3);
    TC_BAD(TcPut(rec, o1 + 33, 7), -4);                                                        // script component, its script part missing
    TC_BAD(TcPut(rec, o1 + 16, CL_CARRY_SCRIPT_TYPE), -4);                                     // script type twice
    TC_BAD((TcPut(rec, o1 + 33 + 24, 6), TcPut(rec, o4 + 8, 0xA)), 0);                         // a lone 6 in the filler is no script part
    TC_BAD(rec[o1 + 33 + 8] = ' ', -4);                                                        // class name not printable
    TC_BAD(TcPut(rec, o3 + 33 + 9, 8), -4);                                                    // empty name with an index: not recognised
    TC_BAD(TcPut(rec, 0, 19), -2), TC_BAD(TcPut(rec, 4, 0x7FFFFFFF), -2), TC_BAD(TcPut(rec, 12, -1), -2);
    TC_BAD(TcPut(rec, TC_GROUP - 8, 1), -2), TC_BAD(TcPut(rec, TC_GROUP - 4, 1), -2);          // an embedded script stream
    TC_BAD(TcPut(rec, TC_GROUP + 4, 0x7FFFFFFF), -2), TC_BAD(TcPut(rec, TC_GROUP + 4, 3), -2);
    TC_BAD(rec[e] = 2, -5), TC_BAD(TcPut(rec, e + 8, 4), -5), TC_BAD(rec[e + 2] = 3, -5), TC_BAD(rec[e + 2] = 1, -5);
#undef TC_BAD
    assert(ClCarryBuild(rec, size - 1, &t) == -5 && ClCarryBuild(rec, size + 1, &t) == -5 && ClCarryBuild(rec, 7, &t) == -2);
    assert(ClCarryBuild(NULL, size, &t) == -1 && ClCarryBuild(rec, size, NULL) == -1);
    {   // two script parts in one scripted object: refused
        static u8 r2[512];
        int x = TcHead(r2, 1);
        x = TcObj(r2, x, 1, "Sims3.A", 4, 2);
        x -= 5, TcPut(r2, x, 6), TcPut(r2, x + 4, 1), r2[x + 8] = 'A', r2[x + 9] = 1, TcPut(r2, x + 10, 5), TcPut(r2, x + 14, 1), x += 18;
        assert(ClCarryBuild(r2, TcTail(r2, x, 1), &t) == -4);
        x = TcHead(r2, 1);
        assert(ClCarryBuild(r2, TcTail(r2, x, 0), &t) == -6);                                  // no objects
        x = TcObj(r2, x, 1, NULL, 0, 0, false);
        assert(ClCarryBuild(r2, TcTail(r2, x, 1), &t) == -6);                                  // nothing scripted
    }
    // key table: handles out of order map back by handle; twice / out of range refused
    static u8 kt[128];
    static DWORD keys[16];
    memset(kt, 0, sizeof kt), kt[0] = 3, kt[2] = 1, TcPut(kt, 3, 2);
    TcPut(kt, 7, 0xAA), TcPut(kt, 11, 0xBB), TcPut(kt, 15, 0xC1), TcPut(kt, 19, 0xC2), kt[23] = 1;
    TcPut(kt, 25, 0xDD), TcPut(kt, 29, 0xEE), TcPut(kt, 33, 0xF1), TcPut(kt, 37, 0xF2), kt[41] = 0;
    TcPut(kt, 43, 1), kt[47] = 0;
    assert(ClCarryKeys(kt, 49, keys, 4) == 2 && keys[0] == 0xDD && keys[3] == 0xF2 && keys[4] == 0xAA && keys[7] == 0xC2);
    {   // the m-list marks local handles (I-827-4); an entry out of range refused
        u8 loc[4] = {9, 9, 9, 9};
        assert(ClCarryKeys(kt, 49, keys, 4, loc) == 2 && loc[0] == 1 && loc[1] == 0 && loc[2] == 9);
        kt[47] = 1, assert(ClCarryKeys(kt, 49, keys, 4, loc) == 2 && loc[0] == 0 && loc[1] == 1);
        kt[47] = 2, assert(ClCarryKeys(kt, 49, keys, 4, loc) == -3 && ClCarryKeys(kt, 49, keys, 4) == 2), kt[47] = 0;
    }
    assert(ClCarryKeys(kt, 48, keys, 4) == -2 && ClCarryKeys(kt, 49, keys, 1) == -1);
    kt[41] = 1, assert(ClCarryKeys(kt, 49, keys, 4) == -3);
    kt[41] = 2, assert(ClCarryKeys(kt, 49, keys, 4) == -3), kt[41] = 0;
    kt[0] = 2, assert(ClCarryKeys(kt, 49, keys, 4) == -1), kt[0] = 3;
    // resource from a package: stored plain, missing, too big for the buffer
    static u8 pk[256], outb[16];
    memset(pk, 0, sizeof pk), memcpy(pk, "DBPF", 4);
    DWORD* dw = (DWORD*)pk;
    dw[1] = 2, dw[9] = 1, dw[16] = 120;
    memcpy(pk + 100, "HELLOWORLD", 10);
    DWORD* q = (DWORD*)(pk + 120);
    q[0] = 0, q[1] = CL_T_OBJECTS, q[2] = 0, q[3] = 0, q[4] = 0x31, q[5] = 100, q[6] = 10 | 0x80000000, q[7] = 10, q[8] = 0x10000;
    dw[11] = 36;
    assert(ClCarryRes(pk, 156, CL_T_OBJECTS, 0x31, outb, 16) == 10 && !memcmp(outb, "HELLOWORLD", 10));
    assert(ClCarryRes(pk, 156, CL_T_OBJECTS, 0x32, outb, 16) == -1 && ClCarryRes(pk, 156, CL_T_OBJECTS, 0x31, outb, 9) == -2);
    q[8] = 0x10005, assert(ClCarryRes(pk, 156, CL_T_OBJECTS, 0x31, outb, 16) == -3);   // unknown packing
    q[8] = 0x1FFFF, assert(ClCarryRes(pk, 156, CL_T_OBJECTS, 0x31, outb, 16) == -3);   // RefPack flag on plain bytes
}
static void TestClCarryWriter() {
    // the thunk's plan: not marked = EA's write; a failure after the pick (or no record) = EA's write and the save marked failed
    assert(ClCarryWritePlan(false, true, true, 0) == 1 && ClCarryWritePlan(true, false, true, 0) == 2 && ClCarryWritePlan(true, true, true, 0) == 0);
    assert(ClCarryWritePlan(true, true, false, 0) == 2 && ClCarryWritePlan(true, true, true, -5) == 2 && ClCarryWritePlan(false, false, false, -1) == 1);
    // docs/1001 §10: EA's raw write failure (keys fine, ok = 0) is its own case (2), never our break (1); a key or fault break is ours
    assert(ClCarryWriteEnd(true, true) == 0 && ClCarryWriteEnd(true, false) == 2 && ClCarryWriteEnd(false, true) == 1 && ClCarryWriteEnd(false, false) == 1);
    {   // ops 7 / 8 on a lot: old indexes, the group, the end mark; new indexes set by object or 0x7FFFFFFF (group), negatives refused
        ClCarryLot c;
        int idx[4] = {300, -1, 0, 0};
        memset(&c, 0, sizeof c), c.tab.n = 2, c.oldIdx = idx, c.newIdx = idx + 2, c.oldGroup = 7, c.newGroup = -1;
        assert(ClCarryOld(&c, 0, false) == 300 && ClCarryOld(&c, 1, false) == -1 && ClCarryOld(&c, 2, false) == CL_CARRY_END && ClCarryOld(&c, -1, false) == CL_CARRY_END);
        c.newStack = -1, assert(ClCarrySetNew(&c, 0x7FFFFFFE, 4) == 1 && c.newStack == 4 && ClCarryStack(NULL, 0) == CL_CARRY_END && ClCarryStack(&c, 2) == CL_CARRY_END && ClCarryClass(&c, -1) == 0);
        assert(ClCarryOld(&c, 5, true) == 7 && ClCarryOld(NULL, 0, false) == CL_CARRY_END);
        assert(ClCarrySetNew(&c, 1, 0) == 1 && idx[3] == 0 && ClCarrySetNew(&c, 0x7FFFFFFF, 0) == 1 && c.newGroup == 0);
        assert(ClCarrySetNew(&c, 2, 5) == 0 && ClCarrySetNew(&c, 0, -1) == 0 && ClCarrySetNew(NULL, 0, 1) == 0 && idx[2] == 0);
    }
    {   // the emitter handle: a MonoMethod whose name (+0x10) is exactly CarryEmit
        static const char nm[] = "CarryEmit", other[] = "CarryEmitX";
        DWORD m[5] = {0, 0, 0, 0, (DWORD)(uintptr_t)nm};
        assert(ClCarryMethodIs((DWORD)(uintptr_t)m, "CarryEmit") && !ClCarryMethodIs(0, "CarryEmit"));
        m[4] = (DWORD)(uintptr_t)other, assert(!ClCarryMethodIs((DWORD)(uintptr_t)m, "CarryEmit"));
        m[4] = 0, assert(!ClCarryMethodIs((DWORD)(uintptr_t)m, "CarryEmit"));
    }
    {   // ready (op 0) answers 0 without the thunk or the emitter
        const int on = g_clCarryOn, sl = g_clSaveLoad, hk = g_clCarryHook;
        const DWORD em = g_clCarryEmit;
        const int ar = g_clCarryArmed;
        g_clCarryOn = 1, g_clSaveLoad = 1, g_clCarryHook = 0, g_clCarryEmit = 1, g_clCarryArmed = 1;
        assert(ClCarryPrepare(0x55) == 0);
        {   // a prepared lot is ready again, until one carried write has failed (g_clCarryBroken)
            static ClCarryLot r;
            const int rn = g_clCarryLotN;
            ClCarryLot* r0 = g_clCarryLot[0];
            r.id = 0x55, g_clCarryLot[0] = &r, g_clCarryLotN = 1, g_clCarryHook = 1, g_clCarryBroken = 0;
            assert(ClCarryPrepare(0x55) == 1);
            g_clCarryBroken = 1, assert(ClCarryPrepare(0x55) == 0);
            g_clCarryBroken = 0, g_clCarryCur = NULL, g_clCarryLot[0] = r0, g_clCarryLotN = rn;
        }
        g_clCarryHook = 1, g_clCarryEmit = 0, assert(ClCarryPrepare(0x55) == 0);
        g_clCarryEmit = 1, g_clCarryArmed = 0, assert(ClCarryPrepare(0x55) == 0 && g_clCarryCur == NULL);  // not armed: never ready
        assert(ClCarryImpl(2, 0x55) == -3 && g_clCarryMarkN == 0);  // not prepared: never marked
        static const char oldName[] = "CarryEmit", newName[] = "CarryEmit15";  // an older ts3fixes is refused before the pick
        DWORD mm[5] = {0, 0, 0, 0, (DWORD)(uintptr_t)oldName};
        assert(ClCarryImpl(6, (DWORD)(uintptr_t)mm) == 0 && g_clCarryEmit == 0);
        mm[4] = (DWORD)(uintptr_t)newName, assert(ClCarryImpl(6, (DWORD)(uintptr_t)mm) == 1 && g_clCarryEmit);
        g_clCarryOn = on, g_clSaveLoad = sl, g_clCarryHook = hk, g_clCarryEmit = em, g_clCarryArmed = ar;
    }
}
static int g_clCarryFakeWrites;
static void __fastcall ClCarryFakeWrite(DWORD, DWORD, DWORD ctx, DWORD, DWORD) { g_clCarryFakeWrites++, CL_RB(ctx + 0x14) &= 1; }
static void TestClCarryFail() {  // a post-pick failure: EA's own write runs once and the save is marked failed (ctx+0x14 = 0)
    static DWORD vt[16], lot[0x60 / 4], ctx[8];
    static u8 rec[8];
    static ClCarryLot c;
    vt[0x28 / 4] = (DWORD)(uintptr_t)&ClCarryFakeWrite, lot[0] = (DWORD)(uintptr_t)vt, lot[0x48 / 4] = 0x1234, lot[0x4C / 4] = 0x56;
    const ClU64 id = 0x0000005600001234ull;
    c.id = id, c.rec = rec, c.size = 8, c.tab.n = 0;
    const int markN = g_clCarryMarkN, lotN = g_clCarryLotN, ft = g_clCarryFailTest;
    g_clCarryMark[0] = id, g_clCarryMarkN = 1, g_clCarryLot[0] = &c, g_clCarryLotN = 1, g_clCarryFailTest = 1;
    const ClLot set0 = g_clSet[0];
    const int setN = g_clSetN;
    g_clSet[0].id = id, g_clSetN = 1;
    ctx[0x14 / 4] = 1, g_clCarryFakeWrites = 0;
    ClCarryWrite((DWORD)(uintptr_t)lot, 0, (DWORD)(uintptr_t)ctx, 0, 0);
    assert(g_clCarryFakeWrites == 1 && (ctx[0x14 / 4] & 0xFF) == 0 && g_clCarryBroken == 1);
    assert(ClCarryImpl(18, 0) == 1);  // docs/1001 §10: op 18 tells managed that OUR carry write broke (the redo is allowed)
    g_clCarryBroken = 0;
    assert(ClCarryImpl(18, 0) == 0);  // not broken: EA's own failure, no redo
    g_clCarryMarkN = 0, ctx[0x14 / 4] = 1, ClCarryWrite((DWORD)(uintptr_t)lot, 0, (DWORD)(uintptr_t)ctx, 0, 0);  // not marked: EA's write, flag kept
    assert(g_clCarryFakeWrites == 2 && (ctx[0x14 / 4] & 0xFF) == 1);
    g_clCarryMarkN = 1, g_clSetN = 0, ctx[0x14 / 4] = 1, ClCarryWrite((DWORD)(uintptr_t)lot, 0, (DWORD)(uintptr_t)ctx, 0, 0);  // marked but paged in since (docs/1005 section 1): EA's write, flag kept
    assert(g_clCarryFakeWrites == 3 && (ctx[0x14 / 4] & 0xFF) == 1);
    g_clSet[0] = set0, g_clSetN = setN;
    g_clCarryMarkN = markN, g_clCarryLotN = lotN, g_clCarryFailTest = ft, g_clCarryCur = NULL;
}
static void TestClCarryFile() {  // ClCarryFileRes: header + index + the one resource read from saveload-source.nhd (temp root)
    wchar_t keep[MAX_PATH], tmp[MAX_PATH], path[MAX_PATH];
    wcscpy_s(keep, g_clRoot);
    if (!GetTempPathW(MAX_PATH, tmp)) return;
    _snwprintf_s(g_clRoot, MAX_PATH, _TRUNCATE, L"%sts3n-carry-%lu\\", tmp, GetCurrentProcessId());
    CreateDirectoryW(g_clRoot, NULL);
    static u8 f[200];
    memset(f, 0, sizeof f), memcpy(f, "DBPF", 4);
    DWORD* dw = (DWORD*)f;
    dw[1] = 2, dw[9] = 1, dw[16] = 101;
    memcpy(f + 96, "abcde", 5);
    DWORD* q = (DWORD*)(f + 101);
    *q++ = 0, *q++ = 0x4D1A5589, *q++ = 0, *q++ = 0x12, *q++ = 0x34, *q++ = 96, *q++ = 5 | 0x80000000, *q++ = 5, *q++ = 0x10000;
    dw[11] = 36;
    assert(ClSnapPath(path));
    HANDLE h = CreateFileW(path, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
    DWORD put = 0;
    assert(h != INVALID_HANDLE_VALUE && WriteFile(h, f, 137, &put, NULL) && put == 137), CloseHandle(h);
    DWORD len = 0;
    const ClU64 ds = g_clDefSize, dt = g_clDefTime;
    wchar_t snap0[MAX_PATH];
    wcscpy_s(snap0, g_clSnap), g_clSnap[0] = 0;
    assert(ClStat(path, &g_clDefSize, &g_clDefTime) && !ClCarryFileRes(0x4D1A5589, 0x0000001200000034ull, &len));  // a leftover: no snapshot of this load
    wcscpy_s(g_clSnap, path);
    g_clDefSize++, assert(!ClCarryFileRes(0x4D1A5589, 0x0000001200000034ull, &len)), g_clDefSize--;  // not the pinned file
    g_clDefTime++, assert(!ClCarryFileRes(0x4D1A5589, 0x0000001200000034ull, &len)), g_clDefTime--;
    u8* r = ClCarryFileRes(0x4D1A5589, 0x0000001200000034ull, &len);
    assert(r && len == 5 && !memcmp(r, "abcde", 5)), free(r);
    assert(!ClCarryFileRes(0x05ED1226, 0x0000001200000034ull, &len) && len == 0);  // absent resource
    DeleteFileW(path), RemoveDirectoryW(g_clRoot);
    assert(!ClCarryFileRes(0x4D1A5589, 0x0000001200000034ull, &len));  // no file
    wcscpy_s(g_clSnap, snap0), g_clDefSize = ds, g_clDefTime = dt;
    wcscpy_s(g_clRoot, keep);
}
static void TestClCarry() {
    TestClCarryBuild();
    TestClCarryFile();
    TestClCarryFail();
    TestClCarryWriter();
    {   // Carry icall gate: needs both CarrySave and SaveLoad; mark / clear when on
        const int on = g_clCarryOn, sl = g_clSaveLoad;
        g_clCarryOn = 1, g_clSaveLoad = 0, assert(ClCarryImpl(3, 0) == -1);
        g_clCarryOn = 0, g_clSaveLoad = 1, assert(ClCarryImpl(3, 0) == -1);
        g_clCarryOn = 1, assert(ClCarryImpl(2, 0x77) == -3);  // not prepared
        g_clCarryLot[0] = (ClCarryLot*)calloc(1, sizeof(ClCarryLot)), g_clCarryLot[0]->id = 0x77, g_clCarryLotN = 1;  // op 3 frees it
        assert(ClCarryImpl(2, 0x77) == 1 && ClCarryImpl(2, 0x77) == 1 && g_clCarryMarkN == 1 && ClCarryImpl(3, 0) == 0 && g_clCarryMarkN == 0);
        g_clCarryOn = on, g_clSaveLoad = sl;
    }
    {   // group index 0 is a valid new index
        static ClCarryTab t0;
        u8 r[8] = {1, 0, 0, 0, 0, 0, 0, 0};
        t0.groupOff = 0, t0.n = 0;
        assert(ClCarryPatch(r, 8, &t0, 0, 0, NULL, NULL, 0) == 0 && ClCarryRd(r) == 0);
        u8 r2[12] = {0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0};  // group 0; object script index 0, stack 0
        const int o0[1] = {0}, n0[1] = {5};
        t0.n = 1, t0.off[0] = 4;
        assert(ClCarryPatch(r2, 12, &t0, 0, 6, o0, n0, 1) == 0 && ClCarryRd(r2 + 8) == 6 && ClCarryRd(r2 + 4) == 5);  // old script index 0 is patched too
        t0.n = 0;
    }
    static ClCarryTab t;
    u8 rec[64], keep[64];
    const int oldI[3] = {7, 9, 12}, newI[3] = {101, 102, 103};
    memset(rec, 0xAB, sizeof rec);
    t.groupOff = 4, t.n = 3, t.off[0] = 16, t.off[1] = 30, t.off[2] = 50;
    TcPut(rec, 4, 33);
    TcPut(rec, 16, 9), TcPut(rec, 20, 1), TcPut(rec, 30, 7), TcPut(rec, 34, 2), TcPut(rec, 50, 12), TcPut(rec, 54, 0);
    memcpy(keep, rec, sizeof rec);
    assert(ClCarryPatch(rec, sizeof rec, &t, 77, 55, oldI, newI, 3) == 0);
    assert(ClCarryRd(rec + 4) == 77 && ClCarryRd(rec + 16) == 102 && ClCarryRd(rec + 30) == 101 && ClCarryRd(rec + 50) == 103);
    assert(ClCarryRd(rec + 20) == 55 && ClCarryRd(rec + 34) == 55 && ClCarryRd(rec + 54) == 55);  // every stack index = the shared entry
    for (int i = 0; i < 64; i++) if (i < 4 || (i >= 8 && i < 16) || (i >= 24 && i < 30) || (i >= 38 && i < 50) || i >= 58) assert(rec[i] == keep[i]);  // nothing else moves
    // refusals leave the record untouched
    for (int at = 30; at <= 34; at += 4) {  // a script or stack index below 0
        memcpy(rec, keep, sizeof rec), TcPut(rec, at, -1);
        u8 was[64];
        memcpy(was, rec, sizeof was);
        assert(ClCarryPatch(rec, sizeof rec, &t, 77, 55, oldI, newI, 3) == -4 && !memcmp(rec, was, sizeof rec));
    }
    memcpy(rec, keep, sizeof rec);
    assert(ClCarryPatch(rec, sizeof rec, &t, 77, -1, oldI, newI, 3) == -7 && !memcmp(rec, keep, sizeof rec));  // no "not sleeping" entry
    TcPut(rec, 16, 12), memcpy(keep, rec, sizeof rec);
    assert(ClCarryPatch(rec, sizeof rec, &t, 77, 55, oldI, newI, 2) == -5 && !memcmp(rec, keep, sizeof rec));  // an old index not re-emitted
    assert(ClCarryPatch(rec, sizeof rec, &t, -1, 55, oldI, newI, 3) == -6 && !memcmp(rec, keep, sizeof rec));  // no new group index
    assert(ClCarryPatch(rec, 57, &t, 77, 55, oldI, newI, 3) == -2 && !memcmp(rec, keep, sizeof rec));          // last pair past the end
    assert(ClCarryPatch(rec, 58, &t, 77, 55, oldI, newI, 3) == 0);                                              // exactly fits
    memcpy(rec, keep, sizeof rec), t.off[1] = 20;
    assert(ClCarryPatch(rec, sizeof rec, &t, 77, 55, oldI, newI, 3) == -3 && !memcmp(rec, keep, sizeof rec));  // pairs overlap
    t.off[1] = 30, t.off[0] = 2;
    assert(ClCarryPatch(rec, sizeof rec, &t, 77, 55, oldI, newI, 3) == -3);                                     // overlaps the group field
    t.off[0] = 16, t.groupOff = 61;
    assert(ClCarryPatch(rec, sizeof rec, &t, 77, 55, oldI, newI, 3) == -2);                                     // group past the end
    t.groupOff = 4, t.n = CL_CARRY_MAXOBJ + 1;
    assert(ClCarryPatch(rec, sizeof rec, &t, 77, 55, oldI, newI, 3) == -1 && ClCarryPatch(NULL, 64, &t, 77, 55, oldI, newI, 3) == -1);
    t.n = 0;
    assert(ClCarryPatch(rec, sizeof rec, &t, 5, 55, oldI, newI, 0) == 0 && ClCarryRd(rec + 4) == 5);           // a lot with no script objects
    assert(ClCarryFind(oldI, newI, 3, 12) == 103 && ClCarryFind(oldI, newI, 3, 8) == -1);
    assert(ClCarryRowT0(true, 0x1234) == 0x1234 && ClCarryRowT0(false, 0x1234) == 0);
    {   // the defer row's t0 column: written only for a carried row, read back exact; a row without it reads 0 (the load's clock)
        static char buf[1024];
        ClLot l[2] = {{0x55, 9, 0xC0FFEE, 3, 0}, {0x56, 4, 1, 0, CL_VACANT}};
        l[0].t0 = 0x00000ABC12345678ull;
        const int k = ClDeferFormat(buf, sizeof buf, 1, 2, 3, l, 2);
        ClLot b[2];
        assert(k > 0 && ClParseList(buf, k, b, 2) == 2 && b[0].t0 == 0x00000ABC12345678ull && b[1].t0 == 0);
        assert(b[0].count == 9 && b[0].census == 0xC0FFEE && b[0].ext == 0 && b[0].gen == 0 && b[1].flags == CL_VACANT);
        assert(strstr(buf, "0000000000000056 4 00000001 0 2\n") != NULL);  // an uncarried row keeps the 5-column form
    }
}
