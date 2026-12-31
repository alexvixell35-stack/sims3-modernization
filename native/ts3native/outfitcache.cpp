// [OutfitCache]: size limit of the per-town disk cache of composed Sim textures (WorldCaches\<town>_sims.package).
// Included by ts3native.cpp after savewrite.cpp (PatchCalls, CallSite).
//
// Facts this relies on [verified disassembly, Steam 1.67]:
//   - SimCompositorCache_Open 0x5EB9C0: with a town, 0x5BB4D0(town, L"_sims.package", path, 256) makes the file name, then
//     the call at 0x5EBA4C reads [CAS] SimWorldCompositorCacheSize through 0x58ABA0(section, key, default) (cdecl). The value
//     goes to the constructor 0x5BBB70 (thiscall, 3 arguments, call at 0x5EBA78) as the last argument and stays in
//     cache+0x38. Without a town the call at 0x5EBA23 reads SimCompositorCacheSize: that one is left alone.
//   - cache+0x38 is read as the package limit (0x5BC7BD), the trim limit at open (0x5BC8A2, 0x5BC971 signed) and limit / 4 =
//     the most one eviction pass asks for (0x5BBA46, 0x5BC993). The signed compares are safe up to 1 GiB.
//   - cache+0x10 is the list of composite keys (16 bytes: instance lo, hi, type 0x03D843C2, group), last used first. Only
//     0x5BBFF0 (new composite, thiscall, 7 arguments, first = the key, -1 = nothing stored), 0x5BBFB0 (hit) and two
//     thumbnail paths put a key in front. 0x5BB8B0 takes keys from the tail and drops each through 0x5BB6A0 (call at
//     0x5BB923, thiscall, returns the bytes freed: the composite record and its textures).
//   - The store 0x5BB970 repeats while the largest gap in the package (0x4A6EE0) is smaller than the record: evict (call at
//     0x5BBA61), largest gap (0x5BBA6D), write the key list and commit, largest gap (0x5BBA8F).
//
// Enabled: 1 = the limit is raised to CapMB (never lowered); it counts from the next time a town's cache is opened.
//          2 = count only: the game keeps its limit. A composite that is made again after its key was evicted would have been
//          spared by a CapMB cache when no more than (CapMB - the game's limit) was evicted since ("spared"), else "too late".
// Going back from 1 to a smaller limit makes the game trim the file record by record at the next load: delete the file then.

static const DWORD OC_INI_INT = TS3A(0x0058ABA0), OC_INI_SITE = TS3A(0x005EBA4C);
static const DWORD OC_PATH = TS3A(0x005BB4D0), OC_PATH_SITE = TS3A(0x005EBA38);
static const DWORD OC_CTOR = TS3A(0x005BBB70), OC_CTOR_SITE = TS3A(0x005EBA78);
static const DWORD OC_DROP = TS3A(0x005BB6A0), OC_DROP_SITE = TS3A(0x005BB923);
static const DWORD OC_STORE = TS3A(0x005BBFF0), OC_STORE_SITE1 = TS3A(0x005E081A), OC_STORE_SITE2 = TS3A(0x005E0930),
                   OC_STORE_SITE3 = TS3A(0x005EBEAF), OC_STORE_SITE4 = TS3A(0x005EBF7E);
static const DWORD OC_EVICT = TS3A(0x005BB8B0), OC_EVICT_SITE = TS3A(0x005BBA61);
static const DWORD OC_GAP = TS3A(0x004A6EE0), OC_GAP_SITE1 = TS3A(0x005BBA6D), OC_GAP_SITE2 = TS3A(0x005BBA8F);
static const DWORD OC_LIMIT_READ = TS3A(0x005BBA46), OC_AFTER_INI = TS3A(0x005EBA51);
static const u8 kOcLimitRead[6] = {0x8B, 0x46, 0x38, 0xC1, 0xE8, 0x02};              // mov eax,[esi+38h]; shr eax,2
static const u8 kOcAfterIni[11] = {0x83, 0xC4, 0x1C, 0x6A, 0, 0x6A, 0, 0x6A, 0, 0x6A, 0};  // add esp,1Ch; push 0 x4

