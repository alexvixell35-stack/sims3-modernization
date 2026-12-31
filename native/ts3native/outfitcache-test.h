// outfitcache.cpp: the hooks around stand-ins for the game's functions.
static LONG g_octIni, g_octStoreAnswer;
static DWORD g_octFreed, g_octCalls;
static u8 g_octCache[2][0x48];
static const void* g_octArg[8];

static LONG __cdecl OctIniInt(const wchar_t* section, const wchar_t* key, LONG def) {
    assert(!wcscmp(section, L"CAS") && !wcscmp(key, L"SimWorldCompositorCacheSize") && def == 0x20000000);
    return g_octIni;
}
static DWORD __cdecl OctPath(const void* town, const wchar_t* suffix, wchar_t* out, DWORD chars) {
    swprintf_s(out, chars, L"%s%s", (const wchar_t*)town, suffix);
    return 77;
}
static u8* __fastcall OctCtor(u8* self, void*, DWORD a, DWORD b, DWORD limit) {
    assert(a == 1 && b == 0);
    *(DWORD*)(self + 0x38) = limit;
    return self;
}
static DWORD __fastcall OctDrop(u8*, void*, const DWORD*) { return g_octFreed; }
static LONG __fastcall OctStore(u8* self, void*, const DWORD* key, DWORD a, DWORD b, DWORD c, DWORD d, DWORD e, DWORD f) {
    assert(a == 1 && b == 2 && c == 3 && d == 4 && e == 5 && f == 6);
    g_octArg[0] = self, g_octArg[1] = key;
    ++g_octCalls;
    return g_octStoreAnswer;
}
static DWORD __fastcall OctEvict(u8*, void*, DWORD bytes) { Sleep(2); return bytes + 1; }
static DWORD __fastcall OctGap(u8*, void*) { return 4321; }

static void OctOpen(u8* cache, const wchar_t* town, DWORD limit) {  // like 0x5EB9C0
    wchar_t path[256];
    if (town) assert(OcPathHook(town, L"_sims.package", path, 256) == 77 && wcsstr(path, L"_sims.package"));
    assert(OcCtorHook(cache, NULL, 1, 0, limit) == cache && *(const DWORD*)(cache + 0x38) == limit);
}
static void OctDropKey(u8* cache, DWORD id, DWORD freed) {
    const DWORD k[4] = {id, 9, 0x03D843C2, 1};
    g_octFreed = freed;
    assert(OcDropHook(cache, NULL, k) == freed);
}
static void OctStoreKey(u8* cache, DWORD id, LONG answer) {
    const DWORD k[4] = {id, 9, 0x03D843C2, 1};
    g_octStoreAnswer = answer;
    assert(OcStoreHook(cache, NULL, k, 1, 2, 3, 4, 5, 6) == answer && g_octArg[0] == cache && g_octArg[1] == k);
}

