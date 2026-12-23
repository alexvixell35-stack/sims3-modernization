// [TypeIndex] (2026-12-22): "all objects of type T" answered from an index by class. Included by ts3native.cpp after nonsim.cpp
// (MdtStr, NsClassName) and savewrite.cpp (PatchCalls).
//
// Queries.GetObjects<T>() ends in the script host (0xD798F0), which walks its map of every script object in the world (0xD79800) and
// tests each one's type: Icopolis has 27,548 of them in 30,727 buckets, about 4 ms a call, also when T has three objects. Scripts of
// EA and of mods ask about 8 times a second. Lot.GetObjects<T>() (walker 0x7499B0) takes the lot's own objects and then looks at every
// object of the world lot (2,255 there) for the ones that name the lot: about 0.2 ms, 130 times a second. [measured, ico-1222s: 5.1 %
// and 4.3 % of the script time at ultra]
//
// World query: every class that has objects keeps a list of its map nodes. New nodes come only from the insert calls 0xD77A9A, 0xD80D63
// and 0xD75F45, one node leaves at a time at 0xD814B6. The game fills a node in after the insert, so a new node is sorted in at the
// next query, and one without an object waits. A clear or a load shows as a wrong count and has the index built again. Which classes
// fit T is asked once per class with the game's own test. The answer has the game's order (bucket, then chain), so it is the same.
// Lot query: the host looks every id up and tests its type afterwards (about 390 ids a call), so objects of a class that does not fit
// T are left out before it, the lot's own and the world lot's; one of unknown class stays in. Lot and room are read fresh.
// Runtime switch tiMode (+0x4EDC, --ab typeindex). Check=N: every Nth query is also answered by the game and compared; a difference
// turns the index off. Log "type index:" every 30 s with work.
struct TiNode { DWORD lo, hi, proxy, obj; TiNode* next; };
struct TiMap { DWORD alloc; TiNode** bucket; DWORD buckets, count; };
struct TiVec { DWORD *begin, *end, *cap; };
struct TiCls { DWORD klass; TiNode** a; int n, cap; };
struct TiHit { DWORD bucket; TiNode* node; };
struct TiAsk { DWORD klass; int seen, n, open, cap; WORD *fit, *wait; };  // fit = classes that fit, wait = not tested yet (no object)
typedef DWORD(__cdecl* TiInstFn)(DWORD obj, DWORD klass);
typedef void(__fastcall* TiWalkFn)(u8* host, void*, TiMap* map, DWORD klass, TiVec* out);
typedef void*(__fastcall* TiInsertFn)(TiMap* map, void*, DWORD* ret, const DWORD* value, DWORD hint);
typedef void*(__fastcall* TiEraseFn)(TiMap* map, void*, DWORD* ret, TiNode* node, DWORD bucket);
typedef void(__fastcall* TiGrowFn)(TiVec* v, void*, DWORD* at, const DWORD* value);
typedef int(__cdecl* LqWalkFn)(DWORD lo, DWORD hi, int room, TiVec* out);
typedef u8*(__fastcall* LqLotFn)(u8* mgr, void*, DWORD lo, DWORD hi, DWORD z);
typedef void(__fastcall* LqReserveFn)(TiVec* v, void*, DWORD n);
static TiInstFn g_tiInst;
static TiWalkFn g_tiWalk;
static TiInsertFn g_tiInsert;
static TiEraseFn g_tiErase;
static TiGrowFn g_tiGrow;
static LqWalkFn g_lqWalk;
static LqLotFn g_lqLot;
static LqReserveFn g_lqReserve;

static const int TI_CLS = 8192, TI_NEW = 4096, TI_HITS = 4096, TI_ASKS = 512, LQ_MAX = 8192, LQ_HASH = 131072;
static const WORD TI_NONE = 0xFFFF;
static TiCls g_tiCls[TI_CLS];
static WORD g_tiHash[TI_CLS * 2];  // class index + 1
static int g_tiClsN, g_tiIndexed, g_tiNewN;
static TiNode* g_tiNew[TI_NEW];
static TiHit g_tiHit[TI_HITS];
static TiAsk g_tiAsk[TI_ASKS];
static TiMap* g_tiMap;
static bool g_tiStale = true, g_tiBroken;
static volatile LONG g_tiBusy;
static int g_tiCheck, g_tiCheckAt, g_tiRebuilds, g_tiChecks, g_tiWrong;
struct TiStat { LONG n, found; u64 us; LONG maxUs; };
static TiStat g_tiStat[2][2], g_tiGame[2];  // [world 0 / lot 1][mode], the game's answer in checks
static DWORD g_tiLogTick;

