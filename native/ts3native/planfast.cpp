// [RouteSpeed] PlanFast (2026-12-23): three slow steps of a route plan, done with the same result. Included by ts3native.cpp after
// plancand.cpp. [measured on Icopolis] together 29 % of the time a waiting sim thread spent on an answer.
//
// Cell table clear (0x61C020, every search's reset): it drops each cell, the cell's search node and that node's parent, and each of
//   the three was a cache miss, one after the other (17 %). The cells are walked in the same order, the memory is asked for ahead.
// Lot edges (0x631050, after every footprint change on a lot): each tile along the four edges asks the lot's tree "does a footprint
//   block here?", 250 walks from the root for a 64 x 64 lot (7 %). A tile's rectangle lies in the strip around it, so a strip without a
//   blocking footprint answers all its tiles. Strips halve where something blocks and double where nothing does.
// Polygon edges (0x67B190, world search): the segment is tested against every edge of a polygon (5 %). An edge whose box is away
//   from the segment's box cannot cross it.
// Check=1 (PlanFastCheck): every 16th saved tile and every 64th polygon set asks the game too (`bad`).
static const DWORD PLF_LOOP = TS3A(0x0061C060), PLF_LOOPEND = TS3A(0x0061C0D0), PLF_RECTSITE = TS3A(0x0063143D), PLF_RECT = TS3A(0x006674F0),
                   PLF_EDGESITE = TS3A(0x0063CB03), PLF_EDGES = TS3A(0x00631050), PLF_FREE = TS3A(0x006282F0), PLF_KINDS = TS3A(0x006316B8),
                   PLF_POLYSITE = TS3A(0x00627B8C), PLF_POLY = TS3A(0x0067B190), PLF_INSIDE = TS3A(0x006772E0), PLF_CROSS = TS3A(0x007CDAA0),
                   PLF_EPS = TS3A(0x0106D6CC);
struct PlanFastCounters { volatile LONG mode; LONG check, bad, checks, clears[2], cells[2], clearUs[2], lots[2], lotUs[2], tiles[2], strips, saved, polys[2], polyTimed[2], polyNs[2]; };
extern "C" __declspec(dllexport) PlanFastCounters ts3native_planfast = {};
typedef u8*(__cdecl* PlfNextFn)(u8* node);
static PlfNextFn g_plfNext;
static const DWORD PLF_NEXT = TS3A(0x004E0B20);  // the next node of a sorted tree
typedef DWORD(__fastcall* PlfRectFn)(void* tree, void*, void* what, float x0, float y0, float x1, float y1, u8* list, DWORD flag);
typedef DWORD(__fastcall* PlfEdgesFn)(void* self, void*, u8* lot, u8* build);
typedef void(__fastcall* PlfFreeFn)(void* list, void*, u8* root);
typedef u8(__fastcall* PlfPolyFn)(void* self, void*, u8** set, const float* a, const float* b);
typedef u8(__fastcall* PlfInsideFn)(void* self, void*, u8** set, const float* p);
typedef u8(__cdecl* PlfCrossFn)(const float* a, const float* b, const float* c, const float* d, float* at, float eps);
static PlfRectFn g_plfRect;
static PlfEdgesFn g_plfEdges;
static PlfFreeFn g_plfFree;
static PlfPolyFn g_plfPoly;
static PlfInsideFn g_plfInside;
static PlfCrossFn g_plfCross;
static float g_plfEps;
static DWORD g_plfLoopEnd;

