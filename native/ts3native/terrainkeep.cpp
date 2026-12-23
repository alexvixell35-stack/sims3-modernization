// [TerrainKeep] (2026-12-23): a terrain chunk keeps its light map when only its detail level changes. Included by ts3native.cpp after
// simcompq.cpp.
//
// Each 256 m chunk of the ground has composited textures: Mix, Color, Lightmap (+0xD8), WorldLeaf (+0xDC). 0xC7E7A0 draws them again,
// reads them back from the GPU and packs them on the thread that draws. It leaves early when all four exist and nothing marked the
// chunk (+0x54), but in live play (WorldManager +0x1B4) Mix and Color are never created, so it never leaves early. 0xC83060 calls it
// at every change of a chunk's detail level, so a moving camera draws the light map of chunk after chunk again.
// [measured, Icopolis 1222y, moving camera: 20 ms a chunk, up to 35; the world service has 39 frames a minute of 12 ms and more]
// Fix: every draw (0xC25A90, all paths) notes the lamps the map was made from: the bake's own visitor (0xC29620, so Apex's change of its
// light test counts too) over all lights, those that reach the chunk. A detail change keeps the maps when these lamps are the same and
// nothing marked the chunk (+0x54 textures, +0x55 and +0x56 rebuild: dusk, Apex's relight, edits).
// Check=N: every Nth kept chunk is drawn all the same and both maps compared (first 64 pixel rows, brightness 0 to 255 of the block
// colours): 100 of 100 equal (1223b). So a chunk marked by Apex's relight is kept too while its lamps are the same. The game's own
// marks (0xC853B0: world edits, the +0x56 rebuild) say that more than lamps changed: always drawn.
// One light list per draw: the walk over all lights of the town (cache misses) was 2 of 11 ms, and the bake walked them again. Now
// the reach is tested first, and the bake gets the lamps that reach the chunk; it skips all others itself (0xC2948F). Log "terrain keep:". Runtime switch: export ts3native_terrainkeep (--ab terrainkeep).
static const DWORD TKP_SITE = TS3A(0x00C8307E), TKP_DRAW = TS3A(0x00C7E7A0), TKP_BAKESITE = TS3A(0x00C7E973), TKP_BAKE = TS3A(0x00C25A90), TKP_LIGHTS = TS3A(0x006ACF70),
                   TKP_VISIT = TS3A(0x00C29620), TKP_LOCK = TS3A(0x00618DF0), TKP_UNLOCK = TS3A(0x00619160),
                   TKP_NEARSITE = TS3A(0x00C293F0), TKP_MARK = TS3A(0x00C853B0), TKP_EDIT1 = TS3A(0x00C7EC24), TKP_EDIT2 = TS3A(0x00C7EC8A), TKP_EDIT3 = TS3A(0x00C7EC96), TKP_REBUILD = TS3A(0x00C85093);