// the world lot's objects as last seen, with their class
static DWORD g_lqPtr[LQ_MAX], g_lqLo[LQ_MAX], g_lqType, g_lqTick, g_tiFit[TI_CLS], g_tiFitNo;
static WORD g_lqCls[LQ_MAX];
static int g_lqN;
static bool g_lqStale = true;
struct LqKnown { DWORD ptr, lo; WORD cls; };
static LqKnown g_lqKnown[LQ_HASH];
static int g_lqKnownN;
struct LqId { DWORD lo, hi; };
static LqId g_lqIds[LQ_MAX * 2];  // own objects + world objects, both at most LQ_MAX

static bool TiFail(const char* why) {
    if (!g_tiBroken) Log("type index: off for this session: %s", why);
    g_tiBroken = true;
    return false;
}
// The script host has no lock: one thread at a time. A second one inside means the index cannot be trusted.
struct TiIn {
    bool ok;
    TiIn() : ok(!InterlockedExchange(&g_tiBusy, 1)) { if (!ok) TiFail("two threads at once"); }
    ~TiIn() { if (ok) g_tiBusy = 0; }
};
static bool TiGrowList(void** p, int* cap, int size) {
    const int want = *cap ? *cap * 2 : 8;
    void* q = *p ? HeapReAlloc(GetProcessHeap(), 0, *p, (SIZE_T)want * size) : HeapAlloc(GetProcessHeap(), 0, (SIZE_T)want * size);
    if (!q) return TiFail("no memory");
    *p = q, *cap = want;
    return true;
}
static int TiClass(DWORD klass) {  // its index, added if new; -1 = full
    DWORD h = (klass >> 3) * 2654435761u >> 18;  // 14 bits = TI_CLS * 2
    for (; g_tiHash[h]; h = (h + 1) & (TI_CLS * 2 - 1))
        if (g_tiCls[g_tiHash[h] - 1].klass == klass) return g_tiHash[h] - 1;
    if (g_tiClsN >= TI_CLS - 1) { TiFail("more than 8,191 classes"); return -1; }
    g_tiCls[g_tiClsN].klass = klass;
    g_tiHash[h] = (WORD)++g_tiClsN;
    return g_tiClsN - 1;
}
static DWORD TiKlass(DWORD obj) { return **(DWORD**)(uintptr_t)obj; }  // object -> vtable -> class
static bool TiAdd(TiNode* node) {
    const int c = TiClass(TiKlass(node->obj));
    if (c < 0) return false;
    TiCls& k = g_tiCls[c];
    if (k.n == k.cap && !TiGrowList((void**)&k.a, &k.cap, sizeof(k.a[0]))) return false;
    k.a[k.n++] = node, g_tiIndexed++;
    return true;
}
static void TiNote(TiNode* node) {  // a new node, not filled in yet
    if (g_tiNewN < TI_NEW) g_tiNew[g_tiNewN++] = node;
    else g_tiStale = true;
}
static bool TiReady(TiMap* m) {
    if (g_tiBroken) return false;
    if (g_tiMap != m || g_tiStale || (DWORD)(g_tiIndexed + g_tiNewN) != m->count) {
        for (int i = 0; i < g_tiClsN; i++) g_tiCls[i].n = 0;
        g_tiMap = m, g_tiIndexed = g_tiNewN = 0, g_tiStale = false, g_tiRebuilds++;
        memset(g_lqKnown, 0, sizeof(g_lqKnown)), g_lqKnownN = 0, g_lqStale = true;
        for (DWORD b = 0; b < m->buckets; b++)
            for (TiNode* p = m->bucket[b]; p; p = p->next)
                if (!p->obj) TiNote(p);
                else if (!TiAdd(p)) return false;
        if (g_tiStale || (DWORD)(g_tiIndexed + g_tiNewN) != m->count) return TiFail("the map's count does not fit its nodes");
        if (g_tiRebuilds > 200) return TiFail("built again more than 200 times");
    }
    for (int i = 0; i < g_tiNewN;) {
        if (!g_tiNew[i]->obj) { i++; continue; }
        if (!TiAdd(g_tiNew[i])) return false;
        g_tiNew[i] = g_tiNew[--g_tiNewN];
    }
    return true;
}
static void TiForget(TiNode* node) {
    for (int i = g_tiNewN - 1; i >= 0; i--)
        if (g_tiNew[i] == node) { g_tiNew[i] = g_tiNew[--g_tiNewN]; return; }
    if (node->obj) {
        const int c = TiClass(TiKlass(node->obj));
        if (c >= 0) {
            TiCls& k = g_tiCls[c];
            for (int i = 0; i < k.n; i++)
                if (k.a[i] == node) { k.a[i] = k.a[--k.n], g_tiIndexed--; return; }
        }
    }
    g_tiStale = true;  // sorted in under another object
}
static TiAsk* TiFits(DWORD klass) {  // the classes that fit klass; NULL = no memory
    TiAsk& q = g_tiAsk[(klass >> 4) & (TI_ASKS - 1)];
    if (q.klass != klass) q.klass = klass, q.seen = q.n = q.open = 0;
    if (q.cap < g_tiClsN) {
        const int cap = g_tiClsN + 512;
        WORD* a = (WORD*)(q.fit ? HeapReAlloc(GetProcessHeap(), 0, q.fit, cap * 4) : HeapAlloc(GetProcessHeap(), 0, cap * 4));
        if (!a) { TiFail("no memory"); return NULL; }
        q.fit = a, q.cap = cap, q.wait = a + cap;
        q.seen = q.n = q.open = 0;  // the second half moved
    }
    for (int i = 0; i < q.open;) {
        const TiCls& c = g_tiCls[q.wait[i]];
        if (!c.n) { i++; continue; }
        if (g_tiInst(c.a[0]->obj, klass)) q.fit[q.n++] = q.wait[i];
        q.wait[i] = q.wait[--q.open];
    }
    for (; q.seen < g_tiClsN; q.seen++) {
        const TiCls& c = g_tiCls[q.seen];
        if (!c.n) q.wait[q.open++] = (WORD)q.seen;
        else if (g_tiInst(c.a[0]->obj, klass)) q.fit[q.n++] = (WORD)q.seen;
    }
    return &q;
}
static int __cdecl TiByBucket(const void* a, const void* b) {
    const DWORD x = ((const TiHit*)a)->bucket, y = ((const TiHit*)b)->bucket;
    return x < y ? -1 : x > y;
}
static int TiCollect(TiMap* m, DWORD klass) {  // into g_tiHit in the game's order; -1 = let the game answer
    const TiAsk* q = TiFits(klass);
    if (!q) return -1;
    int n = 0;
    for (int i = 0; i < q->n; i++) {
        const TiCls& c = g_tiCls[q->fit[i]];
        if (n + c.n > TI_HITS) return -1;
        for (int j = 0; j < c.n; j++) g_tiHit[n].bucket = c.a[j]->lo % m->buckets, g_tiHit[n++].node = c.a[j];
    }
    qsort(g_tiHit, n, sizeof(g_tiHit[0]), TiByBucket);
    for (int i = 0, j; i < n; i = j) {  // one bucket: chain order
        for (j = i + 1; j < n && g_tiHit[j].bucket == g_tiHit[i].bucket; j++) {}
        if (j - i < 2) continue;
        int at = i;
        for (TiNode* p = m->bucket[g_tiHit[i].bucket]; p && at < j; p = p->next)
            for (int k = at; k < j; k++)
                if (g_tiHit[k].node == p) { g_tiHit[k].node = g_tiHit[at].node, g_tiHit[at++].node = p; break; }
    }
    return n;
}
static bool TiGoing(const u8* host, const TiNode* node) {  // waits to be destroyed: the game leaves it out
    const DWORD* const head = (const DWORD*)(host + 0xC04);
    for (const DWORD* p = (const DWORD*)(uintptr_t)head[0]; p != head; p = (const DWORD*)(uintptr_t)p[0])
        if (p[2] == node->lo && p[3] == node->hi) return true;
    return false;
}
static void TiDone(int kind, int mode, LARGE_INTEGER t0, LONG found) {
    TiStat& s = mode < 0 ? g_tiGame[kind] : g_tiStat[kind][mode];
    const LONG us = UsSince(t0);
    s.n++, s.found += found, s.us += (u64)us;
    if (us > s.maxUs) s.maxUs = us;
}
static void TiLog() {
    const DWORD now = GetTickCount();
    if (now - g_tiLogTick < 30000) return;
    g_tiLogTick = now;
    char s[2][160];
    for (int i = 0; i < 2; i++) {
        const TiStat &a = g_tiStat[i][1], &b = g_tiStat[i][0], &c = g_tiGame[i];
        _snprintf_s(s[i], sizeof(s[i]), _TRUNCATE, "index %ld in %ld us (max %ld), game %ld in %ld us (max %ld), found %ld", a.n, (LONG)a.us, a.maxUs, b.n + c.n,
                    (LONG)(b.us + c.us), b.maxUs > c.maxUs ? b.maxUs : c.maxUs, a.found + b.found);
    }
    Log("type index: mode %ld, world queries: %s; lot queries: %s; objects %d, classes %d, built %d, checks %d, wrong %d",
        ts3native_counters.tiMode, s[0], s[1], g_tiIndexed, g_tiClsN, g_tiRebuilds, g_tiChecks, g_tiWrong);
    memset(g_tiStat, 0, sizeof(g_tiStat)), memset(g_tiGame, 0, sizeof(g_tiGame));
}
static bool TiCheckNow() { return g_tiCheck && ++g_tiCheckAt % g_tiCheck == 0; }
static void TiWrong(const char* what, DWORD klass, int mine, int games) {
    char name[96];
    NsClassName(klass, name, sizeof(name));
    g_tiWrong++;
    Log("type index: WRONG %s of %s: index %d, game %d", what, name, mine, games);
    TiFail("a check failed");
}

