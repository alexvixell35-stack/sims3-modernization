// [StiltKey] Enabled (default 1), docs/2983, issue #1016. A post of a stilted deck has a key, made from the grid point it stands for.
// Everything that looks for a post (take a deck away, build over it) looks under the key of the grid point. When a lot is placed, turned
// or moved, 0xC1DF40 turns the grid point first and stores it at [esp+64h], then turns the place of the post into the same two locals
// ([esp+1Ch], [esp+40h]) and makes the key from those. A post at the edge of a deck stands a little inside, so it gets a wrong key: when
// the deck is taken away the post stays, and no tool finds it again. The key is saved with the lot. [verified, capstone; seen in game]
// Fix: the key is made from the stored grid point. On load, 0xC1DBB0 makes the key itself for old files only (version 2 and before); now it
// does so for all, so posts that already have a wrong key in a save get the right one.
static const DWORD STK_GRID = TS3A(0x00C1E192), STK_KEY = TS3A(0x00C1E2D0), STK_LOAD = TS3A(0x00C1DD49);
// movss xmm0,[esp+1Ch]; mov ecx,[esp+48h]; movss [esp+64h],xmm0; movss xmm0,[esp+40h]; lea edx,[esp+40h]; push edx; movss [esp+6Ch],xmm0
static const u8 kStkGrid[] = {0xF3, 0x0F, 0x10, 0x44, 0x24, 0x1C, 0x8B, 0x4C, 0x24, 0x48, 0xF3, 0x0F, 0x11, 0x44, 0x24, 0x64, 0xF3,
                              0x0F, 0x10, 0x44, 0x24, 0x40, 0x8D, 0x54, 0x24, 0x40, 0x52, 0xF3, 0x0F, 0x11, 0x44, 0x24, 0x6C};
// movss xmm0,[esp+1Ch]; lea edx,[esp+78h]; movss [esp+78h],xmm0; movss xmm0,[esp+40h]; push edx; movss [esp+80h],xmm0
static const u8 kStkKey[] = {0xF3, 0x0F, 0x10, 0x44, 0x24, 0x1C, 0x8D, 0x54, 0x24, 0x78, 0xF3, 0x0F, 0x11, 0x44, 0x24, 0x78,
                             0xF3, 0x0F, 0x10, 0x44, 0x24, 0x40, 0x52, 0xF3, 0x0F, 0x11, 0x84, 0x24, 0x80, 0x00, 0x00, 0x00};
// cmp dword ptr [ebp+10h],2; ja +37h (keep the key of the file); movss xmm0,[esp+84h] (the grid point)
static const u8 kStkLoad[] = {0x83, 0x7D, 0x10, 0x02, 0x77, 0x37, 0xF3, 0x0F, 0x10, 0x84, 0x24, 0x84, 0x00, 0x00, 0x00};
static bool StkPatch(const u8* grid, u8* key, u8* load) {
    if (!Matches(grid, kStkGrid, sizeof(kStkGrid)) || !Matches(key, kStkKey, sizeof(kStkKey)) || !Matches(load, kStkLoad, sizeof(kStkLoad))) return false;
    static const u8 x = 0x64, z = 0x68, never[] = {0x90, 0x90};
    return Write(key + 5, &x, 1) && Write(key + 21, &z, 1) && Write(load + 4, never, sizeof(never));  // before the first lot is loaded
}
static void InstallStiltKey(const wchar_t* ini) {
    if (!STK_GRID || !STK_KEY || !STK_LOAD || !GetPrivateProfileIntW(L"StiltKey", L"Enabled", 1, ini)) return;
    Log("stilt key: %s", StkPatch((const u8*)STK_GRID, (u8*)STK_KEY, (u8*)STK_LOAD) ? "installed" : "SKIP, other game code");
}
