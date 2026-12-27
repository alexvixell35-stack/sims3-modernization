// Selftest of [WorldFixes] (worldfix.cpp, docs/2091): the byte patches, the three stubs, the four quarters of a full pool tile, the turned floor bits.
static float g_wfxMin;         // CptPoint stand-in: inside = x at or past this
static bool __fastcall WfxPoint(const u8*, void*, const float* p) { return p[0] >= g_wfxMin; }
static bool __fastcall WfxTile(const u8*, void*, const signed char*, DWORD) { return g_wfxMin = -1, false; }
static u8 g_wfxSeen[8];
static void __fastcall WfxLoad(void*, void*, const u8*, const u8* const* data, const u8*, LONG width, LONG depth) { memcpy(g_wfxSeen, *data, width * depth); }
// The code around a stub site: sets up what the game has there, goes through the patched site, and says where it came out.
static DWORD g_wfxOut, g_wfxEax, g_wfxEdx, g_wfxSlot, g_wfxSp;
static u8* g_wfxSite;
static __declspec(naked) void WfxOn() { __asm { mov g_wfxOut, 1 } __asm { mov g_wfxEax, eax } __asm { jmp dword ptr [g_wfxSp] } }
static __declspec(naked) void WfxGone() { __asm { mov g_wfxOut, 2 } __asm { mov g_wfxEax, eax } __asm { jmp dword ptr [g_wfxSp] } }
#pragma warning(push)
#pragma warning(disable : 4740 4731)  // the jump back into the asm block is meant
static DWORD WfxRun(DWORD inA, DWORD inD, DWORD inDi, DWORD inSi, DWORD s0C, DWORD s38, int slot) {
    g_wfxOut = 0, g_wfxEax = 0, g_wfxSlot = 0;
    DWORD before = 0, after = 0;
    __asm {
        pushad
        mov eax, inA
        mov edx, inD
        mov edi, inDi
        mov esi, inSi
        mov ecx, s38
        mov ebx, s0C
        mov before, esp
        sub esp, 40h
        mov [esp + 38h], ecx
        mov [esp + 0Ch], ebx
        mov ebx, offset back
        mov g_wfxSp, ebx
        jmp dword ptr [g_wfxSite]
    back:
        mov ecx, slot
        mov ecx, [esp + ecx]
        mov g_wfxSlot, ecx
        add esp, 40h
        mov after, esp
        popad
    }
    assert(before == after);
    return g_wfxOut;
}
#pragma warning(pop)
static void TestWorldFixStubs() {
    u8* const code = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    DWORD* const ends[3][2] = {{&g_wfStairsOn, &g_wfStairsNext}, {&g_wfRoofOn, &g_wfRoofOut}, {&g_wfCeilOn, &g_wfCeilOut}};
    g_wfxSite = code;
    for (int i = 0; i < 3; i++) {
        const WfStub& p = kWfStubs[i];
        const DWORD was[2] = {*ends[i][0], *ends[i][1]};
        assert(!was[0] || was[0] == p.at + (i == 1 ? 12 : 7));  // goes on right after the code it replaces
        memcpy(code, p.was, 12), code[1] ^= 1;
        assert(!WfApplyStub(p, code) && code[1] == (p.was[1] ^ 1) && code[0] == p.was[0]);  // other code: left alone
        memcpy(code, p.was, 12);
        assert(WfApplyStub(p, code) && code[0] == 0xE9 && code[p.n - 1] == 0x90);
        *ends[i][0] = (DWORD)(uintptr_t)WfxOn, *ends[i][1] = (DWORD)(uintptr_t)WfxGone;
        if (i == 0) {
            DWORD node[9] = {}, buckets[4] = {0, 1, 2, 0xFFFFFFFF}, table[3] = {0, (DWORD)(uintptr_t)buckets, 3};
            node[8] = 0x1234;
            assert(WfxRun(0, 0, 0, 0, (DWORD)(uintptr_t)table, (DWORD)(uintptr_t)node, 0) == 1 && g_wfxEax == 0x1234);
            assert(WfxRun(0, 0, 0, 0, (DWORD)(uintptr_t)table, 0xFFFFFFFF, 0) == 2);  // EA's code reads 0x1F here
        } else if (i == 1) {
            assert(WfxRun(0, 5, 3, 0, 0, 0, 4) == 1 && g_wfxSlot == 5 && WfxRun(0, 3, 3, 0, 0, 0, 4) == 1);
            assert(WfxRun(0, 3, 5, 0, 0, 0, 4) == 2 && WfxRun(0, 3, 0, 0, 0, 0, 4) == 2 && WfxRun(0, 0, 0, 0, 0, 0, 4) == 2);
        } else {
            DWORD me[9] = {};
            me[8] = 0x77;
            assert(WfxRun(0x500, 0, 0, (DWORD)(uintptr_t)me, 0, 0, 0x18) == 1 && g_wfxEax == 0x77 && g_wfxSlot == 0x500);
            assert(WfxRun(0, 0, 0, (DWORD)(uintptr_t)me, 0, 0, 0x18) == 2);
        }
        *ends[i][0] = was[0], *ends[i][1] = was[1];
    }
    VirtualFree(code, 0, MEM_RELEASE);
}
static void TestWorldFixes() {
    WorldFixCounters& c = ts3native_worldfix;
    for (const WfPatch& p : kWfPatches) {
        u8 code[43] = {}, before[43];
        int changed = 0;
        memcpy(code, p.was, p.n);
        assert(WfApply(p, code) && !memcmp(code, p.now, p.n));
        for (size_t i = 0; i < p.n; i++) changed += p.was[i] != p.now[i];
        assert(changed > 0 && changed <= (p.n == 21 ? 19 : 4));
        code[0] ^= 1, memcpy(before, code, 43);
        assert(!WfApply(p, code) && !memcmp(code, before, 43));  // other code: left alone
    }
    // the jumps land where the comments say
    assert(kWfPatches[1].now[7] == 0x00B51144 - 0x00B51119 && kWfPatches[2].now[3] == 0x00D707D1 - 0x00D707C4);
    assert(kWfPatches[3].now[1] == 0x009CCADB - 0x009CCAC0 && kWfPatches[3].now[42] == 0x009CCB0B - 0x009CCAE9);
    for (int i = 4; i < 6; i++) {  // both calls still go to 0x6A9760, both jumps to the end of the block
        const DWORD at = i == 4 ? 0x006A04B9 : 0x006A05CB, end = at + 0x1E;
        assert(at + 13 + *(const DWORD*)(kWfPatches[i].was + 9) == 0x006A9760 && at + 17 + *(const DWORD*)(kWfPatches[i].now + 13) == 0x006A9760);
        assert(at + 17 + kWfPatches[i].was[16] == end && at + 6 + kWfPatches[i].now[5] == end && at + 21 + kWfPatches[i].now[20] == end);
    }
    TestWorldFixStubs();

    u8 pool[16] = {};
    *(LONG*)(pool + 8) = 0;
    g_cptPoint = WfxPoint, g_cptTile = WfxTile, c.mode = 1;
    const auto tile = [&](u8 quarters, float from, DWORD any, u8 level = 1) {
        const signed char t[4] = {5, 7, (signed char)level, (signed char)quarters};
        g_wfxMin = from;
        return CptTile(pool, NULL, t, any);
    };
    assert(tile(15, 6, 1) && !tile(15, 6.1f, 1));               // only the x + 1 side is inside: EA's code said no
    assert(tile(2, 6, 1) && !tile(8, 6, 1) && tile(1, 6, 1) && tile(4, 6, 1));
    assert(tile(15, 5, 0) && !tile(15, 5.5f, 0) && tile(2, 5.5f, 0) && !tile(8, 5.5f, 0));
    assert(!tile(0, 5, 1) && !tile(0, 5, 0) && !tile(15, 5, 1, 2));  // no quarter, other level
    c.mode = 0;
    assert(!tile(15, 5, 1) && g_wfxMin == -1);                   // switch off: the game's function

    assert(TlfTurn(0x12, 0) == 0x12 && TlfTurn(0x11, 1) == 0x88 && TlfTurn(0x12, 1) == 0x81 && TlfTurn(0x4F, 2) == 0x1F && TlfTurn(0x13, 3) == 0x26);
    for (int b = 0; b < 256; b++)
        for (int rot = 0; rot < 4; rot++)
            for (int i = 0; i < 4; i++) assert((TlfTurn((u8)b, rot) >> i & 0x11) == (b >> ((rot + i) & 3) & 0x11));
    u8 grid[16] = {}, placement[0x58] = {};
    const u8 stored[6] = {0x11, 0x0F, 0xFF, 0, 0x21, 0x84};
    const u8* data = stored;
    *(LONG*)(grid + 0xC) = 1, *(LONG*)(placement + 0x54) = 1;
    g_tlfLoad = WfxLoad, c.mode = 1;
    TlfLoad(NULL, NULL, grid, &data, placement, 3, 2);
    for (int i = 0; i < 6; i++) assert(g_wfxSeen[i] == TlfTurn(stored[i], 1));
    assert(c.turned == 1 && c.turnedTiles == 3 && data == stored);
    *(LONG*)(placement + 0x54) = 4;                               // not turned
    TlfLoad(NULL, NULL, grid, &data, placement, 3, 2);
    assert(!memcmp(g_wfxSeen, stored, 6) && c.turned == 1);
    memset(&c, 0, sizeof(c)), g_cptPoint = NULL, g_cptTile = NULL, g_tlfLoad = NULL;
    printf("world fixes: byte patches, three stubs, pool tile quarters, floor quarters of a turned lot\n");
}
