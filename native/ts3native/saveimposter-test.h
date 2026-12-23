// Selftest of [SaveImposter] (saveimposter.cpp): an unchanged lot is copied here, every other case goes to the game's build.
static LONG g_sipTestBuilds, g_sipTestCopies, g_sipTestSecond;
static bool g_sipTestChanged, g_sipTestCopyOk;
static void *g_sipTestFrom, *g_sipTestFrom2;
static bool __fastcall SipTestBuild(u8*, void*, void**, DWORD, DWORD) { return g_sipTestBuilds++, true; }
static bool __fastcall SipTestChangedFn(u8*, void*, DWORD lo, DWORD hi) { return assert(lo == 7 && hi == 8), g_sipTestChanged; }
static bool __cdecl SipTestCopy(void**, void* from, DWORD lo, DWORD hi, DWORD toLo, DWORD toHi) {
    assert(from == g_sipTestFrom && lo == 5 && hi == 6 && toLo == 7 && toHi == 8);
    return g_sipTestCopies++, g_sipTestCopyOk;
}
static bool __cdecl SipTestCopy2(void**, void* from, DWORD, DWORD, DWORD, DWORD) { return assert(from == g_sipTestFrom2), g_sipTestSecond++, true; }
static void* __fastcall SipTestFind(void*, void*, const DWORD* k) {
    assert(k[0] == 5 && k[1] == 6 && k[2] == 0x01661233);
    return k[3] == (0xB0 << 16 | 0xC507) ? g_sipTestFrom : g_sipTestFrom2;
}
static void* __cdecl SipTestManager() {
    static void* vt[0x48 / 4];
    static void** obj = vt;
    vt[0x44 / 4] = (void*)SipTestFind;
    return &obj;
}
static void TestSaveImposter() {
    SaveImposterCounters& c = ts3native_saveimposter;
    static u8 model[0x3C0], lot[0x29C], world[0x1B8], *worldAt = world;
    u8* imp = model + 0x370;
    *(u8**)(imp + 0x2C) = lot, *(DWORD*)(lot + 0x298) = 1, *(DWORD*)(imp + 0x30) = 5, *(DWORD*)(imp + 0x34) = 6, imp[0x24] = 1;
    void* pkg = &c;
    g_sipBuild = SipTestBuild, g_sipChanged = SipTestChangedFn, g_sipCopy = SipTestCopy, g_sipCopy2 = SipTestCopy2, g_sipManager = SipTestManager, g_sipWorld = &worldAt;
    g_sipTestFrom = &lot[0], g_sipTestFrom2 = &lot[1], g_sipTestCopyOk = true;
    assert(SipSave(model, NULL, &pkg, 7, 8) && g_sipTestBuilds == 1 && !g_sipTestCopies);  // switch off
    c.mode = 1;
    assert(SipSave(model, NULL, &pkg, 7, 8) && g_sipTestBuilds == 1 && g_sipTestCopies == 1 && g_sipTestSecond == 1 && !imp[0x24]);
    g_sipTestFrom2 = g_sipTestFrom;  // both in one resource source: one copy
    assert(SipSave(model, NULL, &pkg, 7, 8) && g_sipTestCopies == 2 && g_sipTestSecond == 1 && c.copied == 2);
    *(void**)(world + 0x80) = g_sipTestFrom;
    assert(SipSave(model, NULL, &pkg, 7, 8) && g_sipTestCopies == 3 && g_sipTestSecond == 1);  // the world's flag is off: as before
    *(DWORD*)(world + 0x1B4) = 1;
    assert(SipSave(model, NULL, &pkg, 7, 8) && g_sipTestCopies == 3 && g_sipTestSecond == 2 && g_sipTestBuilds == 1);  // the model stays where it is
    *(void**)(world + 0x80) = NULL;
    g_sipTestChanged = true;
    assert(SipSave(model, NULL, &pkg, 7, 8) && g_sipTestBuilds == 2 && g_sipTestCopies == 3);
    g_sipTestChanged = false, g_sipTestFrom = NULL;  // in no package
    assert(SipSave(model, NULL, &pkg, 7, 8) && g_sipTestBuilds == 3 && g_sipTestCopies == 3);
    g_sipTestFrom = &lot[0], g_sipTestCopyOk = false;
    assert(SipSave(model, NULL, &pkg, 7, 8) && g_sipTestBuilds == 4 && g_sipTestCopies == 4);
    pkg = NULL;
    assert(SipSave(model, NULL, &pkg, 7, 8) && g_sipTestBuilds == 5 && c.lots == 9 && c.asked == 5);
    c = {}, g_sipBuild = NULL, g_sipChanged = NULL, g_sipCopy = g_sipCopy2 = NULL, g_sipManager = NULL, g_sipWorld = NULL;
    printf("save imposters: an unchanged lot is copied by the saving thread; changed, missing and failed ones go the game's way\n");
}
