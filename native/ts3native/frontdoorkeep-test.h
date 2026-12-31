// docs/12634 frontdoorkeep.cpp: the hooks around stand-ins that remove as the game does (last portal into the hole, no correction).
static u8 g_fdtP[0x110], g_fdtRec[0x60];
static void* g_fdtList[8];
static u8 __fastcall FdtHas(void*, void*, DWORD lo, DWORD) { return lo == 7; }
static u8* __fastcall FdtRec(void* t, void*, const DWORD* id) {
    assert(t == g_fdtP + 0x48 && id[0] == 7 && id[1] == 9);
    return g_fdtRec;
}
static void FdtFill(int n, DWORD chosen, DWORD calc) {  // portal k = its number + 1; portals 0 and 1 belong to the object removed below
    for (int i = 0; i < 8; i++) g_fdtList[i] = i < n ? (void*)(uintptr_t)(i + 1) : NULL;
    *(void***)(g_fdtRec + 0x44) = g_fdtList, *(void***)(g_fdtRec + 0x48) = g_fdtList + n;
    *(DWORD*)(g_fdtRec + 0x18) = chosen, *(DWORD*)(g_fdtRec + 0x1C) = calc;
}
static void FdtDrop(DWORD at, DWORD counted) {
    void**& end = *(void***)(g_fdtRec + 0x48);
    g_fdtList[at] = end[-1], *--end = NULL;
    for (int i = 0; i < 2; i++)
        if (*(DWORD*)(g_fdtRec + 0x18 + 4 * i) == counted) *(DWORD*)(g_fdtRec + 0x18 + 4 * i) = 0xFFFFFFFF;
}
static u8 __fastcall FdtObj(u8*, void*, DWORD, DWORD, DWORD, DWORD) {
    DWORD k = 0, counted = 0;
    while (g_fdtList + k != *(void***)(g_fdtRec + 0x48)) {
        if ((uintptr_t)g_fdtList[k] <= 2) FdtDrop(k, counted);
        else k++;
        counted++;
    }
    return 1;
}
static u8 __fastcall FdtOne(u8*, void*, const u8*, void* portal) {
    for (DWORD k = 0; g_fdtList + k != *(void***)(g_fdtRec + 0x48); k++)
        if (g_fdtList[k] == portal) { FdtDrop(k, k); return 1; }
    return 0;
}
static void* FdtAt(int i) {
    const DWORD k = *(DWORD*)(g_fdtRec + 0x18 + 4 * i);
    return k == 0xFFFFFFFF ? NULL : g_fdtList[k];
}
static void TestFrontDoorKeep() {
    const FdkHasFn h0 = g_fdkHas;
    const FdkRecFn r0 = g_fdkRec;
    const FdkObjFn o0 = g_fdkObj;
    const FdkOneFn n0 = g_fdkOne;
    g_fdkHas = FdtHas, g_fdkRec = FdtRec, g_fdkObj = FdtObj, g_fdkOne = FdtOne;
    static u8 lot[0x50];
    *(DWORD*)(lot + 0x48) = 7, *(DWORD*)(lot + 0x4C) = 9;
    void* const p5 = (void*)5;
    // the front door is last, another object's portals go: the game alone leaves a position past the end
    FdtFill(5, 4, 3), FdtObj(g_fdtP, NULL, 7, 9, 0, 0);
    assert(*(DWORD*)(g_fdtRec + 0x18) == 4 && *(void***)(g_fdtRec + 0x48) == g_fdtList + 3);
    FdtFill(5, 4, 3);
    assert(FdkObjHook(g_fdtP, NULL, 7, 9, 0, 0) == 1 && FdtAt(0) == p5 && FdtAt(1) == (void*)4);
    // the removed portal is the front door: -1, as in the game
    FdtFill(5, 0, 1);
    assert(FdkObjHook(g_fdtP, NULL, 7, 9, 0, 0) == 1 && !FdtAt(0) && !FdtAt(1));
    // every position of a five-portal list, one portal removed
    for (DWORD k = 0; k < 5; k++)
        for (uintptr_t gone = 1; gone <= 5; gone++) {
            FdtFill(5, k, 0xFFFFFFFF);
            assert(FdkOneHook(g_fdtP, NULL, lot, (void*)gone) == 1);
            assert(FdtAt(0) == (gone == k + 1 ? NULL : (void*)(uintptr_t)(k + 1)) && *(DWORD*)(g_fdtRec + 0x1C) == 0xFFFFFFFF);
        }
    // an unknown lot, no lot, the busy flag: only the game's call
    FdtFill(5, 9, 9);  // positions past the end stay as they are
    assert(FdkOneHook(g_fdtP, NULL, lot, (void*)1) == 1 && *(DWORD*)(g_fdtRec + 0x18) == 9);
    assert(FdkOneHook(g_fdtP, NULL, NULL, (void*)99) == 0);
    g_fdtP[0x10D] = 1;
    FdtFill(5, 4, 4);
    assert(FdkOneHook(g_fdtP, NULL, lot, (void*)1) == 1 && *(DWORD*)(g_fdtRec + 0x18) == 4);
    g_fdtP[0x10D] = 0;
    g_fdkHas = h0, g_fdkRec = r0, g_fdkObj = o0, g_fdkOne = n0;
    g_fdkCalls = g_fdkMoved = g_fdkWrong = 0;
}
