// [WorldFixes] (2026-12-27, issue #2099): ten small faults of EA's code for lots, roofs, pools, custom objects and stored Sims. docs/2091.
//
// LotEdgeWalls (EA-071). 0xC43270 gives the walls in a rectangle, but leaves out every tile at x = width or y = depth of the lot.
// The wall grid has that extra row and column (made with width + 1 and depth + 1, 0xC45CA0 / 0xC45D10): a wall on the far edge is
// stored nowhere else. Its readers are the rooms of an object's footprint (0x62C370), the placement check (0xB3ECE0) and the nearest
// wall (0xCFFB90). Fix: both compares let the extra row and column through (jge -> jg).
//
// BasementFloorSplit (EA-096). 0xB51090 adds levels to a lot. The bits that say which way a floor tile is split ([+0xA4]) are stored
// from the lowest level up, but the clear of the new rows counts from level 0: with a basement it wipes the top levels that exist.
// The new rows are 0 already (0xB509F0). Fix: the clear is jumped over.
//
// CurvedPoolTile (EA-220). 0xA562C0 tests the four quarters of a floor tile against a curved pool. The loop goes over the four bits, but
// the quarter is picked from the whole mask, so for a full tile (0x0F) the quarter at the x side is tested four times, the others never.
// Fix: its one call (0xA56459) goes to CptTile, which tests the quarter of each bit.
//
// ClassNameLoop (EA-221). 0xD707A0 asks whether a script class name begins with "Sims"; for any other name it calls itself with the same
// name, without end. Fix: such a name is answered with no, which the caller handles (the object gets no script).
//
// TurnedLotFloors (EA-128). 0xA8D960 loads the floor flags of a lot that is placed turned: one byte for a tile, two bits for each quarter
// (i and i + 4). It moves the tiles but not the bits in them: its mask of the four turned bits is always 0xFF. The sisters 0xA94910 and
// 0xA97360 take quarter (rotation + i) & 3 for quarter i. Fix: its one call (0xA9A02A) gets a copy with the bits turned the same way.
//
// OutfitSecondList (EA-130). 0x9CC9E0 stores the texture recipes of an outfit when a Sim is stored outside a save. It copies two lists of
// the outfit (+0x14, +0x38), but both loops walk over the first one: the first is stored twice, the second never. Fix: the second loop
// reads the second list, also when the first is empty.
//
// LightCellGone (EA-121). 0x6A0430 marks the cells of the light grid that hold something which blocks light. In both loops it reads the
// cell (0x6A9760) and only then tests that there is one. Fix: the test comes first.
//
// StairsGroupGone (EA-132). 0xB26F40 shows or hides a modular staircase. It uses the render group it looked up without the test for "not
// found" that its sister 0xB26BB0 makes. Fix: a group that is gone is passed over.
//
// RoofEmptyRow (EA-198). 0xB904C0 joins two rows of roof points. With an empty row its count - 1 wraps and it reads without end. Fix: an
// empty row has nothing to join.
//
// CeilingRoomGone (EA-201). 0xA4F790 brings the ceiling of a room its light map. The room record (0xADBCC0) is null for a number that
// is not in the list, and is used without a test. Fix: nothing is done for such a room.
//
// Every site is compared with the original code first. Log "world fix:". [disassembly; each one run in an emulator, docs/2091]
struct WorldFixCounters { volatile LONG mode; LONG poolAsked, poolOther, turned, turnedTiles; };  // mode: 1 = CurvedPoolTile and TurnedLotFloors act
extern "C" __declspec(dllexport) WorldFixCounters ts3native_worldfix = {};