typedef LONG(__cdecl* OcIniIntFn)(const wchar_t* section, const wchar_t* key, LONG def);
typedef DWORD(__cdecl* OcPathFn)(const void* town, const wchar_t* suffix, wchar_t* out, DWORD chars);
typedef u8*(__fastcall* OcCtorFn)(u8* self, void* edx, DWORD a, DWORD b, DWORD limit);
typedef DWORD(__fastcall* OcDropFn)(u8* self, void* edx, const DWORD* key);
typedef LONG(__fastcall* OcStoreFn)(u8* self, void* edx, const DWORD* key, DWORD a, DWORD b, DWORD c, DWORD d, DWORD e, DWORD f);
typedef DWORD(__fastcall* OcEvictFn)(u8* self, void* edx, DWORD bytes);
typedef DWORD(__fastcall* OcGapFn)(u8* package, void* edx);
static OcIniIntFn g_ocIniInt = (OcIniIntFn)(uintptr_t)OC_INI_INT;  // the selftest puts stand-ins here
static OcPathFn g_ocPath = (OcPathFn)(uintptr_t)OC_PATH;
static OcCtorFn g_ocCtor = (OcCtorFn)(uintptr_t)OC_CTOR;
static OcDropFn g_ocDrop = (OcDropFn)(uintptr_t)OC_DROP;
static OcStoreFn g_ocStore = (OcStoreFn)(uintptr_t)OC_STORE;
static OcEvictFn g_ocEvict = (OcEvictFn)(uintptr_t)OC_EVICT;
static OcGapFn g_ocGap = (OcGapFn)(uintptr_t)OC_GAP;

enum { kOcMaxMB = 1024, kOcKeys = 8192 };  // keys kept: about 10 GB of evictions
static LONG g_ocCap = kOcMaxMB << 20;      // bytes, CapMB

// ---- 1: raise the limit ----
static LONG OcRaise(LONG game, LONG cap) { return game >= 0 && game < cap ? cap : game; }  // below 0 = the user wants no limit

static LONG __cdecl OcIniIntHook(const wchar_t* section, const wchar_t* key, LONG def) {
    const LONG game = g_ocIniInt(section, key, def), use = OcRaise(game, g_ocCap);
    Log("outfitcache: town cache limit %lu MB, game's value %lu MB", (DWORD)use >> 20, (DWORD)game >> 20);
    return use;
}

// ---- 2: count what a bigger cache would have spared ----
// Few events a second at most; the lock is never held while game code runs.
struct OcGone { DWORD lo, hi, type, group; unsigned __int64 at; bool used; };  // at = bytes evicted in this town before it
struct OcState {
    u8* cache;                  // the open town cache; NULL = none (main menu: the cache without a town)
    DWORD town, pending;        // hash of the file name; pending = seen by the path call, not yet by the constructor
    LONG limit;                 // the game's
    unsigned __int64 bytes;     // evicted in this town
    DWORD next;                 // slot of the next evicted key
    LONG towns, stores, refused, spared, late, evicted, lost, passes;
    unsigned __int64 allBytes;
    LONGLONG mark, evictQpc, writeQpc;  // the loop in the store: end of the last step, time in evictions, in list + commit
};
static SRWLOCK g_ocMu = SRWLOCK_INIT;
static OcState g_oc;
static OcGone g_ocGone[kOcKeys];
static DWORD g_ocTick;

static LONGLONG OcQpc() {
    LARGE_INTEGER t;
    QueryPerformanceCounter(&t);
    return t.QuadPart;
}
static DWORD OcMs(LONGLONG t) {
    LARGE_INTEGER f;
    QueryPerformanceFrequency(&f);
    return (DWORD)(t * 1000 / f.QuadPart);
}

static OcGone* OcFind(const DWORD* k) {
    for (int i = 0; i < kOcKeys; i++) {
        OcGone& g = g_ocGone[i];
        if (g.used && g.lo == k[0] && g.hi == k[1] && g.type == k[2] && g.group == k[3]) return &g;
    }
    return NULL;
}

