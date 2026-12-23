// Selftest of [TypeIndex] (typeindex.cpp): the index answers as the game's walk does, in its order, through inserts, erases, objects
// that come later and a cleared map; the lot query keeps every id that fits.
struct TitObj { DWORD* vt; };
static DWORD g_titKlass[40], g_titVt[40], g_titObj[3000][1];
static TiNode g_titNode[3000];
static TiNode* g_titBucket[97];
static DWORD g_titOut[3000];
static DWORD __cdecl TitInst(DWORD obj, DWORD klass) {  // class i fits class k when k divides i + 1
    const DWORD i = (DWORD)((DWORD*)(uintptr_t)TiKlass(obj) - g_titKlass), k = (DWORD)((DWORD*)(uintptr_t)klass - g_titKlass) + 1;
    return (i + 1) % k ? 0 : obj;
}
static void __fastcall TitWalk(u8* host, void*, TiMap* m, DWORD klass, TiVec* out) {
    for (DWORD b = 0; b < m->buckets; b++)
        for (TiNode* p = m->bucket[b]; p; p = p->next)
            if (p->obj && TitInst(p->obj, klass) && !TiGoing(host, p)) *out->end++ = p->obj;
}
static void* __fastcall TitInsert(TiMap* m, void*, DWORD* ret, const DWORD* value, DWORD) {
    TiNode* const p = (TiNode*)(uintptr_t)value[4];
    p->lo = value[0], p->hi = value[1], p->obj = value[2];
    TiNode** const b = &m->bucket[p->lo % m->buckets];
    p->next = *b, *b = p, m->count++;
    ret[0] = (DWORD)(uintptr_t)p, ret[1] = 0, ret[2] = 1;
    return ret;
}
static void* __fastcall TitErase(TiMap* m, void*, DWORD* ret, TiNode* node, DWORD) {
    TiNode** b = &m->bucket[node->lo % m->buckets];
    while (*b != node) b = &(*b)->next;
    *b = node->next, m->count--;
    return ret;
}
static void TestTypeIndex() {
    static_assert(sizeof(TiMap) == 0x10 && sizeof(TiNode) == 0x14, "the host's map and node; its second map is 0x20 further on");
    static_assert(offsetof(Ts3nCounters, tiMode) == 0x4EDC, "hgSpare's slot before finPace");
    g_tiInst = TitInst, g_tiWalk = TitWalk, g_tiInsert = TitInsert, g_tiErase = TitErase;
    ts3native_counters.tiMode = 1;
    static DWORD host[0x320];
    host[0xC04 / 4] = (DWORD)(uintptr_t)&host[0xC04 / 4];
    TiMap m = {0, g_titBucket, 97, 0};
    for (int i = 0; i < 40; i++) g_titVt[i] = (DWORD)(uintptr_t)&g_titKlass[i];
    DWORD seed = 7, ret[3];
    bool in[3000] = {};
    int asked = 0;
    for (int step = 0; step < 20000; step++) {
        seed = seed * 1103515245 + 12345;
        const int i = (int)((seed >> 8) % 3000);
        if (step == 9000) memset(g_titBucket, 0, sizeof(g_titBucket)), m.count = 0, memset(in, 0, sizeof(in));  // a cleared map
        if (!in[i]) {
            g_titObj[i][0] = (DWORD)(uintptr_t)&g_titVt[(seed >> 20) % 40];
            const DWORD v[5] = {(DWORD)i * 7 + 1, 0, i % 5 ? (DWORD)(uintptr_t)g_titObj[i] : 0, 0, (DWORD)(uintptr_t)&g_titNode[i]};
            TiInsertHook(&m, NULL, ret, v, 0);
            if (i % 10) g_titNode[i].obj = (DWORD)(uintptr_t)g_titObj[i];  // filled in after the insert; every tenth stays without for a while
            in[i] = true;
        } else if (!g_titNode[i].obj) g_titNode[i].obj = (DWORD)(uintptr_t)g_titObj[i];
        else TiEraseHook(&m, NULL, ret, &g_titNode[i], 0), in[i] = false;
        if (step % 16) continue;
        DWORD going[4] = {host[0xC04 / 4], 0, (DWORD)i * 7 + 1, 0};  // this one waits to be destroyed
        if (step % 32) host[0xC04 / 4] = (DWORD)(uintptr_t)going;
        TiVec a = {g_titOut, g_titOut, g_titOut + 1500}, b = {g_titOut + 1500, g_titOut + 1500, g_titOut + 3000};
        const DWORD klass = (DWORD)(uintptr_t)&g_titKlass[(seed >> 12) % 9 + (step % 3 ? 1 : 0)];
        TiWalkHook((u8*)host, NULL, &m, klass, &a);
        TitWalk((u8*)host, NULL, &m, klass, &b);
        host[0xC04 / 4] = (DWORD)(uintptr_t)&host[0xC04 / 4];
        assert(a.end - a.begin == b.end - b.begin && !memcmp(a.begin, b.begin, (a.end - a.begin) * 4));
        asked++;
    }
    assert(!g_tiBroken && g_tiRebuilds < 8 && asked == 1250 && g_tiStat[0][1].n == asked);

    // lot query: 60 world objects of which every third names the lot, 5 own ones; ids of classes that do not fit are left out
    static DWORD world[60][20], part[60][9], own[5][20];
    DWORD wp[60], op[5];
    int fit = 0, at = 0;
    const DWORD klass = (DWORD)(uintptr_t)&g_titKlass[1];
    for (int i = 0; i < 3000 && at < 60; i++) {
        if (!in[i] || !g_titNode[i].obj) continue;
        world[at][2] = g_titNode[i].lo, world[at][0x2C / 4] = 5, world[at][0x34 / 4 + 1] = (DWORD)(uintptr_t)part[at];
        part[at][2] = at % 3 ? 9 : 77, part[at][8] = at % 2;
        if (at % 3 == 0 && TitInst(g_titNode[i].obj, klass)) fit++;
        wp[at] = (DWORD)(uintptr_t)world[at], at++;
    }
    for (int i = 0; i < 5; i++) own[i][2] = 100000 + i, op[i] = (DWORD)(uintptr_t)own[i];
    assert(at == 60 && TiReady(&m) && LqCollect(op, 5, wp, 60, 4, 77, 0, -1, klass) == 5 + fit && fit > 0 && fit < 20);
    assert(g_lqIds[4].lo == 100004 && g_lqIds[5].lo % 7 == 1);
    world[3][2] = 5000000;  // no node known by this id: stays in, the host decides
    g_lqStale = true;
    const int n = LqCollect(op, 5, wp, 60, 4, 77, 0, -1, klass);
    assert(n == 5 + fit || n == 6 + fit);
    LqId all[25];
    for (int i = 0; i < 5; i++) all[i].lo = 100000 + i, all[i].hi = 0;
    for (int i = 0; i < 20; i++) all[5 + i].lo = world[i * 3][2], all[5 + i].hi = 0;
    TiMap two[3] = {m, {}, {0, g_titBucket, 97, 0}};
    TiMap* const mine = g_tiMap;
    g_tiMap = two;
    assert(LqSame(n, all, 25, klass));   // what the game would list
    assert(!LqSame(n - 1, all, 25, klass));
    g_tiMap = mine;
    for (int i = 0; i < 3; i++) op[2 + i] = wp[i * 3];  // own objects of known class: only those that fit stay
    int f3 = 0;
    for (int i = 0; i < 3; i++) if (i == 1 || TitInst(TiFind(&m, world[i * 3][2], 0)->obj, klass)) f3++;
    assert(LqCollect(op, 5, wp, 0, 4, 77, 0, -1, klass) == 2 + f3);
    ts3native_counters.tiMode = 0;
    for (int i = 0; i < g_tiClsN; i++) if (g_tiCls[i].a) HeapFree(GetProcessHeap(), 0, g_tiCls[i].a);
    for (TiAsk& q : g_tiAsk) if (q.fit) HeapFree(GetProcessHeap(), 0, q.fit);
    memset(g_tiCls, 0, sizeof(g_tiCls)), memset(g_tiHash, 0, sizeof(g_tiHash)), memset(g_tiAsk, 0, sizeof(g_tiAsk));
    memset(g_tiStat, 0, sizeof(g_tiStat)), memset(g_lqKnown, 0, sizeof(g_lqKnown));
    g_tiClsN = g_tiIndexed = g_tiNewN = g_tiRebuilds = g_lqN = g_lqKnownN = 0, g_tiMap = NULL, g_tiStale = g_lqStale = true;
    printf("type index: %d queries as the game's walk; lot ids kept\n", asked);
}