static void __fastcall TiWalkHook(u8* host, void*, TiMap* m, DWORD klass, TiVec* out) {
    TiIn in;
    if (in.ok) TiLog();
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    const int had = (int)(out->end - out->begin);
    const int n = ts3native_counters.tiMode == 1 && in.ok && TiReady(m) ? TiCollect(m, klass) : -1;
    if (n < 0) {
        g_tiWalk(host, NULL, m, klass, out);
        TiDone(0, 0, t0, (LONG)(out->end - out->begin) - had);
        return;
    }
    int kept = 0;
    for (int i = 0; i < n; i++) if (!TiGoing(host, g_tiHit[i].node)) g_tiHit[kept++].node = g_tiHit[i].node;
    if (TiCheckNow()) {
        TiDone(0, 1, t0, kept);
        QueryPerformanceCounter(&t0);
        g_tiWalk(host, NULL, m, klass, out);
        const int games = (int)(out->end - out->begin) - had;
        TiDone(0, -1, t0, 0);
        g_tiChecks++;
        bool same = games == kept;
        for (int i = 0; same && i < kept; i++) same = out->begin[had + i] == g_tiHit[i].node->obj;
        if (!same) TiWrong("objects", klass, kept, games);
        return;
    }
    for (int i = 0; i < kept; i++) {
        const DWORD obj = g_tiHit[i].node->obj;
        if (out->end < out->cap) *out->end++ = obj;
        else g_tiGrow(out, NULL, out->end, &obj);
    }
    TiDone(0, 1, t0, kept);
}

