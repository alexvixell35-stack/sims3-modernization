// [FoundLevel] (2026-12-26, EA-102): a foundation is found on a lot with a basement too. docs/2072.
//
// World.DoesFoundationExistOnLot (0x7865E0 -> Lot_HasFoundationTile 0xAB81C0) looks through the floor tiles of one level: the first
// width * depth blocks of the lot's tile array. The array starts with the lowest level of the lot (level minus lot+0x17C, 0xAB7F3B), so
// with a basement the search reads the deepest basement, and the answer is no. The scripts use the answer for the floor to show (1 with
// a foundation, else 0) after a move, a household switch or a visit. [disassembly]
// Fix: both calls of the block search 0xAB57A0 (the lot is in ebx) start at the blocks of level 0 and end after them.
// Log "foundation level:".
static const DWORD FDL_NEXT = TS3A(0x00AB57A0), FDL_SITE1 = TS3A(0x00AB827F), FDL_SITE2 = TS3A(0x00AB835A);
struct FoundLevelCounters { volatile LONG mode; LONG asked, basement; };
extern "C" __declspec(dllexport) FoundLevelCounters ts3native_foundlevel = {};
typedef bool(__fastcall* FdlNextFn)(void* tiles, void*, const DWORD* empty, DWORD from, DWORD end, DWORD* block, DWORD* cell);
static FdlNextFn g_fdlNext;

static bool __fastcall FdlNext(void* tiles, const u8* lot, const DWORD* empty, DWORD from, DWORD end, DWORD* block, DWORD* cell) {
    FoundLevelCounters& c = ts3native_foundlevel;
    const LONG lowest = *(const LONG*)(lot + 0x17C);
    if (!from) c.asked++;
    if (lowest < 0 && lowest > -16 && c.mode == 1) {
        const DWORD ground = (DWORD)-lowest * end;  // end = the blocks of one level
        if (!from) c.basement++, from = ground;     // the second call goes on after the last block found
        end += ground;
    }
    return g_fdlNext(tiles, NULL, empty, from, end, block, cell);
}
static __declspec(naked) void FdlNextStub() {
    __asm {
        mov edx, ebx
        jmp FdlNext
    }
}
static void InstallFoundLevel(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"FoundLevel", L"Enabled", 1, ini);  // 2 = installed, switch off
    if (!on || !FDL_NEXT) return;
    g_fdlNext = (FdlNextFn)(uintptr_t)FDL_NEXT;
    const CallSite s[] = {{FDL_SITE1, FDL_NEXT, (void*)FdlNextStub}, {FDL_SITE2, FDL_NEXT, (void*)FdlNextStub}};
    if (PatchCalls("foundation level", s, _countof(s))) ts3native_foundlevel.mode = on == 1;
}