// The state is a copy, so nothing is formatted under the lock.
static void OcLine() {
    AcquireSRWLockExclusive(&g_ocMu);
    const DWORD now = GetTickCount();
    const bool due = now - g_ocTick >= 60000u;
    if (due) g_ocTick = now;
    const OcState s = g_oc;
    ReleaseSRWLockExclusive(&g_ocMu);
    if (!due) return;
    const DWORD n = s.stores ? (DWORD)s.stores : 1;
    Log("outfitcache: count only: %ld composites stored (%ld not stored), %ld spared by %ld MB (%lu%%), %ld too late (%lu%%), %ld evicted "
        "(%lu per 100 stored, %lu MB), %ld passes: %lu ms evicting, %lu ms writing; game's limit %lu MB, towns %ld, keys forgotten %ld",
        s.stores, s.refused, s.spared, g_ocCap >> 20, (DWORD)s.spared * 100 / n, s.late, (DWORD)s.late * 100 / n, s.evicted,
        (DWORD)s.evicted * 100 / n, (DWORD)(s.allBytes >> 20), s.passes, OcMs(s.evictQpc), OcMs(s.writeQpc), (DWORD)s.limit >> 20, s.towns,
        s.lost);
}

// The file name of a town's cache: only the path with a town comes here.
static DWORD __cdecl OcPathHook(const void* town, const wchar_t* suffix, wchar_t* out, DWORD chars) {
    const DWORD r = g_ocPath(town, suffix, out, chars);
    DWORD h = 2166136261u;
    for (DWORD i = 0; i < chars && out[i]; i++) h = (h ^ out[i]) * 16777619u;
    AcquireSRWLockExclusive(&g_ocMu);
    g_oc.pending = h ? h : 1;
    ReleaseSRWLockExclusive(&g_ocMu);
    return r;
}

static u8* __fastcall OcCtorHook(u8* self, void* edx, DWORD a, DWORD b, DWORD limit) {
    u8* const cache = g_ocCtor(self, edx, a, b, limit);
    const LONG used = *(const LONG*)(cache + 0x38);  // -1 with the game's UnboundedTCC switch
    AcquireSRWLockExclusive(&g_ocMu);
    g_oc.cache = g_oc.pending ? cache : NULL;
    if (g_oc.pending) {
        if (g_oc.pending != g_oc.town) {  // another file: what was evicted from the last one says nothing here
            memset(g_ocGone, 0, sizeof(g_ocGone));
            g_oc.bytes = 0, g_oc.next = 0, g_oc.town = g_oc.pending;
        }
        g_oc.limit = used;
        ++g_oc.towns;
    }
    g_oc.pending = 0;
    ReleaseSRWLockExclusive(&g_ocMu);
    return cache;
}

static DWORD __fastcall OcDropHook(u8* self, void* edx, const DWORD* key) {
    const DWORD k[4] = {key[0], key[1], key[2], key[3]};
    const DWORD freed = g_ocDrop(self, edx, key);
    if (!freed) return freed;  // the key was only left in the list, no record went
    AcquireSRWLockExclusive(&g_ocMu);
    if (self == g_oc.cache) {
        OcGone* g = OcFind(k);
        if (!g) {
            g = &g_ocGone[g_oc.next];
            g_oc.next = (g_oc.next + 1) % kOcKeys;
            if (g->used) ++g_oc.lost;
        }
        g->lo = k[0], g->hi = k[1], g->type = k[2], g->group = k[3];
        g->at = g_oc.bytes;
        g->used = true;
        g_oc.bytes += freed, g_oc.allBytes += freed;
        ++g_oc.evicted;
    }
    ReleaseSRWLockExclusive(&g_ocMu);
    return freed;
}

static LONG __fastcall OcStoreHook(u8* self, void* edx, const DWORD* key, DWORD a, DWORD b, DWORD c, DWORD d, DWORD e, DWORD f) {
    const DWORD k[4] = {key[0], key[1], key[2], key[3]};
    const LONG r = g_ocStore(self, edx, key, a, b, c, d, e, f);
    AcquireSRWLockExclusive(&g_ocMu);
    if (self == g_oc.cache) {
        if (r == -1) {
            ++g_oc.refused;
        } else {
            ++g_oc.stores;
            if (OcGone* const g = OcFind(k)) {
                const LONG more = g_oc.limit >= 0 && g_oc.limit < g_ocCap ? g_ocCap - g_oc.limit : 0;
                if (g_oc.bytes - g->at <= (DWORD)more) ++g_oc.spared; else ++g_oc.late;  // its own bytes count too
                g->used = false;
            }
        }
    }
    ReleaseSRWLockExclusive(&g_ocMu);
    OcLine();
    return r;
}