struct WfPatch { const wchar_t* key; const char* name; DWORD at; u8 was[43], now[43]; size_t n; };
static const WfPatch kWfPatches[] = {
    {L"LotEdgeWalls", "LotEdgeWalls", TS3A(0x00C4339A),
     {0x3B, 0x91, 0x74, 0x01, 0, 0, 0x7D, 0x7B, 0x85, 0xFF, 0x7C, 0x77, 0x3B, 0xB9, 0x78, 0x01, 0, 0, 0x7D, 0x6F},   // cmp edx,[ecx+174h]; jge; test edi,edi; jl; cmp edi,[ecx+178h]; jge
     {0x3B, 0x91, 0x74, 0x01, 0, 0, 0x7F, 0x7B, 0x85, 0xFF, 0x7C, 0x77, 0x3B, 0xB9, 0x78, 0x01, 0, 0, 0x7F, 0x6F}, 20},
    {L"BasementFloorSplit", "BasementFloorSplit", TS3A(0x00B51111),
     {0x7E, 0x31, 0x84, 0xDB, 0x74, 0x3F, 0x8B, 0x86, 0xA4, 0, 0, 0, 0x8B, 0x48, 0x10},  // jle 0xB51144; test bl,bl; je 0xB51156; mov eax,[esi+0A4h]; mov ecx,[eax+10h]
     {0x7E, 0x31, 0x84, 0xDB, 0x74, 0x3F, 0xEB, 0x2B, 0xA4, 0, 0, 0, 0x8B, 0x48, 0x10}, 15},
    {L"ClassNameLoop", "ClassNameLoop", TS3A(0x00D707C0),
     {0x85, 0xC0, 0x74, 0x0D, 0x56, 0xE8, 0xD6, 0xFF, 0xFF, 0xFF},  // test eax,eax; je 0xD707D1; push esi; call 0xD707A0
     {0x85, 0xC0, 0xEB, 0x0D, 0x56, 0xE8, 0xD6, 0xFF, 0xFF, 0xFF}, 10},
    {L"OutfitSecondList", "OutfitSecondList", TS3A(0x009CCABE),  // je past the first loop; the loop; eax, esi = end, begin; cmp; mov edi,eax; je past the second loop
     {0x74, 0x23, 0x8B, 0x44, 0x24, 0x6C, 0x8B, 0x4C, 0x24, 0x68, 0x8B, 0x16, 0x50, 0x51, 0x52, 0x8B, 0xCD, 0xE8, 0x8C, 0xEB, 0xFF, 0xFF,
      0x83, 0xC6, 0x04, 0x3B, 0xF7, 0x75, 0xE5, 0x8B, 0x44, 0x24, 0x1C, 0x8B, 0x74, 0x24, 0x18, 0x3B, 0xF0, 0x8B, 0xF8, 0x74, 0x2A},
     {0x74, 0x1B, 0x8B, 0x44, 0x24, 0x6C, 0x8B, 0x4C, 0x24, 0x68, 0x8B, 0x16, 0x50, 0x51, 0x52, 0x8B, 0xCD, 0xE8, 0x8C, 0xEB, 0xFF, 0xFF,
      0x83, 0xC6, 0x04, 0x3B, 0xF7, 0x75, 0xE5, 0x8B, 0x44, 0x24, 0x40, 0x8B, 0x74, 0x24, 0x3C, 0x3B, 0xF0, 0x8B, 0xF8, 0x74, 0x22}, 43},
    {L"LightCellGone", "LightCellGone (floor)", TS3A(0x006A04B9),  // mov edi,eax; mov eax,[esi+0Ch]; push eax; mov ecx,edi; call 0x6A9760; test al,al; je; test edi,edi; je
     {0x8B, 0xF8, 0x8B, 0x46, 0x0C, 0x50, 0x8B, 0xCF, 0xE8, 0x9A, 0x92, 0, 0, 0x84, 0xC0, 0x74, 0x0D, 0x85, 0xFF, 0x74, 0x09},
     {0x8B, 0xF8, 0x85, 0xFF, 0x74, 0x18, 0x8B, 0x46, 0x0C, 0x50, 0x8B, 0xCF, 0xE8, 0x96, 0x92, 0, 0, 0x84, 0xC0, 0x74, 0x09}, 21},
    {L"LightCellGone", "LightCellGone (objects)", TS3A(0x006A05CB),
     {0x8B, 0xF8, 0x8B, 0x46, 0x0C, 0x50, 0x8B, 0xCF, 0xE8, 0x88, 0x91, 0, 0, 0x84, 0xC0, 0x74, 0x0D, 0x85, 0xFF, 0x74, 0x09},
     {0x8B, 0xF8, 0x85, 0xFF, 0x74, 0x18, 0x8B, 0x46, 0x0C, 0x50, 0x8B, 0xCF, 0xE8, 0x84, 0x91, 0, 0, 0x84, 0xC0, 0x74, 0x09}, 21}};

static bool WfApply(const WfPatch& p, u8* at) {
    if (!Matches(at, p.was, p.n)) return Log("SKIP world fix: %s: other code at 0x%08X, nothing written", p.name, p.at), false;
    if (!Write(at, p.now, p.n)) return Log("FAIL world fix: %s: VirtualProtect at 0x%08X (err %lu)", p.name, p.at, GetLastError()), false;
    return Log("OK   world fix: %s at 0x%08X", p.name, p.at), true;
}

