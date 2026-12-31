// docs/12637 [SceneFind]: side index in front of the scene object map (id -> scene object). Included by ts3native.cpp after apex.cpp.
//
// Facts this relies on [verified disassembly, Steam 1.67]:
//   - SceneObjMgr_FindObject 0x6FDFB0 (thiscall, ecx = map = scene object manager + 4, arg1 = out iterator (2 DWORDs),
//     arg2 = pointer to the 64-bit id; ret 8, eax = out): bucket = id_lo % 0x409, single linked chain through node+0, id at
//     node+8/+0xC (node = object + 8). Hit: out = {node, &bucket}. Miss: out = {[map+0x1024], map+0x1024} (end sentinel, -1).
//   - Only two functions change a chain or the count at map+0x1028: insert 0x6FE1F0 (one caller, 0x700CB0; an id already
//     there is refused, out+8 = 0) and erase 0x6FDF40 (callers: the manager's destructor 0x702B40, 0x7033A0). The
//     constructor 0x703510 zeroes buckets and count. No lock anywhere.
//   - Both run on the main thread as far as the callers show (render message handler, Swarm effects, destructor).
//
// Index: open addressing, 8 bytes a slot {mixed id, node}, linear probing, no tombstones, never more than half full. Built
// from the game's map at the first lookup, then kept by the insert and erase detours. Used on the main thread only.
// Safety net:
//   - the number of entries is compared with the game's own count on every lookup; a difference means a writer that is not
//     hooked, and the index is built again (after kSfMaxRebuilds times it is switched off for good);
//   - a hit counts only when the node still carries the id;
//   - "not in the index" still walks the game's chain, unless TrustMiss=1;
//   - an insert or erase on another thread switches the index off for good before the game changes the map.
// Enabled: 1 = on, 2 = shadow (the game's answer is returned, both are compared and timed).

static const DWORD SF_FIND = TS3A(0x006FDFB0), SF_ERASE = TS3A(0x006FDF40), SF_INSERT = TS3A(0x006FE1F0);
static const u8 kSfFindPrologue[8] = {0x83, 0xEC, 0x08, 0x56, 0x8B, 0x74, 0x24, 0x14};  // sub esp,8; push esi; mov esi,[esp+14h]
static const u8 kSfErasePrologue[5] = {0x8B, 0x44, 0x24, 0x04, 0x53};                    // mov eax,[esp+4]; push ebx
static const u8 kSfInsertPrologue[7] = {0x53, 0x55, 0x56, 0x8B, 0x74, 0x24, 0x14};       // push ebx/ebp/esi; mov esi,[esp+14h]

typedef DWORD*(__fastcall* SfFindFn)(u8* map, void* edx, DWORD* out, const DWORD* id);
typedef void*(__fastcall* SfEraseFn)(u8* map, void* edx, void* out, u8* node, void* bucket);
typedef void*(__fastcall* SfInsertFn)(u8* map, void* edx, void* out, u8* node, DWORD unused);
static SfFindFn g_sfFindOrig;
static SfEraseFn g_sfEraseOrig;
static SfInsertFn g_sfInsertOrig;

enum { kSfBuckets = 0x409, kSfMinSlots = 16384, kSfMaxSlots = 1 << 20, kSfMaxRebuilds = 64 };
struct SfSlot { DWORD tag; u8* node; };  // node NULL = free
static SfSlot* g_sfT;
static DWORD g_sfCap, g_sfShift;  // slots (power of two), 32 - log2(slots)
static u8* g_sfMap;               // the map the index mirrors; NULL = build at the next lookup
static LONG g_sfN;                // entries
static volatile LONG g_sfDead;    // 1 = off for good
static bool g_sfShadow, g_sfTrustMiss;  // g_sfReady: apex.cpp (its late check reads it)

// main thread only
static unsigned __int64 g_sfCalls, g_sfHits, g_sfNone, g_sfProbes, g_sfSteps, g_sfWalks, g_sfCycIdx, g_sfCycGame;
static LONG g_sfMaxChain, g_sfWrong, g_sfBuilds, g_sfRebuilds, g_sfInserts, g_sfErases, g_sfTimedIdx, g_sfTimedGame, g_sfWrongLogged;
static DWORD g_sfTick;
static volatile LONG g_sfForeign;  // lookups on other threads (always the game's walk)