static const TiNode* TiFind(const TiMap* m, DWORD lo, DWORD hi) {
    const TiNode* p = m->bucket[lo % m->buckets];
    while (p && (p->lo != lo || p->hi != hi)) p = p->next;
    return p;
}
static WORD LqClass(DWORD ptr, DWORD* lo) {
    if (!ptr) { *lo = 0; return TI_NONE; }
    const DWORD* o = (const DWORD*)(uintptr_t)ptr;
    *lo = o[2];
    DWORD h = (ptr >> 4) * 2654435761u >> 15;  // 17 bits = LQ_HASH
    for (; g_lqKnown[h].ptr; h = (h + 1) & (LQ_HASH - 1))
        if (g_lqKnown[h].ptr == ptr) {
            if (g_lqKnown[h].lo == o[2]) return g_lqKnown[h].cls;
            break;  // another object at this address now
        }
    const TiNode* p = TiFind(g_tiMap, o[2], o[3]);
    if (!p || !p->obj) return TI_NONE;
    const int c = TiClass(TiKlass(p->obj));
    if (c < 0) return TI_NONE;
    if (!g_lqKnown[h].ptr) g_lqKnownN++;
    g_lqKnown[h].ptr = ptr, g_lqKnown[h].lo = o[2], g_lqKnown[h].cls = (WORD)c;
    return (WORD)c;
}
static bool LqReady(const DWORD* a, int n) {
    if (n > LQ_MAX) return false;
    if (g_lqKnownN > LQ_HASH / 2) memset(g_lqKnown, 0, sizeof(g_lqKnown)), g_lqKnownN = 0;
    const DWORD now = GetTickCount();
    if (now - g_lqTick > 1000) g_lqTick = now, g_lqStale = true;  // every id read again once a second
    int i = 0;
    if (!g_lqStale) {
        const int both = n < g_lqN ? n : g_lqN;
        if (n == g_lqN && !memcmp(a, g_lqPtr, n * 4)) return true;
        while (i < both && a[i] == g_lqPtr[i]) i++;
    }
    for (; i < n; i++) g_lqPtr[i] = a[i], g_lqCls[i] = LqClass(a[i], &g_lqLo[i]);
    g_lqN = n, g_lqStale = false;
    return !g_tiBroken;
}
static const DWORD* LqPart(DWORD obj, DWORD bit) {  // 0x935770: the object's world component (lot +8, room +0x20), NULL = none
    const DWORD mask = *(const DWORD*)(uintptr_t)(obj + 0x2C);
    if (!(mask & bit)) return NULL;
    DWORD x = (bit - 1) & mask;
    x -= (x >> 1) & 0x55555555;
    x = (x & 0x33333333) + ((x >> 2) & 0x33333333);
    x = (((x + (x >> 4)) & 0x0F0F0F0F) * 0x01010101) >> 24;
    return *(const DWORD* const*)(uintptr_t)(obj + x * 4 + 0x34);
}
static int LqCollect(const DWORD* own, int nOwn, const DWORD* world, int nWorld, DWORD bit, DWORD lo, DWORD hi, int room, DWORD klass) {  // ids into g_lqIds; -1 = the game
    if (nOwn > LQ_MAX || !LqReady(world, nWorld)) return -1;
    const TiAsk* q = TiFits(klass);
    if (!q) return -1;
    if (!++g_tiFitNo) memset(g_tiFit, 0, sizeof(g_tiFit)), g_tiFitNo = 1;
    for (int i = 0; i < q->n; i++) g_tiFit[q->fit[i]] = g_tiFitNo;
    int n = 0;
    for (int i = 0; i < nOwn; i++) {
        const DWORD* o = (const DWORD*)(uintptr_t)own[i];
        if (!o) return -1;
        DWORD id;
        const WORD c = LqClass(own[i], &id);
        if (c != TI_NONE && g_tiFit[c] != g_tiFitNo) continue;
        if (room != -1) {
            const DWORD* p = LqPart(own[i], bit);
            if (!p) return -1;
            if ((int)p[8] != room) continue;
        }
        g_lqIds[n].lo = o[2], g_lqIds[n++].hi = o[3];
    }
    for (int i = 0; i < nWorld; i++) {
        if (g_lqCls[i] != TI_NONE && g_tiFit[g_lqCls[i]] != g_tiFitNo || !g_lqPtr[i]) continue;
        const DWORD* p = LqPart(g_lqPtr[i], bit);
        if (!p || p[2] != lo || p[3] != hi || room != -1 && (int)((int)p[8] == room) != room) continue;  // the game's own room test (0x749AE1)
        const DWORD* o = (const DWORD*)(uintptr_t)g_lqPtr[i];
        g_lqIds[n].lo = o[2], g_lqIds[n++].hi = o[3];
    }
    return n;
}
typedef DWORD(__fastcall* LqCountFn)(u8* host, void*, DWORD type, const LqId* ids, DWORD n);
// The same for counts (0xD74C00). No ids = Queries.CountObjects<T>(), which walks the whole map like GetObjects<T>() did: the index counts.
static LqCountFn g_lqCount;
static DWORD __fastcall LqCountHook(u8* host, void*, DWORD type, const LqId* ids, DWORD n) {
    TiMap* const m = (TiMap*)(host + 0x1658);
    if (ts3native_counters.tiMode != 1 || !type || ids) return g_lqCount(host, NULL, type, ids, n);
    TiIn in;
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    const DWORD klass = ((DWORD(__cdecl*)(DWORD))(uintptr_t)TS3A(0x00E70D50))(*(const DWORD*)(uintptr_t)(type + 4));
    const int k = klass && in.ok && TiReady(m) ? TiCollect(m, klass) : -1;
    if (k < 0) return g_lqCount(host, NULL, type, ids, n);
    DWORD r = 0;
    for (int i = 0; i < k; i++) r += !TiGoing(host - 8, g_tiHit[i].node);
    TiDone(0, 1, t0, (LONG)r);
    if (TiCheckNow()) {
        const DWORD games = g_lqCount(host, NULL, type, ids, n);
        g_tiChecks++;
        if (games != r) TiWrong("object count", klass, (int)r, (int)games);
        return games;
    }
    return r;
}
static bool LqSame(int n, const LqId* game, int games, DWORD klass) {  // the game's ids are mine plus some that do not fit klass
    int j = 0;
    for (int i = 0; i < games; i++) {
        if (j < n && g_lqIds[j].lo == game[i].lo && g_lqIds[j].hi == game[i].hi) { j++; continue; }
        const TiNode* p = TiFind(g_tiMap, game[i].lo, game[i].hi);
        if (!p) p = TiFind(g_tiMap + 2, game[i].lo, game[i].hi);  // the second map (0x20 further on): new this tick
        if (p && p->obj && g_tiInst(p->obj, klass)) return false;
    }
    return j == n;
}
static int __cdecl LqWalkHook(DWORD lo, DWORD hi, int room, TiVec* out) {
    TiIn in;
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    u8* const mgr = *(u8**)(uintptr_t)TS3A(0x011ECBC4);
    u8* const world = mgr ? *(u8**)(mgr + 0xB0) : NULL;
    int n = -1;
    DWORD klass = 0;
    if (ts3native_counters.tiMode == 1 && world && g_lqType && g_tiMap && in.ok && TiReady(g_tiMap)) {
        u8* const lot = g_lqLot(mgr, NULL, lo, hi, 0);
        klass = ((DWORD(__cdecl*)(DWORD))(uintptr_t)TS3A(0x00E70D50))(*(DWORD*)(uintptr_t)(g_lqType + 4));
        if (lot && lot != world && klass) {
            const TiVec &a = *(const TiVec*)(lot + 0x14), &b = *(const TiVec*)(world + 0x14);
            n = LqCollect(a.begin, (int)(a.end - a.begin), b.begin, (int)(b.end - b.begin), *(const DWORD*)(uintptr_t)TS3A(0x011ECF08), lo, hi, room, klass);
        }
    }
    if (n < 0) {
        const int r = g_lqWalk(lo, hi, room, out);
        TiDone(1, 0, t0, r);
        return r;
    }
    if (TiCheckNow()) {
        TiDone(1, 1, t0, n);
        QueryPerformanceCounter(&t0);
        const int r = g_lqWalk(lo, hi, room, out);
        TiDone(1, -1, t0, 0);
        g_tiChecks++;
        if (!LqSame(n, (const LqId*)out->begin, r, klass)) TiWrong("lot objects", klass, n, r);
        return r;
    }
    g_lqReserve(out, NULL, (DWORD)n);
    memcpy(out->begin, g_lqIds, n * sizeof(LqId));
    out->end = out->begin + n * 2;
    TiDone(1, 1, t0, n);
    return n;
}
static __declspec(naked) void LqWalkThunk() {  // inside the call's frame: [ebp + 8] = its System.Type
    __asm {
        mov eax, [ebp + 8]
        mov g_lqType, eax
        jmp LqWalkHook
    }
}

