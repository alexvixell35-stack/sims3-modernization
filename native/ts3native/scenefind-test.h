// scenefind.cpp: the three hooks against a copy of the game's map code on a stand-in map.
struct SftNode { SftNode* next; DWORD pad, lo, hi; };  // object + 8 in the game
struct SftMap { SftNode* bucket[0x409]; DWORD end; LONG count; };
static LONG g_sftFinds;

static DWORD* __fastcall SftFind(u8* m, void*, DWORD* out, const DWORD* id) {
    ++g_sftFinds;
    SftMap* const map = (SftMap*)m;
    const DWORD lo = id[0], hi = id[1];
    SftNode** const b = &map->bucket[lo % 0x409];
    for (SftNode* n = *b; n; n = n->next)
        if (n->lo == lo && n->hi == hi) { out[0] = (DWORD)(uintptr_t)n; out[1] = (DWORD)(uintptr_t)b; return out; }
    out[0] = map->end;
    out[1] = (DWORD)(uintptr_t)&map->end;
    return out;
}
static void* __fastcall SftErase(u8* m, void*, void* out, u8* node, void* bucket) {
    SftNode** p = (SftNode**)bucket;
    while (*p != (SftNode*)node) p = &(*p)->next;
    *p = ((SftNode*)node)->next;
    --((SftMap*)m)->count;
    return out;
}
static void* __fastcall SftInsert(u8* m, void*, void* out, u8* node, DWORD) {
    SftMap* const map = (SftMap*)m;
    SftNode* const n = (SftNode*)node;
    SftNode** const b = &map->bucket[n->lo % 0x409];
    DWORD* const o = (DWORD*)out;
    o[1] = (DWORD)(uintptr_t)b;
    for (SftNode* x = *b; x; x = x->next)
        if (x->lo == n->lo && x->hi == n->hi) { o[0] = (DWORD)(uintptr_t)x; ((u8*)out)[8] = 0; return out; }
    n->next = *b;
    *b = n;
    ++map->count;
    o[0] = (DWORD)(uintptr_t)n;
    ((u8*)out)[8] = 1;
    return out;
}

static bool SftAdd(SftMap& m, SftNode& n) {
    DWORD out[3] = {0, 0, 0};
    assert(SfInsertHook((u8*)&m, NULL, out, (u8*)&n, 0) == out);
    return ((const u8*)out)[8] != 0;
}
static void SftDel(SftMap& m, SftNode& n) {
    DWORD out[2];
    SfEraseHook((u8*)&m, NULL, out, (u8*)&n, &m.bucket[n.lo % 0x409]);
}
static bool SftSame(SftMap& m, DWORD lo, DWORD hi) {  // the hook's iterator is the game's, also when out lies on the id
    DWORD a[2] = {lo, hi}, b[2], id[2] = {lo, hi};
    DWORD* const r = SfFindHook((u8*)&m, NULL, a, a);
    SftFind((u8*)&m, NULL, b, id);
    return r == a && a[0] == b[0] && a[1] == b[1];
}
static void SftReset(bool shadow, bool trust) {
    g_sfMap = NULL, g_sfDead = 0, g_sfShadow = shadow, g_sfTrustMiss = trust, g_sfN = 0;
    g_sfWrong = g_sfBuilds = g_sfRebuilds = g_sfInserts = g_sfErases = g_sfMaxChain = g_sfForeign = 0;
    g_sfCalls = g_sfHits = g_sfNone = 0;
    if (g_sfT) VirtualFree(g_sfT, 0, MEM_RELEASE);  // each round grows its own table
    g_sfT = NULL, g_sfCap = 0;
}
static SftMap g_sftMap, g_sftMap2;
static SftNode g_sftNode[40000];