// ---- cell table clear ----
static u8* PlfNext(u8**& bucket) {  // the first cell of the next bucket in use; the table ends with a mark, which is never 0
    do bucket++; while (!*bucket);
    return *bucket;
}
static void PlfDrop(u8* cell) {  // the game's loop body
    ++*(LONG*)(cell + 0x28);
    u8* node = *(u8**)(cell + 0x38);
    (*(void(__fastcall***)(void*))node)[1](node);
    for (int i = 0; i < 2; i++) {
        LONG& refs = *(LONG*)(cell + 0x28);
        if (--refs) continue;
        refs = 1;
        (*(void(__fastcall***)(void*, void*, DWORD))(cell + 0x24))[0](cell + 0x24, NULL, 1);
    }
}
static void PlfAsk(const u8* p) { _mm_prefetch((const char*)p, _MM_HINT_T0); }
static void PlfAskCell(const u8* c) { PlfAsk(c + 0x24), PlfAsk(c + 0x38); }
static u8* PlfAskNode(const u8* c) {  // c is loaded; the next cell of its chain
    const u8* node = *(const u8* const*)(c + 0x38);
    u8* next = *(u8* const*)(c + 0x2C);
    PlfAsk(node), PlfAsk(node + 0x3C);
    if (!next) return NULL;
    PlfAskCell(next - 0x2C);
    return next - 0x2C;
}
static void PlfClear(u8* cell, u8** bucket, u8* end, bool ahead) {
    enum { FAR_ = 16, MID = 10, NEAR_ = 5 };  // buckets ahead: the cell, its node, that node's parent
    LONG n = 0;
    if (!ahead) {
        while (cell != end) {
            u8* next = *(u8**)(cell + 0x2C);
            PlfDrop(cell), n++;
            cell = next ? next - 0x2C : PlfNext(bucket);
        }
    } else {
        struct { u8 *cell, *chain; } q[FAR_];  // chain = the next cell of that bucket to ask for
        int got = 0;
        for (u8* c = cell; c != end && got < FAR_; c = PlfNext(bucket)) q[got].cell = c, q[got++].chain = NULL, PlfAskCell(c);
        bool more = got == FAR_ && *bucket != end;  // *bucket = the first one not in q
        for (int i = 0; got; i++, got--) {
            if (got > MID) q[(i + MID) % FAR_].chain = PlfAskNode(q[(i + MID) % FAR_].cell);
            for (int d = MID - 2; d > 0; d -= 2) {  // one more cell of the chain every second bucket
                if (got <= d || !q[(i + d) % FAR_].chain) continue;
                q[(i + d) % FAR_].chain = PlfAskNode(q[(i + d) % FAR_].chain);
            }
            if (got > NEAR_) {
                const u8* node = *(const u8* const*)(q[(i + NEAR_) % FAR_].cell + 0x38);
                PlfAsk(*(const u8* const*)(node + 0x18)), PlfAsk(*(const u8* const*)(node + 0x1C) + 0x20);
            }
            for (u8* c = q[i % FAR_].cell; c;) {
                u8* next = *(u8**)(c + 0x2C);
                PlfDrop(c), n++;
                c = next ? next - 0x2C : NULL;
            }
            if (more) {
                u8* c = *bucket;
                q[i % FAR_].cell = c, q[i % FAR_].chain = NULL, got++;
                PlfAskCell(c);
                more = PlfNext(bucket) != end;
            }
        }
    }
    InterlockedExchangeAdd(&ts3native_planfast.cells[ahead], n);
}
static void __cdecl PlfClearAll(u8* cell, u8** bucket, u8* end) {
    PlanFastCounters& c = ts3native_planfast;
    const bool on = c.mode == 1;
    const LONGLONG t0 = PdNow();
    PlfClear(cell, bucket, end, on);
    InterlockedIncrement(&c.clears[on]), InterlockedExchangeAdd(&c.clearUs[on], PccUs(PdNow() - t0));
}
// 0x61C060, top of the loop: esi = the first cell, ebp = its bucket, [esp+10h] = the end mark; the code after the loop uses ebx only
static __declspec(naked) void PlfClearStub() {
    __asm {
        push dword ptr [esp + 0x10]
        push ebp
        push esi
        call PlfClearAll
        add esp, 12
        jmp dword ptr [g_plfLoopEnd]
    }
}