static void* __fastcall TiInsertHook(TiMap* m, void*, DWORD* ret, const DWORD* value, DWORD hint) {
    void* const r = g_tiInsert(m, NULL, ret, value, hint);  // ret: node, bucket, byte 1 = new
    if ((ret[2] & 0xFF) && m == g_tiMap) {
        TiIn in;
        if (in.ok) TiNote((TiNode*)(uintptr_t)ret[0]);
    }
    return r;
}
static void* __fastcall TiEraseHook(TiMap* m, void*, DWORD* ret, TiNode* node, DWORD bucket) {
    if (m == g_tiMap && !g_tiBroken) {
        TiIn in;
        if (in.ok && !g_tiStale) TiForget(node);
        for (int i = 0; i < g_lqN; i++) if (g_lqLo[i] == node->lo) { g_lqStale = true; break; }
    }
    return g_tiErase(m, NULL, ret, node, bucket);
}

static void InstallTypeIndex(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"TypeIndex", L"Enabled", 1, ini);  // 1 = on, 2 = installed with the switch off
    if (!on) return;
    g_tiCheck = Clamp(GetPrivateProfileIntW(L"TypeIndex", L"Check", 0, ini), 0, 100000);
    const DWORD walk = TS3A(0x00D79800), insert = TS3A(0x00D72BF0), erase = TS3A(0x00D71E40), lotWalk = TS3A(0x007499B0);
    g_tiInst = (TiInstFn)(uintptr_t)TS3A(0x00EA3820), g_tiWalk = (TiWalkFn)(uintptr_t)walk, g_tiInsert = (TiInsertFn)(uintptr_t)insert;
    g_tiErase = (TiEraseFn)(uintptr_t)erase, g_tiGrow = (TiGrowFn)(uintptr_t)TS3A(0x00B7B1E0), g_lqWalk = (LqWalkFn)(uintptr_t)lotWalk;
    g_lqLot = (LqLotFn)(uintptr_t)TS3A(0x00C62D40), g_lqReserve = (LqReserveFn)(uintptr_t)TS3A(0x00749950);
    const CallSite sites[] = {{TS3A(0x00D79A61), walk, (void*)TiWalkHook}, {TS3A(0x00D77A9A), insert, (void*)TiInsertHook},
                              {TS3A(0x00D80D63), insert, (void*)TiInsertHook}, {TS3A(0x00D75F45), insert, (void*)TiInsertHook},
                              {TS3A(0x00D814B6), erase, (void*)TiEraseHook}};
    if (!walk || !insert || !erase || !g_tiInst || !g_tiGrow || !PatchCalls("type index", sites, _countof(sites))) return;
    const CallSite lots[] = {{TS3A(0x00749D7B), lotWalk, (void*)LqWalkThunk}, {TS3A(0x00749C09), lotWalk, (void*)LqWalkThunk}};
    if (!lotWalk || !g_lqLot || !g_lqReserve || !TS3A(0x00E70D50) || !TS3A(0x011ECBC4) || !TS3A(0x011ECF08) || !PatchCalls("type index, lots", lots, 2))
        Log("type index: lot queries stay the game's");
    static const u8 kCountPro[7] = {0x83, 0xEC, 0x18, 0x8B, 0x44, 0x24, 0x1C};
    const DWORD count = TS3A(0x00D74C00), classOf = TS3A(0x00E70D50);
    if (!count || !classOf || !InstallDetour("count objects", count, kCountPro, sizeof(kCountPro), (void*)LqCountHook, &g_lqCount))
        Log("type index: counts stay the game's");
    ts3native_counters.tiMode = on == 1 ? 1 : 0;
    Log("type index: Enabled=%d Check=%d (switch %ld)", on, g_tiCheck, ts3native_counters.tiMode);
}
