// Selftest of [FoundLevel] (foundlevel.cpp): the search covers the blocks of level 0, with and without a basement.
static DWORD g_fdltFrom, g_fdltEnd;
static bool __fastcall FdltNext(void*, void*, const DWORD*, DWORD from, DWORD end, DWORD*, DWORD*) { return g_fdltFrom = from, g_fdltEnd = end, true; }
static void TestFoundLevel() {
    u8 lot[0x180] = {};
    LONG& lowest = *(LONG*)(lot + 0x17C);
    FoundLevelCounters& c = ts3native_foundlevel;
    g_fdlNext = FdltNext, c.mode = 1;
    const auto ask = [&](DWORD from, DWORD first, DWORD end) { return FdlNext(NULL, lot, NULL, from, 64, NULL, NULL) && g_fdltFrom == first && g_fdltEnd == end; };
    assert(ask(0, 0, 64) && ask(5, 5, 64) && c.basement == 0);
    lowest = -2;
    assert(ask(0, 128, 192) && ask(133, 133, 192) && c.asked == 2 && c.basement == 1);
    c.mode = 0;
    assert(ask(0, 0, 64));  // switch off: the lowest level, as the game does it
    memset(&c, 0, sizeof(c)), g_fdlNext = NULL;
    printf("foundation level: the search covers the ground level of a lot with a basement\n");
}