static inline DWORD SfTid() { return __readfsdword(0x24); }
static inline DWORD SfTag(DWORD lo, DWORD hi) { return (lo ^ hi * 0x9E3779B1u) * 0x85EBCA6Bu; }
static inline LONG SfCount(const u8* map) { return *(const LONG*)(map + 0x1028); }

static void SfOff(const char* why) {
    if (InterlockedExchange(&g_sfDead, 1) == 0) Log("scenefind: switched off: %s (thread %lu, main %lu)", why, SfTid(), g_mainTid);
}

static inline u8* SfGet(DWORD lo, DWORD hi) {
    const DWORD tag = SfTag(lo, hi), mask = g_sfCap - 1;
    for (DWORD i = tag >> g_sfShift;; i = (i + 1) & mask) {
        u8* const n = g_sfT[i].node;
        ++g_sfProbes;
        if (!n) return NULL;
        if (g_sfT[i].tag == tag && *(const DWORD*)(n + 8) == lo && *(const DWORD*)(n + 0xC) == hi) return n;
    }
}

static void SfPut(u8* node) {  // the caller keeps the table at most half full
    const DWORD tag = SfTag(*(const DWORD*)(node + 8), *(const DWORD*)(node + 0xC)), mask = g_sfCap - 1;
    DWORD i = tag >> g_sfShift;
    while (g_sfT[i].node) i = (i + 1) & mask;
    g_sfT[i].tag = tag;
    g_sfT[i].node = node;
    ++g_sfN;
}

static bool SfRemove(const u8* node) {
    const DWORD mask = g_sfCap - 1;
    DWORD i = SfTag(*(const DWORD*)(node + 8), *(const DWORD*)(node + 0xC)) >> g_sfShift;
    while (g_sfT[i].node != node) {
        if (!g_sfT[i].node) return false;
        i = (i + 1) & mask;
    }
    for (DWORD j = (i + 1) & mask; g_sfT[j].node; j = (j + 1) & mask) {  // close the gap: move back what may stand there
        const DWORD home = g_sfT[j].tag >> g_sfShift;
        if (((j - home) & mask) >= ((j - i) & mask)) {
            g_sfT[i] = g_sfT[j];
            i = j;
        }
    }
    g_sfT[i].node = NULL;
    --g_sfN;
    return true;
}

// The game's chain walk without the iterator.
static u8* SfWalk(const u8* map, DWORD lo, DWORD hi) {
    LONG steps = 0;
    u8* n = *(u8* const*)(map + (lo % kSfBuckets) * 4);
    for (; n; n = *(u8* const*)n) {
        ++steps;
        if (*(const DWORD*)(n + 8) == lo && *(const DWORD*)(n + 0xC) == hi) break;
    }
    ++g_sfWalks;
    g_sfSteps += (DWORD)steps;
    if (steps > g_sfMaxChain) g_sfMaxChain = steps;
    return n;
}