// ---- lot edges ----
struct PlfRun { const u8* list; int clear, step; LONG held; };  // tiles below `clear` have no blocking footprint
static __declspec(thread) PlfRun t_plf;
static const u8 kPlfKinds[0x1D] = {0, 1, 2, 1, 2, 2, 2, 2, 0, 2, 2, 1, 1, 2, 2, 0, 0, 2, 0, 2, 1, 2, 1, 0, 1, 2, 2, 2, 0};  // the game's: 0 blocks, 1 = ask the object, 2 does not
// list = a sorted set: +4 its end mark, +8 the first node, +0xC the root, +0x14 the count (the insert 0x628340)
static bool PlfBlocks(u8* list) {  // the game's look at the footprints a rectangle found (0x631446)
    for (u8* x = *(u8**)(list + 8); x != list + 4; x = g_plfNext(x)) {
        u8* o = *(u8**)(x + 0x10);
        if (!o) continue;
        o += 4;
        const DWORD kind = (*(DWORD(__fastcall***)(void*))o)[2](o) - 1;
        if (kind > 0x1C || kPlfKinds[kind] == 2) continue;
        if (kPlfKinds[kind] == 0 || (u8)(*(DWORD(__fastcall***)(void*, void*, DWORD))o)[7](o, NULL, 0)) return true;
    }
    return false;
}
static void PlfEmpty(u8* list) {  // as the game before each tile (0x6313DC)
    g_plfFree(list, NULL, *(u8**)(list + 0xC));
    *(u8**)(list + 4) = *(u8**)(list + 8) = list + 4, *(DWORD*)(list + 0xC) = 0, list[0x10] = 0, *(DWORD*)(list + 0x14) = 0;
}
// tiles t .. end - 1 of an edge; edges 0 and 2 run along x, 1 and 3 along y
static DWORD PlfTile(void* tree, void* what, float x0, float y0, float x1, float y1, u8* list, DWORD flag, int edge, int t, int end) {
    PlanFastCounters& c = ts3native_planfast;
    const bool on = c.mode == 1;
    InterlockedIncrement(&c.tiles[on]);
    if (!on || edge < 0 || edge > 3 || t < 1 || t >= end || end > 1024) return g_plfRect(tree, NULL, what, x0, y0, x1, y1, list, flag);
    PlfRun& r = t_plf;
    if (t == 1 || r.list != list) r.list = list, r.clear = 0, r.step = end;
    if (t >= r.clear) {
        for (int n = Clamp(r.step, 1, end - t);; n = (n + 1) / 2) {
            if (n > 1) InterlockedIncrement(&c.strips);
            const float to = (float)(t + n);
            const DWORD hit = edge & 1 ? g_plfRect(tree, NULL, what, x0, y0, x1, n > 1 ? to : y1, list, flag) : g_plfRect(tree, NULL, what, x0, y0, n > 1 ? to : x1, y1, list, flag);
            const bool blocks = (u8)hit && PlfBlocks(list);
            if (n == 1) {
                r.step = blocks ? 1 : 2;
                return hit;
            }
            PlfEmpty(list);
            if (blocks) continue;
            r.clear = t + n, r.step = n * 2;
            break;
        }
    }
    InterlockedIncrement(&c.saved);
    if (c.check && !(++r.held & 15)) {
        InterlockedIncrement(&c.checks);
        if ((u8)g_plfRect(tree, NULL, what, x0, y0, x1, y1, list, flag) && PlfBlocks(list) && InterlockedIncrement(&c.bad) <= 20)
            Log("plan fast: edge %d tile %d of %d is blocked, its strip was not", edge, t, end);
        PlfEmpty(list);
    }
    return 0;
}
static DWORD __fastcall PlfRect(void* tree, void*, void* what, float x0, float y0, float x1, float y1, u8* list, DWORD flag) {
    const u8* f = (const u8*)_AddressOfReturnAddress() + 4 + 0x1C;  // the caller's locals start above our arguments
    return PlfTile(tree, what, x0, y0, x1, y1, list, flag, *(const int*)(f + 0x74), *(const int*)(f + 0x34), *(const int*)(f + 0x78));
}
static void PlfReport();
static DWORD __fastcall PlfEdges(void* self, void*, u8* lot, u8* build) {
    PlanFastCounters& c = ts3native_planfast;
    const bool on = c.mode == 1;
    const LONGLONG t0 = PdNow();
    t_plf.list = NULL;  // the last lot's strips
    const DWORD r = g_plfEdges(self, NULL, lot, build);
    InterlockedIncrement(&c.lots[on]), InterlockedExchangeAdd(&c.lotUs[on], PccUs(PdNow() - t0));
    PlfReport();
    return r;
}