static void TestOutfitCache() {
    const LONG gib = 1024 << 20, game = 524288000, savedCap = g_ocCap;
    g_ocIniInt = OctIniInt, g_ocPath = OctPath, g_ocCtor = OctCtor, g_ocDrop = OctDrop, g_ocStore = OctStore, g_ocEvict = OctEvict, g_ocGap = OctGap;

    // the limit: raised, never lowered, "no limit" kept, CapMB clamped so that signed compares stay right
    assert(OcCapBytes(1024) == gib && OcCapBytes(4096) == gib && OcCapBytes(0xFFFFFFFF) == gib && OcCapBytes(600) == 600 << 20 && OcCapBytes(0) == 0);
    assert(gib + 0x100000 > 0);
    g_ocCap = gib;
    const LONG in[] = {game, 0, gib, gib + 1, 0x7FFFFFFF, -1}, want[] = {gib, gib, gib, gib + 1, 0x7FFFFFFF, -1};
    for (int i = 0; i < 6; i++) {
        g_octIni = in[i];
        assert(OcIniIntHook(L"CAS", L"SimWorldCompositorCacheSize", 0x20000000) == want[i]);
    }
    g_ocCap = 0;
    g_octIni = game;
    assert(OcIniIntHook(L"CAS", L"SimWorldCompositorCacheSize", 0x20000000) == game);

    // counting
    g_ocCap = gib;
    memset(&g_oc, 0, sizeof(g_oc));
    memset(g_ocGone, 0, sizeof(g_ocGone));
    g_ocTick = GetTickCount();
    u8 *const sims = g_octCache[0], *const other = g_octCache[1];
    OctStoreKey(sims, 1, 5);  // no town open yet
    assert(g_oc.stores == 0 && g_octCalls == 1);
    OctOpen(sims, NULL, 0x10000000);  // the cache without a town is not counted
    OctStoreKey(sims, 1, 5);
    assert(g_oc.stores == 0 && g_oc.towns == 0);
    OctOpen(sims, L"Isla Paradiso", game);
    assert(g_oc.cache == sims && g_oc.limit == game && g_oc.towns == 1 && g_oc.pending == 0);
    OctStoreKey(sims, 1, 5);
    assert(g_oc.stores == 1 && g_oc.spared == 0);
    OctDropKey(sims, 1, 1000);
    OctStoreKey(sims, 1, -1);  // nothing stored: the key stays evicted
    assert(g_oc.refused == 1 && g_oc.stores == 1);
    OctStoreKey(sims, 1, 5);
    OctStoreKey(sims, 1, 5);  // only once for one eviction
    assert(g_oc.stores == 3 && g_oc.spared == 1 && g_oc.late == 0);
    OctDropKey(sims, 2, 0);  // the record was gone already
    OctDropKey(other, 3, 1000);  // another cache (objects)
    OctStoreKey(sims, 2, 5), OctStoreKey(sims, 3, 5);
    assert(g_oc.evicted == 1 && g_oc.bytes == 1000 && g_oc.spared == 1);

    // the border: exactly the extra room is spared, one byte more is late
    const DWORD more = (DWORD)(gib - game);
    OctDropKey(sims, 4, 100), OctDropKey(sims, 5, more - 100);
    OctStoreKey(sims, 4, 5);
    assert(g_oc.spared == 2 && g_oc.late == 0);
    OctDropKey(sims, 4, 100), OctDropKey(sims, 6, more - 99);
    OctStoreKey(sims, 4, 5);
    assert(g_oc.spared == 2 && g_oc.late == 1);
    OctStoreKey(sims, 6, 5);
    assert(g_oc.spared == 3);

    // the same town again keeps its evictions, another one does not
    OctDropKey(sims, 7, 10), OctDropKey(sims, 8, 10);
    OctOpen(sims, NULL, 0x10000000);
    assert(g_oc.cache == NULL);
    OctOpen(other, L"Isla Paradiso", game);
    OctStoreKey(other, 7, 5);
    assert(g_oc.spared == 4);
    OctOpen(sims, L"Bridgeport", game);
    OctStoreKey(sims, 8, 5);
    assert(g_oc.spared == 4 && g_oc.late == 1 && g_oc.bytes == 0 && g_oc.towns == 3);

    // a game limit that is not below CapMB: nothing to spare
    OctOpen(sims, L"Bridgeport", 0xFFFFFFFF);
    OctDropKey(sims, 9, 10);
    OctStoreKey(sims, 9, 5);
    assert(g_oc.spared == 4 && g_oc.late == 2);

    // more keys than slots: the oldest is forgotten
    OctOpen(sims, L"Sunset Valley", game);
    for (DWORD i = 0; i <= (DWORD)kOcKeys; i++) OctDropKey(sims, 1000 + i, 1);
    assert(g_oc.lost == 1);
    OctStoreKey(sims, 1000, 5);
    assert(g_oc.spared == 4);
    OctStoreKey(sims, 1001, 5), OctStoreKey(sims, 1000 + kOcKeys, 5);
    assert(g_oc.spared == 6);
    OctDropKey(sims, 1002, 1);  // a key that is still noted moves, no slot is used
    assert(g_oc.lost == 1);

    // answers and time of the loop, the minute line
    assert(OcEvictHook(sims, NULL, 41) == 42 && OcGapHook1(sims, NULL) == 4321 && OcGapHook2(sims, NULL) == 4321);
    assert(g_oc.passes == 1 && g_oc.evictQpc > 0 && g_oc.writeQpc >= 0 && OcMs(g_oc.evictQpc) >= 1);
    g_ocTick = GetTickCount() - 60000u;
    OcLine();
    assert(GetTickCount() - g_ocTick < 60000u);

    memset(&g_oc, 0, sizeof(g_oc));
    memset(g_ocGone, 0, sizeof(g_ocGone));
    g_ocCap = savedCap;
    g_ocIniInt = (OcIniIntFn)(uintptr_t)OC_INI_INT, g_ocPath = (OcPathFn)(uintptr_t)OC_PATH, g_ocCtor = (OcCtorFn)(uintptr_t)OC_CTOR;
    g_ocDrop = (OcDropFn)(uintptr_t)OC_DROP, g_ocStore = (OcStoreFn)(uintptr_t)OC_STORE, g_ocEvict = (OcEvictFn)(uintptr_t)OC_EVICT;
    g_ocGap = (OcGapFn)(uintptr_t)OC_GAP;
}
