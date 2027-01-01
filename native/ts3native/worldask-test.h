// TestWorldAsk ([WorldAsk], docs/2303): a stand-in for the game's search over five files, called through the two patched calls.
static const DWORD g_wakFiles[5] = {7, 3, 3, 9, 12};
static u8* g_wakCode;
static int g_wakWalks;
static DWORD __fastcall WakFileStandIn(const void* file) { return *(const DWORD*)file; }
static DWORD __fastcall WakSearchStandIn(void*, int, DWORD world) {  // the game's way: stops at the first file of that world
    g_wakWalks++;
    for (const DWORD& f : g_wakFiles)
        if (((DWORD(__fastcall*)(const void*))(g_wakCode + 16))(&f) == world) return 0xABCD0001;  // only al counts
    return 0xABCD0000;
}
static void TestWorldAsk() {
    g_wakCode = (u8*)VirtualAlloc(nullptr, 64, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    const auto site = [](u8* at, const void* fn) { at[0] = 0xE8, *(DWORD*)(at + 1) = (DWORD)((const u8*)fn - (at + 5)); };
    u8* const ask = g_wakCode + 4;
    memcpy(g_wakCode, "\xFF\x74\x24\x04", 4), site(ask, (const void*)WakSearchStandIn), memcpy(ask + 5, "\xC2\x04\x00", 3);  // push world; call; ret 4
    site(g_wakCode + 16, (const void*)WakFileStandIn), g_wakCode[21] = 0xC3;
    const auto asks = [](DWORD w) { return (((DWORD(__fastcall*)(void*, int, DWORD))g_wakCode)(nullptr, 0, w) & 0xFF) != 0; };
    assert(!WakApply(ask, g_wakCode + 16, (const void*)WakSearchStandIn, (const void*)WakSearchStandIn));  // other code: nothing written
    assert(asks(9) && !asks(8) && g_wakWalks == 2 && !g_wakCount);
    assert(WakApply(ask, g_wakCode + 16, (const void*)WakSearchStandIn, (const void*)WakFileStandIn));
    g_wakWalks = 0;
    assert(asks(3) && g_wakWalks == 1 && g_wakCount == 2 && !g_wakAll);   // found on the way: the rest is not known yet
    assert(asks(12) && g_wakWalks == 2 && g_wakCount == 4 && !g_wakAll);
    assert(!asks(8) && g_wakWalks == 3 && g_wakAll);                      // a miss has read all
    for (DWORD w = 0; w < 20; w++) assert(asks(w) == (w == 3 || w == 7 || w == 9 || w == 12));
    assert(g_wakWalks == 3);
    g_wakCount = 0, g_wakAll = false, g_wakAsk = nullptr, g_wakId = nullptr;
    VirtualFree(g_wakCode, 0, MEM_RELEASE);
}
