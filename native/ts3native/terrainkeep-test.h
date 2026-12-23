// Selftest of [TerrainKeep] (terrainkeep.cpp): kept only for an unmarked detail change with the same lamps; the check measures a change.
static LONG g_tkptDrawn;
static DWORD g_tkptBits[256];
static bool g_tkptChange;
static u8 g_tkptMap[0x40], g_tkptLeaf[0x40], g_tkptLamp[2][0x150];
static DWORD __fastcall TkptBake(u8*, void*, u8*, u8*, u8*, u8*, DWORD, DWORD) { return g_tkptDrawn++, g_tkptBits[0] = g_tkptChange ? 0xFFFFFFFF : 0, 1; }
static void __fastcall TkptDraw(u8*, void*, u8*, DWORD) { TkpBake(NULL, NULL, NULL, NULL, g_tkptMap, g_tkptLeaf, 384, 640); }
static void __stdcall TkptLights(void* v) { for (u8* l : g_tkptLamp) ((TkpVisitFn)(*(const void* const* const*)v)[0])(v, NULL, l); }
static void __fastcall TkptVisit(void* v, void*, u8* light) { TkpVector& o = *(TkpVector*)v; if (light[0]) *o.end++ = (DWORD)(uintptr_t)light; }
struct TkptList { DWORD vt, *begin, *end, *cap, alloc, room[4]; };
static LONG TkptNear() { static const void* const vt[1] = {(void*)TkptVisit}; TkptList l = {}; l.vt = (DWORD)(uintptr_t)vt, l.begin = l.end = l.room, l.cap = l.room + 4; TkpNearLights(&l); return (LONG)(l.end - l.begin); }
static void* __fastcall TkptLock(u8*, void*, void* out, DWORD, DWORD flags) { DWORD* m = (DWORD*)out; return assert(flags == 2), m[0] = (DWORD)(uintptr_t)g_tkptBits, m[1] = 64, m[6] = 32, out; }
static void __fastcall TkptUnlock(u8*, void*, void*) {}
static void TestTerrainKeep() {
    static u8 terrain[0x20], wm[0x1C0], chunk[0xE0];
    g_tkpDraw = TkptDraw, g_tkpBake = TkptBake, g_tkpLights = TkptLights, g_tkpVisit = TkptVisit, g_tkpLock = TkptLock, g_tkpUnlock = TkptUnlock, g_tkpLogAt = GetTickCount();
    TerrainKeepCounters& c = ts3native_terrainkeep;
    *(u8**)(terrain + 0x14) = wm, *(DWORD*)(wm + 0x1B4) = 1, c.mode = 1;
    for (int i = 0; i < 2; i++) {  // lamp 0 reaches the chunk, lamp 1 does not
        float* const r = (float*)(g_tkptLamp[i] + 0x134);
        g_tkptLamp[i][0] = 1, r[0] = 300.0f + 900 * i, r[1] = 600, r[2] = 320.0f + 900 * i, r[3] = 620;
    }
#define TKPT(n, what) (TkpDraw(terrain, NULL, chunk, 0), assert(g_tkptDrawn == n && #what))
    TKPT(1, first), TKPT(2, not created yet);
    *(DWORD*)(g_tkptMap + 0x30) = *(DWORD*)(g_tkptLeaf + 0x30) = 1;
    TKPT(2, kept), assert(c.kept == 1);
    TkptDraw(NULL, NULL, NULL, 0), assert(g_tkptDrawn == 3 && !c.again);  // the sweep of marked chunks draws while the game's marks are not seen
    g_tkpMarks = true, TkptDraw(NULL, NULL, NULL, 0), assert(g_tkptDrawn == 3 && c.again == 1);
    *(DWORD*)(chunk + 0xC) = 384, *(DWORD*)(chunk + 0x10) = 640, TkpMark(chunk), assert(chunk[0x54] == 1);
    TKPT(4, marked by the game), chunk[0x54] = 0, assert(c.marked == 1);
    chunk[0x56] = 1, TKPT(5, a rebuild), chunk[0x56] = 0, g_tkptDrawn = 4;
    assert(TkptNear() == 2), g_tkpNear[0] = g_tkptLamp[0], g_tkpNearN = 1, assert(TkptNear() == 1), g_tkpNearN = -1;
    g_tkptLamp[1][0xF0] = 9, TKPT(4, a far lamp);
    g_tkptLamp[0][0xF0] = 9, TKPT(5, the lamp changed), assert(c.lamps == 1);
    TKPT(5, kept again);
    g_tkptLamp[0][0] = 0, TKPT(6, the lamp went out), assert(c.lamps == 2);
    *(DWORD*)(wm + 0x1B4) = 0, TKPT(7, not live), *(DWORD*)(wm + 0x1B4) = 1;
    g_tkpCheck = 1, TKPT(8, checked), assert(c.checked == 1 && !c.mapDiff);
    TkptDraw(NULL, NULL, NULL, 0), assert(g_tkptDrawn == 9 && c.checked == 2 && !c.againDiff);
    g_tkptChange = true, TKPT(10, checked), assert(c.checked == 3 && c.mapDiff == 1);
    c.mode = 0, TKPT(11, switch off);
#undef TKPT
    assert(TkpLum(0xFFFFFFFF) == 255 && TkpLum(0) == 0);
    memset(&c, 0, sizeof(c)), memset(g_tkpMade, 0, sizeof(g_tkpMade)), g_tkpCheck = g_tkpLines = 0, g_tkpMarks = false, g_tkpDraw = NULL, g_tkpBake = NULL, g_tkpLights = NULL, g_tkpVisit = NULL, g_tkpLock = NULL, g_tkpUnlock = NULL;
    printf("terrain keep: kept for the same lamps only, chunks the game marked draw, the bake gets the near lamps, the check measures a change\n");
}
