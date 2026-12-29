// [StiltPlace] Enabled (default 1), docs/2994. A foundation or deck without posts is placed beside a stilted one. EA (0xCAECA0) takes away
// the posts in the new rectangle (0xCA7E00) BEFORE it writes the new tiles, with the test for neighbours off, so the posts on the shared side
// go as well: the stilted foundation hangs in the air there, also after the new one is gone again. When something is taken away (0xCAEF90) EA
// writes the tiles first and tests the neighbours. Now placing does the same: the call at 0xCAEDA9 is kept back until the last call of
// 0xCAECA0 at 0xCAEF5F. [verified, capstone; seen in game]
static const DWORD STP_REMOVE_SITE = TS3A(0x00CAEDA9), STP_REMOVE = TS3A(0x00CA7E00), STP_END_SITE = TS3A(0x00CAEF5F), STP_END = TS3A(0x00CA76B0);
struct StpCell { u8 x, z, level, pad; };  // a corner of the rectangle, 3 bytes used
typedef char(__cdecl* StpRemoveFn)(DWORD lot, const StpCell* a, const StpCell* b, DWORD diagonal, DWORD neighbours, DWORD undo, DWORD last);
static StpRemoveFn g_stpRemove;
static void(__cdecl* g_stpEnd)(DWORD lot, DWORD);
static struct { DWORD frame, lot, diagonal, undo, last; StpCell a, b; } g_stpKept;  // frame 0 = nothing kept back; placing: main thread only

static __declspec(noinline) char __cdecl StpKeepBack(DWORD lot, const StpCell* a, const StpCell* b, DWORD diagonal, DWORD, DWORD undo, DWORD last) {
    g_stpKept = {(DWORD)(uintptr_t)_AddressOfReturnAddress() + 0x20, lot, diagonal, undo, last, *a, *b};  // esp of 0xCAECA0 below its 7 arguments
    return 1;                                                                                         // the answer is not read
}
static __declspec(noinline) void __cdecl StpEnd(DWORD lot, DWORD arg) {
    const DWORD frame = (DWORD)(uintptr_t)_AddressOfReturnAddress() + 0xC;
    const bool mine = g_stpKept.frame == frame && g_stpKept.lot == lot;
    g_stpKept.frame = 0;
    if (mine && *(const u8*)(uintptr_t)(frame + 0x12))  // were the tiles written (0xCAEEAE)?
        g_stpRemove(lot, &g_stpKept.a, &g_stpKept.b, g_stpKept.diagonal, 1, g_stpKept.undo, g_stpKept.last);
    g_stpEnd(lot, arg);
}
// The end first: if the second write fails, nothing is ever kept back and EA's order stays.
static bool StpPatch(DWORD remove, DWORD removeFn, DWORD end, DWORD endFn) {
    static const u8 result[] = {0x88, 0x44, 0x24, 0x12};  // mov [esp+12h], al behind the write of the tiles
    if (!FpCallOk(remove, removeFn) || !FpCallOk(end, endFn) || !Matches((u8*)(uintptr_t)remove + 0x105, result, 4)) return false;
    g_stpRemove = (StpRemoveFn)(uintptr_t)removeFn, g_stpEnd = (void(__cdecl*)(DWORD, DWORD))(uintptr_t)endFn;
    return FpRedirect(end, (const void*)&StpEnd) && FpRedirect(remove, (const void*)&StpKeepBack);
}
static void InstallStiltPlace(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"StiltPlace", L"Enabled", 1, ini)) return;
    Log("stilt place: %s", StpPatch(STP_REMOVE_SITE, STP_REMOVE, STP_END_SITE, STP_END) ? "installed" : "SKIP, other game code");
}
