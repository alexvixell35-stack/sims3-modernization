// Selftest of [LotPictures] (lotpics.cpp): a picture takes the light the lot has.
static bool g_lpcTestReady, g_lpcTestLit;
static LONG g_lpcTestFine;
static bool __fastcall LpcTestFn(u8*) { return g_lpcTestReady; }
static bool __fastcall LpcTestLitFn(u8*) { return g_lpcTestLit; }
static bool __fastcall LpcTestFineFn(u8*) { return g_lpcTestFine++, true; }
static void TestLotPictures() {
    LotPicCounters& c = ts3native_lotpics;
    static u8 lot[0x240], data[0x50], light[4];
    *(u8**)(lot + 0x18) = data, *(u64*)(data + 0x48) = 0x1234500000001ull;
    g_lpcReady = LpcTestFn, g_lpcLit = LpcTestLitFn, g_lpcFine = LpcTestFineFn, c.mode = 1;
    assert(!LpcAskFine(lot) && !g_lpcTestFine);  // no room light yet
    *(u8**)(lot + 0x23C) = light;
    assert(LpcAskFine(lot) && !g_lpcTestFine && c.kept == 1);
    assert(!LpcLook(lot) && g_lpcWait.lot == 0x1234500000001ull);
    c.mode = 0;
    g_lpcTestLit = true;
    assert(LpcAskFine(lot) && g_lpcTestFine == 1 && !LpcLook(lot));  // off: the game's own request and test
    c.mode = 1;
    assert(LpcLook(lot) && c.pictures == 1);
    c = {}, g_lpcReady = g_lpcLit = g_lpcFine = NULL;
    memset(&g_lpcWait, 0, sizeof(g_lpcWait));
    printf("lot pictures: drawn with the light the lot has\n");
}
