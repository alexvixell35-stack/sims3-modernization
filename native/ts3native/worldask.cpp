// [WorldAsk] (2027-01-01): one walk over the world files answers "is this world installed?" for every world. docs/2303.
//
// IsWorldInstalled (0xAAFDA0) keeps the worlds it has found and the worlds it has missed for the session. For a world in neither list it opens
// every .world file of every folder, reads that file's world, compares it with the one asked for and forgets it: 61 ms a question on the
// test PC, and a question for every world that a mod or a Sim of another town brings. [disassembly, measured]
// Here: each world read on the way is kept. A miss has read all files, so from then on the kept worlds are the whole answer. The game itself
// does not ask again for a world it has missed, so a world added while the game runs is not seen there either.
static const DWORD WAK_ASK = TS3A(0x00EC1010), WAK_ID = TS3A(0x00AAFEF2);  // call 0xAAFDA0; call 0x5A2110 (world of a file)
static const DWORD WAK_MAX = 4096;
static DWORD(__thiscall* g_wakAsk)(void* saves, DWORD world);
static DWORD(__thiscall* g_wakId)(void* file);
static DWORD g_wakWorlds[WAK_MAX], g_wakCount;  // script thread only, as the two lists of the game
static bool g_wakAll;

static bool WakKnown(DWORD world) {
    for (DWORD i = 0; i < g_wakCount; i++)
        if (g_wakWorlds[i] == world) return true;
    return false;
}
static DWORD __fastcall WakId(void* file) {
    const DWORD world = g_wakId(file);
    if (g_wakCount < WAK_MAX && !WakKnown(world)) g_wakWorlds[g_wakCount++] = world;
    return world;
}
static DWORD __fastcall WakAsk(void* saves, int, DWORD world) {
    if (g_wakAll) return WakKnown(world);
    const bool found = (g_wakAsk(saves, world) & 0xFF) != 0;
    if (!found && g_wakCount < WAK_MAX) {
        g_wakAll = true;
        Log("world files: all read, %lu worlds", g_wakCount);
    }
    return found;
}
static bool WakApply(u8* ask, u8* id, const void* askFn, const void* idFn) {  // both or none
    const u8* site[2] = {ask, id};
    const void *was[2] = {askFn, idFn}, *now[2] = {(const void*)WakAsk, (const void*)WakId};
    for (int i = 0; i < 2; i++)
        if (site[i][0] != 0xE8 || site[i] + 5 + *(const int*)(site[i] + 1) != was[i])
            return Log("SKIP world files: other code, nothing written"), false;
    *(const void**)&g_wakAsk = askFn, *(const void**)&g_wakId = idFn;
    for (int i = 1; i >= 0; i--) {  // the reader first: without it the asker would trust an empty list
        const DWORD rel = (DWORD)((const u8*)now[i] - (site[i] + 5));
        if (!Write((u8*)site[i] + 1, (const u8*)&rel, 4)) return Log("FAIL world files: VirtualProtect (err %lu)", GetLastError()), false;
    }
    return Log("OK   world files: one walk answers for every world (0x%08X, 0x%08X)", WAK_ASK, WAK_ID), true;
}
static void InstallWorldAsk(const wchar_t* ini) {
    if (!WAK_ASK || !GetPrivateProfileIntW(L"WorldAsk", L"OneWalk", 1, ini)) return;
    WakApply((u8*)(uintptr_t)WAK_ASK, (u8*)(uintptr_t)WAK_ID, (const void*)(uintptr_t)TS3A(0x00AAFDA0), (const void*)(uintptr_t)TS3A(0x005A2110));
}