struct TerrainKeepCounters { volatile LONG mode; LONG asked, kept, drawn, drawUs, drawMaxUs, marked, lamps, listUs, checked, mapDiff, leafDiff, again, againDiff, off, offUs; };
extern "C" __declspec(dllexport) TerrainKeepCounters ts3native_terrainkeep = {};
struct TkpVector { DWORD vt, *begin, *end, *cap, alloc; };  // the bake's visitor object
struct TkpVisitor { const void* const* vt; float x0, z0, x1, z1; DWORD sum, count; };
struct TkpEntry { DWORD x, z, sum, count; u8 *map, *leaf; };
struct TkpBits { DWORD n, block, bits[16384]; };
typedef void(__fastcall* TkpDrawFn)(u8* terrain, void*, u8* chunk, DWORD force);
typedef DWORD(__fastcall* TkpBakeFn)(u8* comp, void*, u8* mix, u8* color, u8* map, u8* leaf, DWORD x, DWORD z);
typedef void(__stdcall* TkpLightsFn)(void* visitor);
typedef void(__fastcall* TkpVisitFn)(void* visitor, void*, u8* light);
typedef void*(__fastcall* TkpLockFn)(u8* tex, void*, void* out, DWORD level, DWORD flags);
typedef void(__fastcall* TkpUnlockFn)(u8* tex, void*, void* out);
static TkpDrawFn g_tkpDraw;
static TkpBakeFn g_tkpBake;
static TkpLightsFn g_tkpLights;
static TkpVisitFn g_tkpVisit;
static TkpLockFn g_tkpLock;
static TkpUnlockFn g_tkpUnlock;
static TkpEntry g_tkpMade[256];  // by chunk place, 16 x 16 chunks; a collision only draws once more
static TkpBits g_tkpWas[2], g_tkpIs;
static bool g_tkpDetail;  // render thread: inside a detail change of an unmarked chunk
static bool g_tkpMust;    // render thread: inside a draw that has another reason than lamps
static bool g_tkpMarks;   // the game's own marks are seen, so a marked chunk may be kept
static u8* g_tkpNear[2048];
static LONG g_tkpNearN = -1;  // render thread: the lamps that reach the chunk being baked, -1 = no list
static LONG g_tkpCheck, g_tkpLines;
static DWORD g_tkpLogAt;

static void __fastcall TkpLight(TkpVisitor* v, void*, u8* light) {
    const float* const r = (float*)(light + 0x134);
    if (r[0] > v->x1 || r[2] < v->x0 || r[1] > v->z1 || r[3] < v->z0) return;
    static DWORD slot;
    TkpVector one = {0, &slot, &slot, &slot + 1, 0};
    g_tkpVisit(&one, NULL, light);
    if (one.end == one.begin) return;  // not in the bake
    if (v->count < _countof(g_tkpNear)) g_tkpNear[v->count] = light;
    DWORD h = 2166136261u;
    for (int o = 0xF0; o < 0x134; o += 4)
        if (o < 0x100 || o >= 0x120) h = (h ^ *(DWORD*)(light + o)) * 16777619u;  // colour, place, range
    h = (h ^ *(DWORD*)(light + 0x10)) * 16777619u, h = (h ^ (*(DWORD*)(light + 0xD0) != 0)) * 16777619u;  // strength, upper storey
    v->sum += h, v->count++;
}
static const void* const g_tkpVt[1] = {(void*)TkpLight};
static void __stdcall TkpNearLights(void* visitor) {  // render thread, the bake asks for its lamps
    if (g_tkpNearN < 0) return g_tkpLights(visitor);
    for (LONG i = 0; i < g_tkpNearN; i++) g_tkpVisit(visitor, NULL, g_tkpNear[i]);
}
static TkpEntry& TkpPlace(DWORD x, DWORD z) { return g_tkpMade[(x >> 8 & 15) | (z >> 8 & 15) << 4]; }
static void __fastcall TkpMark(u8* chunk) {  // the game's own mark
    TkpPlace(*(DWORD*)(chunk + 0xC), *(DWORD*)(chunk + 0x10)).map = NULL;
    chunk[0x54] = 1;
}