// One step of the loop in the store ended. The first step of a pass starts the clock in OcEvictHook.
static void OcStep(LONGLONG OcState::*sum, bool pass) {
    const LONGLONG now = OcQpc();
    AcquireSRWLockExclusive(&g_ocMu);
    g_oc.*sum += now - g_oc.mark;
    g_oc.mark = now;
    if (pass) ++g_oc.passes;
    ReleaseSRWLockExclusive(&g_ocMu);
}
static DWORD __fastcall OcEvictHook(u8* self, void* edx, DWORD bytes) {
    const LONGLONG t = OcQpc();
    AcquireSRWLockExclusive(&g_ocMu);
    g_oc.mark = t;
    ReleaseSRWLockExclusive(&g_ocMu);
    const DWORD r = g_ocEvict(self, edx, bytes);
    OcStep(&OcState::evictQpc, true);
    return r;
}
static DWORD __fastcall OcGapHook1(u8* package, void* edx) {  // after the eviction
    const DWORD r = g_ocGap(package, edx);
    OcStep(&OcState::evictQpc, false);
    return r;
}
static DWORD __fastcall OcGapHook2(u8* package, void* edx) {  // after key list and commit
    const DWORD r = g_ocGap(package, edx);
    OcStep(&OcState::writeQpc, false);
    return r;
}

static const CallSite kOcRaiseSites[] = {{OC_INI_SITE, OC_INI_INT, (void*)OcIniIntHook}};
static const CallSite kOcCountSites[] = {
    {OC_PATH_SITE, OC_PATH, (void*)OcPathHook},      {OC_CTOR_SITE, OC_CTOR, (void*)OcCtorHook},
    {OC_DROP_SITE, OC_DROP, (void*)OcDropHook},      {OC_STORE_SITE1, OC_STORE, (void*)OcStoreHook},
    {OC_STORE_SITE2, OC_STORE, (void*)OcStoreHook},  {OC_STORE_SITE3, OC_STORE, (void*)OcStoreHook},
    {OC_STORE_SITE4, OC_STORE, (void*)OcStoreHook},  {OC_EVICT_SITE, OC_EVICT, (void*)OcEvictHook},
    {OC_GAP_SITE1, OC_GAP, (void*)OcGapHook1},       {OC_GAP_SITE2, OC_GAP, (void*)OcGapHook2}};

static LONG OcCapBytes(UINT mb) { return (LONG)((mb > (UINT)kOcMaxMB ? (UINT)kOcMaxMB : mb) << 20); }

// Apex Radiance (5.0.0-beta.4) has nothing on these calls or on the two ini values; a later one that does fails PatchCalls' check.
static bool ApplyOutfitCache(const wchar_t* ini) {
    const UINT mode = GetPrivateProfileIntW(L"OutfitCache", L"Enabled", 0, ini);
    if (!mode) return false;
    if (!Matches((const u8*)(uintptr_t)OC_LIMIT_READ, kOcLimitRead, sizeof(kOcLimitRead)) ||
        !Matches((const u8*)(uintptr_t)OC_AFTER_INI, kOcAfterIni, sizeof(kOcAfterIni))) {
        Log("SKIP outfitcache: bytes at 0x%08lX or 0x%08lX differ: not installed", OC_LIMIT_READ, OC_AFTER_INI);
        return false;
    }
    g_ocCap = OcCapBytes(GetPrivateProfileIntW(L"OutfitCache", L"CapMB", kOcMaxMB, ini));
    if (mode != 2) return PatchCalls("outfitcache: limit of the town texture cache", kOcRaiseSites, 1);
    g_ocTick = GetTickCount();
    return PatchCalls("outfitcache: count only, the game keeps its limit", kOcCountSites, sizeof(kOcCountSites) / sizeof(kOcCountSites[0]));
}