// Three sites have no room for the missing test: a jump to a stub that makes it.
static DWORD g_wfStairsOn = TS3A(0x00B26F9F), g_wfStairsNext = TS3A(0x00B27035);
static __declspec(naked) void WfStairs() {
    __asm {
        mov edx, [esp + 38h]       // the group found for this staircase
        mov ecx, [esp + 0Ch]       // the table
        mov eax, [ecx + 4]
        mov ecx, [ecx + 8]
        cmp edx, [eax + ecx * 4]   // its end mark = not found
        je gone
        mov eax, [edx + 20h]
        jmp dword ptr [g_wfStairsOn]
    gone:
        jmp dword ptr [g_wfStairsNext]
    }
}
static DWORD g_wfRoofOn = TS3A(0x00B904E8), g_wfRoofOut = TS3A(0x00B905D3);
static __declspec(naked) void WfRoof() {
    __asm {
        mov [esp + 4], edx         // points of the next row; edi = points of this row
        test edi, edi
        je none
        cmp edi, edx
        ja none
        jmp dword ptr [g_wfRoofOn]
    none:
        jmp dword ptr [g_wfRoofOut]
    }
}
static DWORD g_wfCeilOn = TS3A(0x00A4F7BE), g_wfCeilOut = TS3A(0x00A4F932);
static __declspec(naked) void WfCeil() {
    __asm {
        mov [esp + 18h], eax       // the room record
        test eax, eax
        je none
        mov eax, [esi + 20h]
        jmp dword ptr [g_wfCeilOn]
    none:
        jmp dword ptr [g_wfCeilOut]
    }
}
struct WfStub { const wchar_t* key; const char* name; DWORD at; u8 was[12]; size_t n; void (*to)(); };
static const WfStub kWfStubs[] = {
    {L"StairsGroupGone", "StairsGroupGone", TS3A(0x00B26F98), {0x8B, 0x54, 0x24, 0x38, 0x8B, 0x42, 0x20}, 7, WfStairs},  // mov edx,[esp+38h]; mov eax,[edx+20h]
    {L"RoofEmptyRow", "RoofEmptyRow", TS3A(0x00B904DC), {0x3B, 0xFA, 0x89, 0x54, 0x24, 0x04, 0x0F, 0x87, 0xEB, 0, 0, 0}, 12, WfRoof},  // cmp edi,edx; mov [esp+4],edx; ja 0xB905D3
    {L"CeilingRoomGone", "CeilingRoomGone", TS3A(0x00A4F7B7), {0x89, 0x44, 0x24, 0x18, 0x8B, 0x46, 0x20}, 7, WfCeil}};  // mov [esp+18h],eax; mov eax,[esi+20h]

static bool WfApplyStub(const WfStub& p, u8* at) {
    if (!Matches(at, p.was, p.n)) return Log("SKIP world fix: %s: other code at 0x%08X, nothing written", p.name, p.at), false;
    u8 now[12];
    memset(now, 0x90, sizeof(now)), now[0] = 0xE9;
    *(DWORD*)(now + 1) = (DWORD)(uintptr_t)p.to - (DWORD)(uintptr_t)at - 5;
    if (!Write(at, now, p.n)) return Log("FAIL world fix: %s: VirtualProtect at 0x%08X (err %lu)", p.name, p.at, GetLastError()), false;
    return Log("OK   world fix: %s at 0x%08X", p.name, p.at), true;
}

static const DWORD CPT_TILE = TS3A(0x00A562C0), CPT_SITE = TS3A(0x00A56459), CPT_POINT = TS3A(0x00A55930);
typedef bool(__fastcall* CptTileFn)(const u8* pool, void*, const signed char* tile, DWORD any);
typedef bool(__fastcall* CptPointFn)(const u8* pool, void*, const float* xy);
static CptTileFn g_cptTile;
static CptPointFn g_cptPoint;