static void TkpRead(u8* tex, TkpBits& b) {
    DWORD m[10] = {};
    b.n = 0;
    g_tkpLock(tex, NULL, m, 0, 2);  // 2 = read only
    if (!m[0]) return;
    b.block = m[6] ? m[1] / ((m[6] + 3) / 4) : 0;  // 8 or 16 bytes a block of 4 x 4 pixels
    const DWORD n = Clamp((int)m[1], 0, 4096) * 16;
    if ((b.block == 8 || b.block == 16) && Readable((void*)(uintptr_t)m[0], n)) memcpy(b.bits, (void*)(uintptr_t)m[0], n), b.n = n;
    g_tkpUnlock(tex, NULL, m);
}
static LONG TkpLum(DWORD c) { return (LONG)((2 * (c >> 11 & 31) + (c >> 5 & 63) + 2 * (c & 31) + 2 * (c >> 27) + (c >> 21 & 63) + 2 * (c >> 16 & 31)) * 255 / 374); }
struct TkpDelta { LONG blocks, changed, sum, max; };
static TkpDelta TkpCompare(const TkpBits& a, const TkpBits& b) {
    TkpDelta d = {};
    if (a.n != b.n || a.block != b.block || !a.n) return d;
    for (DWORD o = (a.block - 8) / 4; o + 2 <= a.n / 4; o += a.block / 4) {
        const LONG v = labs(TkpLum(a.bits[o]) - TkpLum(b.bits[o]));
        d.blocks++, d.changed += v > 2, d.sum += v;
        if (v > d.max) d.max = v;
    }
    return d;
}
static DWORD __fastcall TkpBake(u8* comp, void*, u8* mix, u8* color, u8* map, u8* leaf, DWORD x, DWORD z) {  // render thread
    TerrainKeepCounters& c = ts3native_terrainkeep;
    TkpEntry& e = TkpPlace(x, z);
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    if (!c.mode) {
        e.map = NULL;
        const DWORD r = g_tkpBake(comp, NULL, mix, color, map, leaf, x, z);
        return c.off++, c.offUs += UsSince(t0), r;
    }
    TkpVisitor v = {g_tkpVt, (float)x - 144, (float)z - 144, (float)x + 144, (float)z + 144, 0, 0};
    g_tkpLights(&v);
    c.listUs += UsSince(t0);
    const TkpEntry is = {x, z, v.sum, v.count, map, leaf};
    const bool ready = map && leaf && *(DWORD*)(map + 0x30) && *(DWORD*)(leaf + 0x30), was = e.x == x && e.z == z && e.map == map && e.leaf == leaf;
    if (g_tkpDetail && ready && was && (e.sum != v.sum || e.count != v.count)) c.lamps++;
    // no Mix and no Color = live play
    const bool keep = ready && !memcmp(&e, &is, sizeof(e)) && (g_tkpDetail || (g_tkpMarks && !g_tkpMust && !mix && !color)), again = keep && !g_tkpDetail;
    const bool check = keep && g_tkpCheck && (c.kept + 1) % g_tkpCheck == 0;
    if (keep) c.kept++, c.again += again;
    if (keep && !check) return 1;
    if (check) TkpRead(map, g_tkpWas[0]), TkpRead(leaf, g_tkpWas[1]);
    QueryPerformanceCounter(&t0);
    g_tkpNearN = v.count <= _countof(g_tkpNear) ? (LONG)v.count : -1;
    const DWORD r = g_tkpBake(comp, NULL, mix, color, map, leaf, x, z);
    g_tkpNearN = -1;
    const LONG us = UsSince(t0);
    e = is;
    if (!keep) {
        c.drawn++, c.drawUs += us;
        if (us > c.drawMaxUs) c.drawMaxUs = us;
    }
    if (!check) return r;
    TkpRead(map, g_tkpIs);
    const TkpDelta a = TkpCompare(g_tkpWas[0], g_tkpIs);
    TkpRead(leaf, g_tkpIs);
    const TkpDelta b = TkpCompare(g_tkpWas[1], g_tkpIs);
    c.checked++, c.mapDiff += a.changed != 0, c.leafDiff += b.changed != 0, c.againDiff += again && (a.changed || b.changed);
    const LONG an = a.blocks + !a.blocks, bn = b.blocks + !b.blocks;
    if (g_tkpLines++ < 100)
        Log("terrain keep check%s: chunk %lu %lu, lamps %lu: light map %ld of %ld blocks changed, mean %ld.%02ld max %ld; leaves %ld of %ld, mean %ld.%02ld max %ld", again ? " again" : "", x, z, v.count, a.changed, a.blocks,
            a.sum / an, a.sum * 100 / an % 100, a.max, b.changed, b.blocks, b.sum / bn, b.sum * 100 / bn % 100, b.max);
    return r;
}
static void __fastcall TkpDraw(u8* terrain, void*, u8* chunk, DWORD force) {  // render thread, a detail change
    TerrainKeepCounters& c = ts3native_terrainkeep;
    const u8* const wm = *(u8**)(terrain + 0x14);
    const bool marked = chunk[0x54] || chunk[0x55] || chunk[0x56];
    c.asked++, c.marked += marked;
    g_tkpDetail = !(BYTE)force && wm && *(DWORD*)(wm + 0x1B4) && !marked;
    g_tkpMust = (BYTE)force || !wm || !*(DWORD*)(wm + 0x1B4) || chunk[0x56];
    g_tkpDraw(terrain, NULL, chunk, force);
    g_tkpDetail = g_tkpMust = false;
    const DWORD now = GetTickCount();
    if (now - g_tkpLogAt < 30000) return;
    g_tkpLogAt = now;
    Log("terrain keep: mode %ld, detail changes %ld, maps kept %ld (marked chunks %ld) drawn %ld in %ld ms (max %ld.%ld); marked %ld, lamps changed %ld, lamp lists %ld ms; checked %ld, light map differs %ld, leaves %ld, marked %ld; switched off: drawn %ld in %ld ms", c.mode, c.asked,
        c.kept, c.again, c.drawn, c.drawUs / 1000, c.drawMaxUs / 1000, c.drawMaxUs / 100 % 10, c.marked, c.lamps, c.listUs / 1000, c.checked, c.mapDiff, c.leafDiff, c.againDiff, c.off, c.offUs / 1000);
}

