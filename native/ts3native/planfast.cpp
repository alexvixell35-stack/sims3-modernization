// [RouteSpeed] PlanFast (2026-12-23): two slow steps of a route plan, done with the same result. Included by ts3native.cpp after
// plancand.cpp. [measured on Icopolis] together 22 % of the time a waiting sim thread spent on an answer.
//
// Cell table clear (0x61C020, every search's reset): it drops each cell, the cell's search node and that node's parent, and each of
//   the three was a cache miss, one after the other (17 %). The cells are walked in the same order, the memory is asked for ahead.
// Polygon edges (0x67B190, world search): the segment is tested against every edge of a polygon (5 %). An edge whose box is away
//   from the segment's box cannot cross it.
// Check=1 (PlanFastCheck): every 64th polygon set asks the game too (`bad`).
static const DWORD PLF_LOOP = TS3A(0x0061C060), PLF_LOOPEND = TS3A(0x0061C0D0), PLF_POLYSITE = TS3A(0x00627B8C), PLF_POLY = TS3A(0x0067B190), PLF_INSIDE = TS3A(0x006772E0), PLF_CROSS = TS3A(0x007CDAA0),
                   PLF_EPS = TS3A(0x0106D6CC);
struct PlanFastCounters { volatile LONG mode; LONG check, bad, checks, clears[2], cells[2], clearUs[2], polys[2], polyTimed[2], polyNs[2]; };
extern "C" __declspec(dllexport) PlanFastCounters ts3native_planfast = {};
typedef u8(__fastcall* PlfPolyFn)(void* self, void*, u8** set, const float* a, const float* b);
typedef u8(__fastcall* PlfInsideFn)(void* self, void*, u8** set, const float* p);
typedef u8(__cdecl* PlfCrossFn)(const float* a, const float* b, const float* c, const float* d, float* at, float eps);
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
static void PlfReport();
static void __cdecl PlfClearAll(u8* cell, u8** bucket, u8* end) {
    PlanFastCounters& c = ts3native_planfast;
    const bool on = c.mode == 1;
    const LONGLONG t0 = PdNow();
    PlfClear(cell, bucket, end, on);
    InterlockedIncrement(&c.clears[on]), InterlockedExchangeAdd(&c.clearUs[on], PccUs(PdNow() - t0));
    PlfReport();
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

static void PlfReport() {  // about once a minute
    const PlanFastCounters& c = ts3native_planfast;
    static DWORD at;
    const DWORD now = GetTickCount();
    if (now - at < 60000) return;
    at = now;
    for (int m = 0; m < 2; m++)
        Log("plan fast: mode %ld, with mode %d: %ld table clears, %ld cells in %ld ms; polygon sets %ld, %ld ns each; checked %ld, bad %ld",
            c.mode, m, c.clears[m], c.cells[m], c.clearUs[m] / 1000, c.polys[m], c.polyNs[m] / max(c.polyTimed[m], 1L), c.checks, c.bad);
}
static void InstallPlanFast(const wchar_t* ini) {
    static const u8 kLoop[8] = {0x85, 0xF6, 0x74, 0x04, 0x83, 0x46, 0x28, 0x01}, kEnd[5] = {0x68, 0x5C, 0x9C, 0, 0};
    const CallSite s[] = {{PLF_POLYSITE, PLF_POLY, (void*)PlfPoly}};
    const int on = GetPrivateProfileIntW(L"RouteSpeed", L"PlanFast", 1, ini);  // 2 = installed, switch off
    if (!on || !PLF_LOOP || !PLF_LOOPEND || !PLF_POLYSITE || !PLF_INSIDE || !PLF_CROSS || !PLF_EPS) return;
    if (!Matches((void*)(uintptr_t)PLF_LOOP, kLoop, 8) || !Matches((void*)(uintptr_t)PLF_LOOPEND, kEnd, 5)) {
        Log("SKIP plan fast: 0x%08lX or 0x%08lX differs", PLF_LOOP, PLF_LOOPEND);
        return;
    }
    PlanFastCounters& c = ts3native_planfast;
    g_plfPoly = (PlfPolyFn)(uintptr_t)PLF_POLY, g_plfInside = (PlfInsideFn)(uintptr_t)PLF_INSIDE, g_plfCross = (PlfCrossFn)(uintptr_t)PLF_CROSS;
    g_plfEps = *(const float*)(uintptr_t)PLF_EPS, g_plfLoopEnd = PLF_LOOPEND;
    c.check = GetPrivateProfileIntW(L"RouteSpeed", L"PlanFastCheck", 0, ini);
    c.mode = on == 1 ? 1 : 0;
    if (!PatchCalls("plan fast", s, 1)) return;
    u8 j[8] = {0xE9, 0, 0, 0, 0, 0x90, 0x90, 0x90};
    const LONG rel = (LONG)((uintptr_t)PlfClearStub - (PLF_LOOP + 5));
    memcpy(j + 1, &rel, 4);
    const bool loop = Write((void*)(uintptr_t)PLF_LOOP, j, 8);
    Log("%s plan fast: table clear at 0x%08lX loads ahead, polygon edges by box (switch %ld, check %ld)", loop ? "OK  " : "PART", PLF_LOOP, c.mode, c.check);
}