// tile = x, y, level, quarters (1 = y side, 2 = x + 1 side, 4 = y + 1 side, 8 = x side). any: one corner of one quarter inside is enough.
static bool __fastcall CptTile(const u8* pool, void*, const signed char* tile, DWORD any) {
    WorldFixCounters& c = ts3native_worldfix;
    if (c.mode != 1) return g_cptTile(pool, NULL, tile, any);
    if (tile[2] != *(const LONG*)(pool + 8) + 1 || !(tile[3] & 15)) return false;
    static const float kCorner[4][2][2] = {{{0, 0}, {1, 0}}, {{1, 0}, {1, 1}}, {{1, 1}, {0, 1}}, {{0, 1}, {0, 0}}};
    const float x = tile[0], y = tile[1], mid[2] = {x + 0.5f, y + 0.5f};
    const bool one = (any & 0xFF) != 0;
    bool in = !one;
    for (int q = 0; q < 4 && in != one; q++) {
        if (!(tile[3] >> q & 1)) continue;
        const float a[2] = {x + kCorner[q][0][0], y + kCorner[q][0][1]}, b[2] = {x + kCorner[q][1][0], y + kCorner[q][1][1]};
        in = one ? g_cptPoint(pool, NULL, a) || g_cptPoint(pool, NULL, b) || g_cptPoint(pool, NULL, mid)
                 : g_cptPoint(pool, NULL, a) && g_cptPoint(pool, NULL, b) && g_cptPoint(pool, NULL, mid);
        if (!one && !in) break;
    }
    c.poolAsked++;
    return in;
}

static const DWORD TLF_LOAD = TS3A(0x00A8D960), TLF_SITE = TS3A(0x00A9A02A);
typedef void(__fastcall* TlfLoadFn)(void* floors, void*, const u8* grid, const u8* const* data, const u8* placement, LONG width, LONG depth);
static TlfLoadFn g_tlfLoad;

static u8 TlfTurn(u8 b, int rot) {  // quarter i of the turned lot = quarter (rot + i) & 3 of the stored one, in both halves of the byte
    const u8 lo = b & 15, hi = b >> 4;
    return (u8)(((lo >> rot | lo << (4 - rot)) & 15) | ((hi >> rot | hi << (4 - rot)) & 15) << 4);
}
static void __fastcall TlfLoad(void* floors, void*, const u8* grid, const u8* const* data, const u8* placement, LONG width, LONG depth) {
    WorldFixCounters& c = ts3native_worldfix;
    const int rot = *(const LONG*)(placement + 0x54) & 3;
    const LONG levels = *(const LONG*)(grid + 0xC);
    u8* turned = NULL;
    if (c.mode == 1 && rot && levels > 0 && levels < 64 && width > 0 && width < 1024 && depth > 0 && depth < 1024)
        turned = (u8*)HeapAlloc(GetProcessHeap(), 0, (size_t)levels * width * depth);
    if (!turned) return g_tlfLoad(floors, NULL, grid, data, placement, width, depth);
    const LONG n = levels * width * depth;
    LONG changed = 0;
    for (LONG i = 0; i < n; i++) turned[i] = TlfTurn((*data)[i], rot), changed += turned[i] != (*data)[i];
    const u8* const copy = turned;
    g_tlfLoad(floors, NULL, grid, &copy, placement, width, depth);
    HeapFree(GetProcessHeap(), 0, turned);
    c.turned++, c.turnedTiles += changed;
    Log("world fix: a lot of %ld x %ld was placed turned by %d: the floor quarters of %ld tiles turned with it", width, depth, rot, changed);
}

static void InstallWorldFixes(const wchar_t* ini) {
    if (!CPT_TILE) return;  // Steam 1.67 only
    for (const WfPatch& p : kWfPatches)
        if (GetPrivateProfileIntW(L"WorldFixes", p.key, 1, ini)) WfApply(p, (u8*)(uintptr_t)p.at);
    for (const WfStub& p : kWfStubs)
        if (GetPrivateProfileIntW(L"WorldFixes", p.key, 1, ini)) WfApplyStub(p, (u8*)(uintptr_t)p.at);
    g_cptTile = (CptTileFn)(uintptr_t)CPT_TILE, g_cptPoint = (CptPointFn)(uintptr_t)CPT_POINT, g_tlfLoad = (TlfLoadFn)(uintptr_t)TLF_LOAD;
    const CallSite pool = {CPT_SITE, CPT_TILE, (void*)CptTile}, floors = {TLF_SITE, TLF_LOAD, (void*)TlfLoad};
    bool on = false;
    if (GetPrivateProfileIntW(L"WorldFixes", L"CurvedPoolTile", 1, ini)) on |= PatchCalls("world fix: CurvedPoolTile", &pool, 1);
    if (GetPrivateProfileIntW(L"WorldFixes", L"TurnedLotFloors", 1, ini)) on |= PatchCalls("world fix: TurnedLotFloors", &floors, 1);
    if (on) ts3native_worldfix.mode = 1;
}