static void InstallTerrainKeep(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"TerrainKeep", L"Enabled", 1, ini);  // 2 = installed, switch off
    if (!on || !TKP_SITE || !TKP_BAKESITE || !TKP_LIGHTS || !TKP_VISIT || !TKP_LOCK || !TKP_UNLOCK) return;
    g_tkpDraw = (TkpDrawFn)(uintptr_t)TKP_DRAW, g_tkpBake = (TkpBakeFn)(uintptr_t)TKP_BAKE, g_tkpLights = (TkpLightsFn)(uintptr_t)TKP_LIGHTS, g_tkpVisit = (TkpVisitFn)(uintptr_t)TKP_VISIT;
    g_tkpLock = (TkpLockFn)(uintptr_t)TKP_LOCK, g_tkpUnlock = (TkpUnlockFn)(uintptr_t)TKP_UNLOCK;
    g_tkpCheck = GetPrivateProfileIntW(L"TerrainKeep", L"Check", 0, ini);
    const CallSite s[] = {{TKP_SITE, TKP_DRAW, (void*)TkpDraw}, {TKP_BAKESITE, TKP_BAKE, (void*)TkpBake}};
    if (!PatchCalls("terrain keep", s, 2)) return;
    const CallSite near1[] = {{TKP_NEARSITE, TKP_LIGHTS, (void*)TkpNearLights}};
    const CallSite marks[] = {{TKP_EDIT1, TKP_MARK, (void*)TkpMark}, {TKP_EDIT2, TKP_MARK, (void*)TkpMark}, {TKP_EDIT3, TKP_MARK, (void*)TkpMark}, {TKP_REBUILD, TKP_MARK, (void*)TkpMark}};
    if (near1[0].site) PatchCalls("terrain keep lamps of the bake", near1, 1);
    g_tkpMarks = marks[0].target && marks[0].site && marks[1].site && marks[2].site && marks[3].site && PatchCalls("terrain keep marks", marks, 4);
    ts3native_terrainkeep.mode = on == 1 ? 1 : 0;
    Log("terrain keep: a chunk whose detail level changes keeps its light map while its lamps stay the same (switch %ld, check 1 in %ld)", ts3native_terrainkeep.mode, g_tkpCheck);
}