static void TestSceneFind() {
    static_assert(offsetof(SftMap, end) == 0x1024 && offsetof(SftMap, count) == 0x1028 && offsetof(SftNode, lo) == 8, "the game's map");
    const DWORD savedMain = g_mainTid;
    g_mainTid = GetCurrentThreadId();
    g_sfFindOrig = SftFind, g_sfEraseOrig = SftErase, g_sfInsertOrig = SftInsert;
    g_sfTick = GetTickCount();
    const int kN = sizeof(g_sftNode) / sizeof(g_sftNode[0]);
    for (int i = 0; i < kN; i++) {  // runs of ids, same low half under several high halves, one crowded bucket
        g_sftNode[i].lo = i % 5 == 0 ? (DWORD)i * 0x409u : (DWORD)i / 2;
        g_sftNode[i].hi = i % 5 == 0 ? 7u : (DWORD)i % 2 + (DWORD)(i % 3 == 0 ? 0x80000000u : 0);
    }
    for (int mode = 0; mode < 3; mode++) {
        memset(&g_sftMap, 0, sizeof(g_sftMap));
        g_sftMap.end = 0xFFFFFFFF;
        SftReset(mode == 2, mode == 1);
        assert(SftSame(g_sftMap, 0, 0) && g_sfBuilds == 1);  // empty map
        int linked = 0;
        for (int i = 0; i < 4000; i++) linked += SftAdd(g_sftMap, g_sftNode[i]);
        assert(linked == g_sftMap.count && g_sfN == linked && linked > 3000);
        assert(!SftAdd(g_sftMap, g_sftNode[0]) && g_sfN == linked);  // an id that is there is refused
        for (int i = 0; i < 6000; i++) assert(SftSame(g_sftMap, g_sftNode[i].lo, g_sftNode[i].hi));
        assert(SftSame(g_sftMap, 0xFFFFFFFF, 0xFFFFFFFF) && g_sfWrong == 0 && g_sfBuilds == 1);
        g_sftFinds = 0;
        DWORD id[2] = {g_sftNode[1].lo, g_sftNode[1].hi}, out[2];
        SfFindHook((u8*)&g_sftMap, NULL, out, id);
        assert(g_sftFinds == (mode == 2 ? 1 : 0));  // on: the game's walk is not called; shadow: it is

        // random inserts and erases, growth past the first table
        DWORD seed = 12345;
        for (int step = 0; step < 60000; step++) {
            seed = seed * 1664525u + 1013904223u;
            SftNode& n = g_sftNode[(seed >> 8) % kN];
            DWORD f[2], key[2] = {n.lo, n.hi};
            SftFind((u8*)&g_sftMap, NULL, f, key);
            if (f[0] == (DWORD)(uintptr_t)&n) SftDel(g_sftMap, n);
            else SftAdd(g_sftMap, n);
            assert(SftSame(g_sftMap, n.lo, n.hi) && g_sfN == g_sftMap.count);
        }
        for (int i = 0; i < kN; i++) assert(SftSame(g_sftMap, g_sftNode[i].lo, g_sftNode[i].hi));
        assert(g_sfBuilds >= 2 && g_sfRebuilds == 0 && g_sfWrong == 0 && !g_sfDead && g_sfCap >= (DWORD)g_sfN * 2);

        // a change past the hooks: the count tells, the index is built again
        SftNode* first = NULL;
        for (int b = 0; !first; b++) first = g_sftMap.bucket[b];
        DWORD o3[3];
        SftErase((u8*)&g_sftMap, NULL, o3, (u8*)first, &g_sftMap.bucket[first->lo % 0x409]);
        assert(SftSame(g_sftMap, first->lo, first->hi) && g_sfRebuilds == 1 && g_sfN == g_sftMap.count);
        assert(SftAdd(g_sftMap, *first));

        // an id changed inside a linked object (same bucket): the old id is gone, the new one is the game's answer
        const DWORD oldHi = first->hi;
        first->hi = 0x5555;
        assert(SftSame(g_sftMap, first->lo, oldHi));
        if (mode == 0) assert(SftSame(g_sftMap, first->lo, 0x5555) && g_sfWrong == 1);
        SftDel(g_sftMap, *first);  // not found under the new id: build again
        assert(g_sfMap == NULL && SftSame(g_sftMap, first->lo, 0x5555) && g_sfN == g_sftMap.count);
        first->hi = oldHi;

        // another map, then everything taken out like the destructor does
        memset(&g_sftMap2, 0, sizeof(g_sftMap2));
        g_sftMap2.end = 0xFFFFFFFF;
        assert(SftSame(g_sftMap2, 1, 1) && g_sfMap == (u8*)&g_sftMap2 && g_sfN == 0);
        assert(SftSame(g_sftMap, g_sftNode[1].lo, g_sftNode[1].hi) && g_sfN == g_sftMap.count);
        for (int b = 0; b < 0x409; b++)
            while (g_sftMap.bucket[b]) SftDel(g_sftMap, *g_sftMap.bucket[b]);
        assert(g_sftMap.count == 0 && g_sfN == 0 && SftSame(g_sftMap, g_sftNode[1].lo, g_sftNode[1].hi));
        for (DWORD i = 0; i < g_sfCap; i++) assert(!g_sfT[i].node);

        // other threads: a lookup takes the game's walk, a writer switches the index off
        assert(SftAdd(g_sftMap, g_sftNode[1]));
        g_mainTid = GetCurrentThreadId() + 1;
        assert(SftSame(g_sftMap, g_sftNode[1].lo, g_sftNode[1].hi) && g_sfForeign == 1 && !g_sfDead);
        SftDel(g_sftMap, g_sftNode[1]);
        assert(g_sfDead && g_sftMap.count == 0);
        g_mainTid = GetCurrentThreadId();
        assert(SftSame(g_sftMap, g_sftNode[1].lo, g_sftNode[1].hi) && SftAdd(g_sftMap, g_sftNode[1]) &&
               SftSame(g_sftMap, g_sftNode[1].lo, g_sftNode[1].hi));  // off: the game alone
    }
    // a map whose count does not fit its chains is never mirrored
    SftReset(false, false);
    g_sftMap.count = 5;
    assert(SftSame(g_sftMap, g_sftNode[1].lo, g_sftNode[1].hi) && g_sfDead);
    SftReset(false, false);
    g_sfFindOrig = NULL, g_sfEraseOrig = NULL, g_sfInsertOrig = NULL;
    g_mainTid = savedMain;
}
