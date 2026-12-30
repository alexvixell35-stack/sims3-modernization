// TestTreeDropDiag ([Clouded] TreeDropDiag, treedrop.cpp, docs/370 §108). Included by selftest.cpp.
// Pure parts (lot list parse, set diff, line formats) plus the load compare and the placeholder thunk on fake lots / objects.
#ifndef TS3A_TABLE
static DWORD g_tdtLo, g_tdtHi;
static void __fastcall TdtFakeDestroy(void*, void*, DWORD lo, DWORD hi) { g_tdtLo = lo, g_tdtHi = hi; }  // as 0x939420: ret 8
static __declspec(naked) void __cdecl TdtCallPh(DWORD /*obj*/, DWORD /*lot*/, DWORD /*lo*/, DWORD /*hi*/) {  // as 0xC7122A: eax, ebx
    __asm {
        push ebx
        mov eax, [esp + 8]
        mov ebx, [esp + 12]
        push dword ptr [esp + 20]
        push dword ptr [esp + 20]
        call TdPlaceholderThunk
        pop ebx
        ret
    }
}
static DWORD g_tdtTreeComp[16];  // obj -> comp map for the v4 fake Object_GetComponent
static DWORD __fastcall TdtFakeComp(DWORD obj, void*, DWORD key) {
    for (int i = 0; i < 16; i += 2)
        if (g_tdtTreeComp[i] == obj && key == 0x77) return g_tdtTreeComp[i + 1];
    return 0;
}
static void* g_tdtSvc;
static DWORD g_tdtFailObj;
static bool __fastcall TdtFakeWrite(void* svc, void*, void* obj, void*, DWORD) {  // as 0x939220: ret 0xC
    g_tdtSvc = svc;
    return (DWORD)(uintptr_t)obj != g_tdtFailObj;
}
// as the writer loop at 0xC6F9B4: lot at frame base +0x58, the service at +0x5C and in ecx, then obj / stream / a3 pushed
static __declspec(naked) bool __cdecl TdtCallWrite(DWORD /*lot*/, DWORD /*svc*/, DWORD /*obj*/) {
    __asm {
        push ebp
        mov ebp, esp
        sub esp, 0x80
        mov eax, [ebp + 8]
        mov [esp + 0x58], eax
        mov eax, [ebp + 12]
        mov [esp + 0x5C], eax
        push 7
        push 0
        push dword ptr [ebp + 16]
        mov ecx, [esp + 0x68]
        call TdWriteThunk
        mov esp, ebp
        pop ebp
        ret
    }
}
struct TdtObj { DWORD vt, pad1; DWORD lo, hi; DWORD pad[6]; DWORD flags; };  // id +8/+0xC, flags +0x28
static void TdtSetObj(TdtObj& o, ClU64 id) { memset(&o, 0, sizeof o), o.vt = 0x01234567, o.lo = (DWORD)id, o.hi = (DWORD)(id >> 32), o.flags = 0x400000; }
// version 2: a DestroyById call through TdDestroyThunk (ecx = service), and FindById as 0x939560 (ret 8)
static DWORD g_tdtFound;
static DWORD __fastcall TdtFakeFind(DWORD, void*, DWORD, DWORD) { return g_tdtFound; }
static __declspec(naked) void __cdecl TdtCallDestroy(DWORD /*svc*/, DWORD /*lo*/, DWORD /*hi*/) {
    __asm {
        mov ecx, [esp + 4]
        push dword ptr [esp + 12]
        push dword ptr [esp + 12]
        call TdDestroyThunk
        ret
    }
}