// Reads the whole game map. False: this lookup takes the game's walk, and the index is off.
static bool SfBuild(u8* map) {
    const LONG count = SfCount(map);
    if (g_sfMap && ++g_sfRebuilds > kSfMaxRebuilds) { SfOff("the map changed without the hooks too often"); return false; }
    g_sfMap = NULL;
    if (count < 0 || count > kSfMaxSlots / 4) { SfOff("object count out of range"); return false; }
    DWORD cap = kSfMinSlots;
    while (cap < (DWORD)count * 3) cap *= 2;
    if (cap > g_sfCap) {
        SfSlot* const t = (SfSlot*)VirtualAlloc(NULL, cap * sizeof(SfSlot), MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
        if (!t) { SfOff("no memory"); return false; }
        if (g_sfT) VirtualFree(g_sfT, 0, MEM_RELEASE);
        g_sfT = t;
        g_sfCap = cap;
        for (g_sfShift = 32; cap > 1; cap >>= 1) --g_sfShift;
    } else {
        memset(g_sfT, 0, g_sfCap * sizeof(SfSlot));
    }
    g_sfN = 0;
    for (int b = 0; b < kSfBuckets; b++)
        for (u8* n = ((u8* const*)map)[b]; n; n = *(u8* const*)n) {
            if (g_sfN >= count) { SfOff("more objects in the chains than the map counts"); return false; }
            SfPut(n);
        }
    if (g_sfN != count) { SfOff("fewer objects in the chains than the map counts"); return false; }
    ++g_sfBuilds;
    g_sfMap = map;
    return true;
}

static void SfWrong(const char* what, DWORD lo, DWORD hi, const u8* index, const u8* game) {
    ++g_sfWrong;
    if (++g_sfWrongLogged <= 10) Log("scenefind MISMATCH (%s) id %08lX%08lX index %p game %p", what, hi, lo, index, game);
    if (g_sfWrong >= 1000) SfOff("1000 wrong answers");
}

static void SfLine() {
    const DWORD now = GetTickCount();
    if (now - g_sfTick < 60000u) return;
    g_sfTick = now;
    const unsigned __int64 calls = g_sfCalls ? g_sfCalls : 1, walks = g_sfWalks ? g_sfWalks : 1;
    Log("scenefind: %s: %lu K lookups (%lu K found, %lu K not there), %ld objects, %lu index probes per 100, chain steps per 100 walks %lu, "
        "longest %ld, wrong %ld, inserts %ld, erases %ld, builds %ld (count differed %ld), other threads %ld",
        g_sfShadow ? "shadow" : "on", (DWORD)(g_sfCalls / 1000), (DWORD)(g_sfHits / 1000), (DWORD)(g_sfNone / 1000), g_sfN,
        (DWORD)(g_sfProbes * 100 / calls), (DWORD)(g_sfSteps * 100 / walks), g_sfMaxChain, g_sfWrong, g_sfInserts, g_sfErases, g_sfBuilds,
        g_sfRebuilds, g_sfForeign);
    if (g_sfTimedIdx && g_sfTimedGame)
        Log("scenefind: cycles per lookup, each side timed when it runs first: index %lu (%ld samples), game %lu (%ld samples)",
            (DWORD)(g_sfCycIdx / (DWORD)g_sfTimedIdx), g_sfTimedIdx, (DWORD)(g_sfCycGame / (DWORD)g_sfTimedGame), g_sfTimedGame);
}

static inline DWORD* SfNotThere(u8* map, DWORD* out) {
    out[0] = *(const DWORD*)(map + 0x1024);
    out[1] = (DWORD)(uintptr_t)(map + 0x1024);
    return out;
}

// Both answers, the game's is returned. One call in 64 is timed, in turns: the side that runs first pays the cache misses.
static DWORD* SfShadow(u8* map, void* edx, DWORD* out, const DWORD* id, DWORD lo, DWORD hi) {
    const DWORD turn = (DWORD)g_sfCalls & 127;
    u8* mine = NULL;
    if (turn == 0) {
        const unsigned __int64 t = __rdtsc();
        mine = SfGet(lo, hi);
        g_sfCycIdx += __rdtsc() - t, ++g_sfTimedIdx;
    }
    const unsigned __int64 t = turn == 64 ? __rdtsc() : 0;
    DWORD* const r = g_sfFindOrig(map, edx, out, id);  // reads the id before it writes out (they may overlap)
    if (turn == 64) g_sfCycGame += __rdtsc() - t, ++g_sfTimedGame;
    if (turn != 0) mine = SfGet(lo, hi);
    const bool there = out[1] != (DWORD)(uintptr_t)(map + 0x1024);
    u8* const game = there ? (u8*)(uintptr_t)out[0] : NULL;
    if (there) ++g_sfHits; else ++g_sfNone;
    if (mine != game || (there && out[1] != (DWORD)(uintptr_t)(map + (lo % kSfBuckets) * 4))) SfWrong("shadow", lo, hi, mine, game);
    if ((turn & 63) == 32) SfWalk(map, lo, hi);  // chain length
    return r;
}

static DWORD* __fastcall SfFindHook(u8* map, void* edx, DWORD* out, const DWORD* id) {
    if (g_sfDead) return g_sfFindOrig(map, edx, out, id);
    if (SfTid() != g_mainTid) {
        InterlockedIncrement(&g_sfForeign);
        return g_sfFindOrig(map, edx, out, id);
    }
    if ((++g_sfCalls & 0x3FFF) == 0) SfLine();
    if ((map != g_sfMap || g_sfN != SfCount(map)) && !SfBuild(map)) return g_sfFindOrig(map, edx, out, id);
    const DWORD lo = id[0], hi = id[1];
    if (g_sfShadow) return SfShadow(map, edx, out, id, lo, hi);
    u8* n = SfGet(lo, hi);
    if (!n) {
        if (g_sfTrustMiss || (n = SfWalk(map, lo, hi)) == NULL) {
            ++g_sfNone;
            return SfNotThere(map, out);
        }
        SfWrong("not in the index", lo, hi, NULL, n);  // an id changed inside a linked object: the game's answer counts
    }
    ++g_sfHits;
    out[0] = (DWORD)(uintptr_t)n;
    out[1] = (DWORD)(uintptr_t)(map + (lo % kSfBuckets) * 4);
    return out;
}

static void* __fastcall SfEraseHook(u8* map, void* edx, void* out, u8* node, void* bucket) {
    if (!g_sfDead) {
        if (SfTid() != g_mainTid) {
            SfOff("an object was taken out on another thread");
        } else {
            ++g_sfErases;
            if (map == g_sfMap && !SfRemove(node)) g_sfMap = NULL;  // its id changed while linked: build again
        }
    }
    return g_sfEraseOrig(map, edx, out, node, bucket);
}

static void* __fastcall SfInsertHook(u8* map, void* edx, void* out, u8* node, DWORD unused) {
    if (!g_sfDead && SfTid() != g_mainTid) SfOff("an object was put in on another thread");
    void* const r = g_sfInsertOrig(map, edx, out, node, unused);
    if (!g_sfDead && ((const u8*)out)[8]) {  // 0: the id was there already, nothing linked
        ++g_sfInserts;
        if (map == g_sfMap) {
            if ((DWORD)(g_sfN + 1) * 2 > g_sfCap) g_sfMap = NULL;  // too full: a bigger one at the next lookup
            else SfPut(node);
        }
    }
    return r;
}

static bool ApplySceneFind(const wchar_t* ini) {
    const UINT mode = GetPrivateProfileIntW(L"SceneFind", L"Enabled", 0, ini);
    if (!mode) return false;
    if (ApexStandsDown(AXF_OBJECT_INDEX, "[SceneFind]", "entries 0x6FDFB0, 0x6FDF40, 0x6FE1F0")) return false;
    if (!Matches((const u8*)(uintptr_t)SF_FIND, kSfFindPrologue, sizeof(kSfFindPrologue)) ||
        !Matches((const u8*)(uintptr_t)SF_ERASE, kSfErasePrologue, sizeof(kSfErasePrologue)) ||
        !Matches((const u8*)(uintptr_t)SF_INSERT, kSfInsertPrologue, sizeof(kSfInsertPrologue))) {
        Log("SKIP scenefind: bytes at 0x%08lX, 0x%08lX or 0x%08lX differ: not installed", SF_FIND, SF_ERASE, SF_INSERT);
        return false;
    }
    g_sfShadow = mode == 2;
    g_sfTrustMiss = GetPrivateProfileIntW(L"SceneFind", L"TrustMiss", 0, ini) != 0;
    g_sfTick = GetTickCount();
    // the writers first: without a lookup they only count
    g_sfEraseOrig = (SfEraseFn)InstallDetour("scene object erase (scenefind)", SF_ERASE, kSfErasePrologue, sizeof(kSfErasePrologue), (void*)SfEraseHook, &g_sfEraseOrig);
    if (!g_sfEraseOrig) return false;
    g_sfInsertOrig = (SfInsertFn)InstallDetour("scene object insert (scenefind)", SF_INSERT, kSfInsertPrologue, sizeof(kSfInsertPrologue), (void*)SfInsertHook, &g_sfInsertOrig);
    if (!g_sfInsertOrig) return false;
    g_sfFindOrig = (SfFindFn)InstallDetour("scene object lookup (scenefind)", SF_FIND, kSfFindPrologue, sizeof(kSfFindPrologue), (void*)SfFindHook, &g_sfFindOrig);
    if (!g_sfFindOrig) return false;
    g_sfReady = true;
    Log("OK   scenefind: index in front of the scene object map 0x%08lX (%s%s, main thread only)", SF_FIND,
        g_sfShadow ? "SHADOW: the game's answers are used" : "on", g_sfTrustMiss ? ", TrustMiss" : "");
    return true;
}