// ---- polygon edges ----
static bool PlfAway(__m128 seg, const float* c, const float* d) {  // seg = {low x, low y, -high x, -high y} with a margin
    const __m128 p = _mm_loadl_pi(_mm_setzero_ps(), (const __m64*)c), q = _mm_loadl_pi(_mm_setzero_ps(), (const __m64*)d);
    const __m128 lo = _mm_min_ps(p, q), hi = _mm_max_ps(p, q);
    // away = high < low of the segment, or -low < -high of the segment
    return _mm_movemask_ps(_mm_cmplt_ps(_mm_movelh_ps(hi, _mm_sub_ps(_mm_setzero_ps(), lo)), seg)) != 0;
}
static u8 PlfCrosses(void* self, u8** set, const float* a, const float* b) {
    if (g_plfInside(self, NULL, set, a)) return 1;
    if (a[0] == b[0] && a[1] == b[1]) return 0;
    if (g_plfInside(self, NULL, set, b)) return 1;
    const float pad = 0.05f;
    const __m128 seg = _mm_setr_ps(min(a[0], b[0]) - pad, min(a[1], b[1]) - pad, -max(a[0], b[0]) - pad, -max(a[1], b[1]) - pad);
    for (u8** s = (u8**)set[0]; s != (u8**)set[1]; s += 4) {  // a polygon = {first, end, room for, name} of {x, y}
        const float *p = (const float*)s[0], *last = p + ((s[1] - s[0]) >> 3) * 2 - 2;
        for (const float* q = p; q < last; q += 2)
            if (!PlfAway(seg, q, q + 2) && g_plfCross(a, b, q, q + 2, NULL, g_plfEps)) return 1;
        if (!PlfAway(seg, last, p) && g_plfCross(a, b, last, p, NULL, g_plfEps)) return 1;
    }
    return 0;
}
static u8 __fastcall PlfPoly(void* self, void*, u8** set, const float* a, const float* b) {
    PlanFastCounters& c = ts3native_planfast;
    const bool on = c.mode == 1;
    const LONG n = InterlockedIncrement(&c.polys[on]);
    const LONGLONG t0 = n & 63 ? 0 : PdNow();
    const u8 r = on ? PlfCrosses(self, set, a, b) : g_plfPoly(self, NULL, set, a, b);
    if (!t0) return r;
    InterlockedIncrement(&c.polyTimed[on]), InterlockedExchangeAdd(&c.polyNs[on], (LONG)min(PccUs((PdNow() - t0) * 1000), 1000000));
    if (on && c.check) {
        InterlockedIncrement(&c.checks);
        if (!g_plfPoly(self, NULL, set, a, b) != !r && InterlockedIncrement(&c.bad) <= 20) Log("plan fast: segment %g %g to %g %g: %d, the game says %d", a[0], a[1], b[0], b[1], r, !r);
    }
    return r;
}