static void TestTreeDropDiag() {
    static_assert(sizeof(TdtObj) == 0x2C, "fake object: flags at +0x28");
    // 1. lot list parse
    ClU64 ids[4];
    assert(TdParseLots(L"0xF59000345CBEA780,0xF5900033449658C0", ids, 4) == 2 && ids[0] == 0xF59000345CBEA780ull && ids[1] == 0xF5900033449658C0ull);
    assert(TdParseLots(L" 0x1 , 0XaB ,", ids, 4) == 2 && ids[0] == 1 && ids[1] == 0xAB);
    assert(TdParseLots(L"", ids, 4) == 0 && TdParseLots(L" , ", ids, 4) == 0);
    assert(TdParseLots(L"0x1,0x2,0x3,0x4,0x5", ids, 4) == -1);
    assert(TdParseLots(L"12", ids, 4) == -1 && TdParseLots(L"0x", ids, 4) == -1 && TdParseLots(L"0xZZ", ids, 4) == -1);
    assert(TdParseLots(L"0x1FFFFFFFFFFFFFFFF", ids, 4) == -1 && TdParseLots(L"0x12g", ids, 4) == -1);
    // 2. set diff (unsorted)
    const ClU64 saved[3] = {0x2859003729D21E70ull, 0x2859003729D21E80ull, 5}, loaded[3] = {5, 0x2859003729D21E70ull, 9};
    ClU64 miss[4], extra[4];
    int nm, ne;
    assert(TdDiff(saved, 3, loaded, 3, miss, &nm, extra, &ne) == 2 && nm == 1 && miss[0] == 0x2859003729D21E80ull && ne == 1 && extra[0] == 9);
    assert(TdDiff(saved, 3, saved, 3, miss, &nm, extra, &ne) == 0 && nm == 0 && ne == 0);
    assert(TdDiff(saved, 0, loaded, 0, miss, &nm, extra, &ne) == 0);
    // 3. line formats (the queue's regexCases use these exact lines)
    char line[1024];
    TdFmtEvent(line, sizeof line, "save-fail", 3, 0xF59000345CBEA780ull, 0x2859003729D21E80ull, 0x00FB1234, 0x00400000);
    assert(!strcmp(line, "treedrop: save-fail #3 lot=0xF59000345CBEA780 id=0x2859003729D21E80 vt=0x00FB1234 flags=0x00400000"));
    TdFmtEvent(line, sizeof line, "placeholder-destroy", 1, 0, 0x285900372A34AA10ull, 0, 0);
    assert(!strcmp(line, "treedrop: placeholder-destroy #1 lot=0x0000000000000000 id=0x285900372A34AA10 vt=0x00000000 flags=0x00000000"));
    TdFmtCompare(line, sizeof line, 0xF5900033449658C0ull, 83, 82, miss, 0, extra, 0);
    assert(!strcmp(line, "treedrop: compare lot=0xF5900033449658C0 saved=83 loaded=82 missing=0 extra=0 equal missing-ids - extra-ids -"));
    const ClU64 one[1] = {0x285900372A34AA10ull};
    TdFmtCompare(line, sizeof line, 0xF5900033449658C0ull, 83, 82, one, 1, extra, 0);
    assert(!strcmp(line, "treedrop: compare lot=0xF5900033449658C0 saved=83 loaded=82 missing=1 extra=0 differs missing-ids 0x285900372A34AA10 extra-ids -"));
    ClU64 many[10];
    for (int i = 0; i < 10; i++) many[i] = (ClU64)i;
    TdFmtIds(line, sizeof line, many, 10);
    assert(strstr(line, "0x0000000000000007 (+2 more)") && !strstr(line, "0x0000000000000008") && !strncmp(line, "0x0000000000000000,0x0000000000000001", 37));
    // 4. load compare on a fake lot: vector +0x14/+0x18, id +0x48/+0x4C, plain lot vtable
    static TdtObj objs[3];
    static DWORD vec[3];
    static DWORD lot[0x60 / 4];
    TdtSetObj(objs[0], 0x2859003729D21E70ull), TdtSetObj(objs[1], 5), TdtSetObj(objs[2], 9);
    for (int i = 0; i < 3; i++) vec[i] = (DWORD)(uintptr_t)&objs[i];
    lot[0] = TD_LOT_VT, lot[0x14 / 4] = (DWORD)(uintptr_t)vec, lot[0x18 / 4] = (DWORD)(uintptr_t)(vec + 3);
    lot[0x48 / 4] = 0x5CBEA780, lot[0x4C / 4] = 0xF5900034;
    Ts3nTreeDrop& k = ts3native_treedrop;
    const Ts3nTreeDrop k0 = k;
    const int n0 = g_tdLotN;
    const TdLot l0 = g_tdLot[0];
    const LONG max0 = g_tdMaxLines, lines0 = g_tdLines;
    const bool full0 = g_tdFull;
    g_tdFull = true;  // the compare is TreeDropDiag=1's (TreeCountLog alone only counts trees)
    g_tdLotN = 1, g_tdLot[0].id = 0xF59000345CBEA780ull, g_tdLot[0].saved = false;
    TdAfterLoad((DWORD)(uintptr_t)lot);  // no writer pass: a load line, no compare
    assert(k.compares == k0.compares);
    memcpy(g_tdLot[0].ids, saved, sizeof saved), g_tdLot[0].n = 3, g_tdLot[0].saved = true;
    TdAfterLoad((DWORD)(uintptr_t)lot);
    assert(k.compares == k0.compares + 1 && k.differs == k0.differs + 1);
    memcpy(g_tdLot[0].ids, loaded, sizeof loaded);
    TdAfterLoad((DWORD)(uintptr_t)lot);
    assert(k.compares == k0.compares + 2 && k.differs == k0.differs + 1);
    lot[0x48 / 4] ^= 1;  // not watched
    TdAfterLoad((DWORD)(uintptr_t)lot);
    assert(k.compares == k0.compares + 2);
    lot[0x48 / 4] ^= 1;
    TdAfterLoad(0x10);  // unreadable lot: no fault out
    // 5. the placeholder thunk: logs, then reaches the destroy with its two id args; the line cap counts only
    const DWORD d0 = g_tdDestroy;
    g_tdDestroy = (DWORD)(uintptr_t)TdtFakeDestroy, g_tdLines = 0, g_tdMaxLines = 1;
    TdtCallPh((DWORD)(uintptr_t)&objs[2], (DWORD)(uintptr_t)lot, 9, 0);
    assert(g_tdtLo == 9 && g_tdtHi == 0 && k.placeholders == k0.placeholders + 1 && k.linesDropped == k0.linesDropped);
    TdtCallPh((DWORD)(uintptr_t)&objs[0], 0, 0x29D21E70, 0x28590037);
    assert(g_tdtLo == 0x29D21E70 && g_tdtHi == 0x28590037 && k.placeholders == k0.placeholders + 2 && k.linesDropped == k0.linesDropped + 1);
    // 6. the writer thunk takes the lot from the caller's frame (+0x58), not from ecx (the service): a pass of 3, one failed
    const DWORD w0 = g_tdWriteFn;
    static DWORD svc[0x60 / 4];
    g_tdWriteFn = (DWORD)(uintptr_t)TdtFakeWrite, g_tdMaxLines = 64, g_tdLines = 0, g_tdLot[0].saved = false;
    g_tdtFailObj = (DWORD)(uintptr_t)&objs[1];
    for (int i = 0; i < 3; i++)
        assert(TdtCallWrite((DWORD)(uintptr_t)lot, (DWORD)(uintptr_t)svc, vec[i]) == (i != 1) && g_tdtSvc == svc);
    assert(k.passes == k0.passes + 1 && k.saveFails == k0.saveFails + 1 && g_tdLot[0].saved && g_tdLot[0].n == 2 &&
           g_tdLot[0].ids[0] == 0x2859003729D21E70ull && g_tdLot[0].ids[1] == 9);
    TdtCallWrite((DWORD)(uintptr_t)svc, (DWORD)(uintptr_t)lot, vec[0]);  // lot and service swapped: not a watched lot, no pass
    assert(k.passes == k0.passes + 1);
    g_tdWriteFn = w0;
    const LONG cmp0 = k.compares;
    g_tdFull = false;
    TdAfterLoad((DWORD)(uintptr_t)lot);  // watched lot with a pass, count log only: no compare
    assert(k.compares == cmp0);
    g_tdFull = true;
    g_tdDestroy = d0, g_tdLotN = n0, g_tdLot[0] = l0, g_tdMaxLines = max0, g_tdLines = lines0, k = k0;
    g_tdFull = full0;
    // 6b. version 2: bind line, bind counters (watched ids always, other ids only on a fail), destroy line through the thunk
    TdFmtBind(line, sizeof line, 4, 0x2859003729D21E80ull, 812, -1, false, true);
    assert(strcmp(line, "treedrop: bind #4 id=0x2859003729D21E80 index=812 stack=-1 result=fail watched=1") == 0);
    const Ts3nTreeDrop k2 = k;
    DWORD entry[4] = {0x29D21E80, 0x28590037, 812, (DWORD)-1};
    g_tdLines = 0, g_tdMaxLines = 64;
    TdOnBind((DWORD)(uintptr_t)entry, 0, 0);  // watched, failed
    TdOnBind((DWORD)(uintptr_t)entry, 5, 0);  // watched, bound
    entry[0] = 7;
    TdOnBind((DWORD)(uintptr_t)entry, 5, 0);  // other id, bound: counted only
    TdOnBind((DWORD)(uintptr_t)entry, 0, 0);  // other id, failed: a capped line
    assert(k.bindFails == k2.bindFails + 2 && k.binds == k2.binds + 2 && k.watchedEvents == k2.watchedEvents + 2 && g_tdLines == 1);
    DWORD fakeStack[8] = {0, 1, 2, 3, 4, 5, 6, 7};
    DWORD cs[6];
    assert(TdCallers(fakeStack, cs, 6) == 0);  // no code addresses on a data stack
    const DWORD ea0 = g_tdDestroyEa, f0 = g_tdFind;
    g_tdDestroyEa = (DWORD)(uintptr_t)TdtFakeDestroy, g_tdFind = (DWORD)(uintptr_t)TdtFakeFind, g_tdtFound = (DWORD)(uintptr_t)&objs[0];
    TdtCallDestroy(0x1234, 0x2A34AA10, 0x28590037);  // watched: logged, then reaches EA's destroy with both id halves
    assert(g_tdtLo == 0x2A34AA10 && g_tdtHi == 0x28590037 && k.watchedEvents == k2.watchedEvents + 3);
    TdtCallDestroy(0x1234, 9, 0);  // not watched: passes through, not counted
    assert(g_tdtLo == 9 && g_tdtHi == 0 && k.watchedEvents == k2.watchedEvents + 3);
    // 6c. version 3 (docs/370 §120): a merge records (lot, removed, kept) for the icall and logs; the bind skip logs a watched id
    TdFmtMerge(line, sizeof line, 1, 0xF59000345CBEA780ull, 0x2859003729D21E70ull, 0x2859003729D21E80ull, entry, 1.5f, 2.0f, 3.25f, 4.0f);
    assert(strstr(line, "treedrop: merge #1 lot=0xF59000345CBEA780 kept=0x2859003729D21E70 removed=0x2859003729D21E80 key=") == line &&
           strstr(line, " kept-pos=1.50,2.00 removed-pos=3.25,4.00"));
    const LONG mn0 = g_tdMergeN;
    float pos[4] = {10.0f, 0.0f, 20.0f, 0.0f};
    DWORD tdata[4] = {0, 1, (DWORD)(uintptr_t)pos, (DWORD)(uintptr_t)pos + 2 * 0x50}, keptObj[4] = {0, 0, 0x29D21E70, 0x28590037}, remObj[4] = {0, 0, 0x29D21E80, 0x28590037};
    DWORD keptComp[8] = {0, (DWORD)(uintptr_t)keptObj, (DWORD)(uintptr_t)tdata, 0, 1, 2, 3, 4};
    DWORD remComp[8] = {0, (DWORD)(uintptr_t)remObj, (DWORD)(uintptr_t)tdata, 0, 1, 2, 3, 4};
    DWORD lotB[20] = {};
    lotB[0x48 / 4] = 0x5CBEA780, lotB[0x4C / 4] = 0xF5900034;
    TdOnMerge((DWORD)(uintptr_t)lotB, (DWORD)(uintptr_t)keptComp, (DWORD)(uintptr_t)remComp);
    assert(g_tdMergeN == mn0 + 1 && TdIcMerge(-1, 0) == (DWORD)(mn0 + 1) && TdIcMerge(mn0, 0) == 0x29D21E80 && TdIcMerge(mn0, 1) == 0x28590037 &&
           TdIcMerge(mn0, 2) == 0x29D21E70 && TdIcMerge(mn0, 5) == 0xF5900034 && TdIcMerge(mn0, 6) == 0 && TdIcMerge(mn0 + 1, 0) == 0 && k.merges == k0.merges + 1);
    DWORD q[8] = {0x2A34AA10, 0x28590037, 77, (DWORD)-1, 5, 0, 1, 2}, drain[8] = {};
    drain[0x18 / 4] = (DWORD)(uintptr_t)q, drain[0x1C / 4] = (DWORD)(uintptr_t)(q + 8);
    TdOnBindSkip((DWORD)(uintptr_t)drain);
    assert(k.bindSkips == k0.bindSkips + 1);
    // 6d. version 4 (I-703-1): instance count at the merge, then after the lot loads (equal, differs, kept missing)
    TcFmtSave(line, sizeof line, 0xF59000345CBEA780ull, 0x2859003729D21E70ull, 2);
    assert(!strcmp(line, "treecount: save lot=0xF59000345CBEA780 kept=0x2859003729D21E70 count=2"));
    TcFmtReload(line, sizeof line, 0xF59000345CBEA780ull, 0x2859003729D21E70ull, 2, 2);
    assert(!strcmp(line, "treecount: reload lot=0xF59000345CBEA780 kept=0x2859003729D21E70 count=2 save=2 equal"));
    TcFmtReload(line, sizeof line, 0xF59000345CBEA780ull, 0x2859003729D21E70ull, -1, 2);
    assert(!strcmp(line, "treecount: reload lot=0xF59000345CBEA780 kept=0x2859003729D21E70 count=-1 save=2 differs"));
    TcFmtLoad(line, sizeof line, 0xF59000345CBEA780ull, 0x2859003729D21E70ull, 3);
    assert(!strcmp(line, "treecount: load lot=0xF59000345CBEA780 tree=0x2859003729D21E70 count=3"));
    assert(TdTreeCount((DWORD)(uintptr_t)keptComp) == 2);
    DWORD noList[3] = {}, badList[4] = {0, 0, 0x200, 0x100}, badComp[3] = {0, 0, (DWORD)(uintptr_t)badList};
    assert(TdTreeCount((DWORD)(uintptr_t)noList) == 0 && TdTreeCount((DWORD)(uintptr_t)badComp) == 0);
    const int tc0 = g_tcN;
    const bool on0 = g_tcOn;
    g_tcOn = true, g_tcN = 0;
    TdOnMerge((DWORD)(uintptr_t)lotB, (DWORD)(uintptr_t)keptComp, (DWORD)(uintptr_t)remComp);
    TdOnMerge((DWORD)(uintptr_t)lotB, (DWORD)(uintptr_t)keptComp, (DWORD)(uintptr_t)remComp);  // same kept again: one record
    assert(g_tcN == 1 && g_tc[0].kept == 0x2859003729D21E70ull && g_tc[0].count == 2 && g_tc[0].lot == 0xF59000345CBEA780ull &&
           k.countSaves == k0.countSaves + 2);
    TcRecord(1, 2, 3), TcRecord(1, 2, 4);
    assert(g_tcN == 2 && g_tc[1].count == 4);
    g_tcN = 1;
    const TdCompFn cf0 = g_tcComp;
    const DWORD ka0 = g_tcKeyAt;
    static DWORD key77 = 0x77;
    g_tcComp = TdtFakeComp, g_tcKeyAt = (DWORD)(uintptr_t)&key77;
    static DWORD vecB[2];
    vecB[0] = (DWORD)(uintptr_t)remObj, vecB[1] = (DWORD)(uintptr_t)keptObj;
    lotB[0x14 / 4] = (DWORD)(uintptr_t)vecB, lotB[0x18 / 4] = (DWORD)(uintptr_t)(vecB + 2);
    memset(g_tdtTreeComp, 0, sizeof g_tdtTreeComp);
    g_tdtTreeComp[0] = (DWORD)(uintptr_t)keptObj, g_tdtTreeComp[1] = (DWORD)(uintptr_t)keptComp;
    TcAfterLoad((DWORD)(uintptr_t)lotB, 0xF59000345CBEA780ull, false);  // recorded lot: equal
    assert(k.countReloads == k0.countReloads + 1 && k.countDiffers == k0.countDiffers);
    g_tdtTreeComp[0] = 0;  // the kept tree is not on the lot after the reload
    TcAfterLoad((DWORD)(uintptr_t)lotB, 0xF59000345CBEA780ull, false);
    assert(k.countReloads == k0.countReloads + 2 && k.countDiffers == k0.countDiffers + 1);
    TcAfterLoad((DWORD)(uintptr_t)lotB, 0x1234, false);  // not recorded, not watched: nothing
    assert(k.countReloads == k0.countReloads + 2);
    g_tcOn = false;
    TcAfterLoad((DWORD)(uintptr_t)lotB, 0xF59000345CBEA780ull, true);  // off: nothing
    assert(k.countReloads == k0.countReloads + 2);
    g_tcComp = cf0, g_tcKeyAt = ka0, g_tcOn = on0, g_tcN = tc0;
    assert(TD_TREE_KEY == TS3A(0x011E9290) && TD_COMP_FN == TS3A(0x00935770));
    g_tdMergeN = mn0;
    g_tdDestroyEa = ea0, g_tdFind = f0, k = k0, g_tdLines = lines0, g_tdMaxLines = max0;
    // 7. the sites are EA 1.67's (PatchCalls checks the E8 targets again at load)
    assert(TD_MERGE_SITE == TS3A(0x0095EFB6) && TD_SKIP_SITE == TS3A(0x0094EFEE) && TD_SKIP_TO == TS3A(0x0094F10C) && sizeof kTdMergeBytes == 8);
    assert(TD_WRITE_SITE == TS3A(0x00C6F9B4) && TD_WRITE_FN == TS3A(0x00939220) && TD_PH_SITE == TS3A(0x00C7122A) && TD_DESTROY_FN == TS3A(0x00939420) && k.version == 4);
    assert(TD_BIND_SITE == TS3A(0x0094F08B) && TD_BIND_BACK == TD_BIND_SITE + 7 && TD_BIND_FAIL == TS3A(0x0094F0CB) && sizeof kTdDestroySites / 4 == 17);
}
#else
static void TestTreeDropDiag() {}
#endif