static void PlfReport() {  // about once a minute, while lots are built
    const PlanFastCounters& c = ts3native_planfast;
    static DWORD at;
    const DWORD now = GetTickCount();
    if (now - at < 60000) return;
    at = now;
    for (int m = 0; m < 2; m++)
        Log("plan fast: mode %ld, with mode %d: %ld table clears, %ld cells in %ld ms; lot edges %ld in %ld ms, %ld tiles; polygon sets %ld, %ld ns each; strips %ld, saved tiles %ld, checked %ld, bad %ld",
            c.mode, m, c.clears[m], c.cells[m], c.clearUs[m] / 1000, c.lots[m], c.lotUs[m] / 1000, c.tiles[m], c.polys[m], c.polyNs[m] / max(c.polyTimed[m], 1L), c.strips, c.saved, c.checks, c.bad);
}
static void InstallPlanFast(const wchar_t* ini) {
    static const u8 kLoop[8] = {0x85, 0xF6, 0x74, 0x04, 0x83, 0x46, 0x28, 0x01}, kEnd[5] = {0x68, 0x5C, 0x9C, 0, 0};
    static const u8 kAt[4] = {0x89, 0x5C, 0x24, 0x74}, kLen[4] = {0x89, 0x44, 0x24, 0x78}, kTile[4] = {0x89, 0x54, 0x24, 0x34};  // the caller's edge, last tile, tile
    const CallSite s[] = {{PLF_RECTSITE, PLF_RECT, (void*)PlfRect}, {PLF_EDGESITE, PLF_EDGES, (void*)PlfEdges}, {PLF_POLYSITE, PLF_POLY, (void*)PlfPoly}};
    const int on = GetPrivateProfileIntW(L"RouteSpeed", L"PlanFast", 1, ini);  // 2 = installed, switch off
    if (!on || !PLF_LOOP || !PLF_LOOPEND || !PLF_RECTSITE || !PLF_EDGESITE || !PLF_FREE || !PLF_KINDS || !PLF_POLYSITE || !PLF_INSIDE || !PLF_CROSS || !PLF_EPS || !PLF_NEXT) return;
    if (!Matches((void*)(uintptr_t)PLF_LOOP, kLoop, 8) || !Matches((void*)(uintptr_t)PLF_LOOPEND, kEnd, 5) || !Matches((void*)(uintptr_t)PLF_KINDS, kPlfKinds, 0x1D) ||
        !Matches((void*)(uintptr_t)(PLF_EDGES + 0x1C6), kAt, 4) || !Matches((void*)(uintptr_t)(PLF_EDGES + 0x237), kLen, 4) || !Matches((void*)(uintptr_t)(PLF_EDGES + 0x233), kTile, 4)) {
        Log("SKIP plan fast: 0x%08lX or 0x%08lX differs", PLF_LOOP, PLF_EDGES);
        return;
    }
    PlanFastCounters& c = ts3native_planfast;
    g_plfRect = (PlfRectFn)(uintptr_t)PLF_RECT, g_plfEdges = (PlfEdgesFn)(uintptr_t)PLF_EDGES, g_plfFree = (PlfFreeFn)(uintptr_t)PLF_FREE;
    g_plfPoly = (PlfPolyFn)(uintptr_t)PLF_POLY, g_plfInside = (PlfInsideFn)(uintptr_t)PLF_INSIDE, g_plfCross = (PlfCrossFn)(uintptr_t)PLF_CROSS;
    g_plfNext = (PlfNextFn)(uintptr_t)PLF_NEXT;
    g_plfEps = *(const float*)(uintptr_t)PLF_EPS, g_plfLoopEnd = PLF_LOOPEND;
    c.check = GetPrivateProfileIntW(L"RouteSpeed", L"PlanFastCheck", 0, ini);
    c.mode = on == 1 ? 1 : 0;
    if (!PatchCalls("plan fast", s, 3)) return;
    u8 j[8] = {0xE9, 0, 0, 0, 0, 0x90, 0x90, 0x90};
    const LONG rel = (LONG)((uintptr_t)PlfClearStub - (PLF_LOOP + 5));
    memcpy(j + 1, &rel, 4);
    const bool loop = Write((void*)(uintptr_t)PLF_LOOP, j, 8);
    Log("%s plan fast: table clear at 0x%08lX loads ahead, lot edges by strips, polygon edges by box (switch %ld, check %ld)", loop ? "OK  " : "PART", PLF_LOOP, c.mode, c.check);
}
