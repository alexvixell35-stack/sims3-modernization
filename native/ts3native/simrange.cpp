// [SimRange] (2026-12-23): "which Sims are within r metres" looks at the Sims only. Included by ts3native.cpp after typeindex.cpp.
//
// Queries.GetObjects<Sim>(position, radius) (0x7496E0) asks the shape quadtree for type 12 = every object, Sim and vehicle (mask 0x70),
// and the script host drops what is no Sim afterwards. The tree keeps shapes in plain linked lists and tests each one's mask after
// loading it, a cache miss a shape. Icopolis has 78,000 shapes in the tree, 142 of them Sims: a 10 m question walks 961 shapes on average
// (up to 2,316). Reaction broadcasters ask it all day: 402 ms a minute of the script thread, TreeOfProsperity 74. [measured, ico-1223n/o]
//
// Shapes of Sims (type bit 0x40) and vehicles (0x20) are kept in a list, filled where the realm adds a shape and emptied where it removes
// one. A question for only these types is answered from the list with the game's own test: enabled bit, distance from the feet or from the
// head (vtable +0x14 = height) within the radius. Type bits never change while a shape is in the tree, the flag bits do and are read
// fresh; +0x48 (tree link) says if the shape is filed at all. The script question passes type 6 (Sims) in place of 12 when T is Sim.
// Same objects, other order: the list's, not the tree's. Sim thread only, a route worker keeps the tree.
// Runtime switch mode (--ab simrange). Check=N: every Nth script question is asked both ways and timed; the host counts Sims that were left out.
struct SimRangeCounters {
    volatile LONG mode;
    LONG shapes, n[2], us[2], maxUs[2], found[2];  // script questions for Sims, by mode
    LONG tree[2], walked, checks, wrong, check, broken;  // all questions answered by the game's tree / by the list
};
extern "C" __declspec(dllexport) SimRangeCounters ts3native_simrange = {};
typedef DWORD(__fastcall* SnrQueryFn)(u8* tree, void*, const float* pos, float r, DWORD mask, DWORD grow, TiVec* out);
typedef DWORD(__fastcall* SnrShapeFn)(u8* tree, void*, u8* shape);
typedef BYTE(__fastcall* SnrRangeFn)(u8* world, void*, const float* pos, float r, DWORD type, TiVec* out);
typedef float(__fastcall* SnrHeightFn)(const u8* shape);
static SnrQueryFn g_snrQuery;
static SnrShapeFn g_snrInsert, g_snrRemove;
static SnrRangeFn g_snrRange;
static TiGrowFn g_snrPush;
static const DWORD* g_snrSimTid = (const DWORD*)(uintptr_t)TS3A(0x011D8A8C);
static const DWORD SNR_TYPES = 0x60;
static const int SNR_MAX = 4096;
static u8 *g_snrShape[SNR_MAX], *g_snrTree[SNR_MAX];
static int g_snrN;
static DWORD g_snrKlass;  // Sims3.Gameplay.Actors.Sim

static void SnrOff(const char* why) {
    if (!ts3native_simrange.broken) Log("sim range: off for this session: %s", why);
    ts3native_simrange.broken = 1;
}
static DWORD __fastcall SnrInsertHook(u8* tree, void*, u8* shape) {
    const DWORD r = g_snrInsert(tree, NULL, shape);
    if (!(*(const DWORD*)(shape + 0x34) & SNR_TYPES)) return r;
    for (int i = g_snrN - 1; i >= 0; i--)
        if (g_snrShape[i] == shape) { g_snrTree[i] = tree; return r; }
    if (g_snrN == SNR_MAX) { SnrOff("more than 4,096 Sims and vehicles"); return r; }
    g_snrShape[g_snrN] = shape, g_snrTree[g_snrN++] = tree;
    ts3native_simrange.shapes = g_snrN;
    return r;
}
static DWORD __fastcall SnrRemoveHook(u8* tree, void*, u8* shape) {
    if (*(const DWORD*)(shape + 0x34) & SNR_TYPES)
        for (int i = g_snrN - 1; i >= 0; i--)
            if (g_snrShape[i] == shape) {
                g_snrShape[i] = g_snrShape[--g_snrN], g_snrTree[i] = g_snrTree[g_snrN];
                ts3native_simrange.shapes = g_snrN;
                break;
            }
    return g_snrRemove(tree, NULL, shape);
}
static bool SnrScan(const u8* tree, const float* pos, float r, DWORD mask, TiVec* out) {
    DWORD* const end0 = out->end;
    __try {
        const float r2 = r * r;
        const DWORD flags = mask & 0xFFFF0000;
        for (int i = 0; i < g_snrN; i++) {
            const u8* const s = g_snrShape[i];
            if (g_snrTree[i] != tree || (*(const DWORD*)(s + 0x34) & mask) <= flags || !*(const DWORD*)(s + 0x48)) continue;
            const float *p = (const float*)(s + 0x10), x = p[0] - pos[0], z = p[2] - pos[2];
            if (z * z + x * x > r2) continue;
            const float y = p[1] - pos[1];
            if (z * z + y * y + x * x > r2) {
                const float t = (*(const SnrHeightFn* const*)s)[5](s) + y;
                if (z * z + t * t + x * x > r2) continue;
            }
            const DWORD v = (DWORD)(uintptr_t)s;
            if (out->end < out->cap) *out->end++ = v;
            else g_snrPush(out, NULL, out->end, &v);
        }
        return true;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        SnrOff("a shape could not be read");
        if (end0) out->end = out->begin + (end0 - out->begin);
        return false;
    }
}
static DWORD __fastcall SnrQueryHook(u8* tree, void*, const float* pos, float r, DWORD mask, DWORD grow, TiVec* out) {
    SimRangeCounters& c = ts3native_simrange;
    const DWORD types = mask & 0xFFFF;
    if (c.mode == 1 && !c.broken && types && !(types & ~SNR_TYPES) && !(grow & 0xFF) && GetCurrentThreadId() == *g_snrSimTid && out->begin == out->end &&
        SnrScan(tree, pos, r, mask, out)) {
        c.tree[1]++, c.walked += g_snrN;
        return out->begin != out->end;
    }
    InterlockedIncrement(&c.tree[0]);
    return g_snrQuery(tree, NULL, pos, r, mask, grow, out);
}

static bool SnrIsSim(DWORD type) {
    const DWORD k = type ? ((DWORD(__cdecl*)(DWORD))(uintptr_t)TS3A(0x00E70D50))(*(const DWORD*)(uintptr_t)(type + 4)) : 0;
    if (!k || g_snrKlass) return k && k == g_snrKlass;
    char name[96];
    NsClassName(k, name, sizeof(name));
    if (strcmp(name, "Sims3.Gameplay.Actors.Sim")) return false;
    g_snrKlass = k;
    return true;
}
// every Sim of the wide answer must be in the narrow one, and nothing else may be new
static void SnrCheck(u8* world, DWORD type, const float* pos, float r, const TiVec* got) {
    SimRangeCounters& c = ts3native_simrange;
    TiVec w[2] = {};  // the game's vector has a fourth word, the allocator's name
    ((DWORD*)w)[3] = TS3A(0x01003D7C);
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    g_snrRange(world, NULL, pos, r, 12, w);
    const LONG us = (LONG)UsSince(t0);
    c.n[0]++, c.us[0] += us, c.found[0] += (LONG)(w->end - w->begin) / 2;
    if (us > c.maxUs[0]) c.maxUs[0] = us;
    u64 *const a = (u64*)w->begin, *const b = (u64*)got->begin;
    const int n = (int)(w->end - w->begin) / 2, m = (int)(got->end - got->begin) / 2;
    int extra = m, left = 0;
    for (int i = 0; i < n; i++) {
        bool in = false;
        for (int j = 0; j < m && !in; j++) in = b[j] == a[i];
        if (in) extra--;
        else a[left++] = a[i];
    }
    int sims = 0;
    if (left) {
        u8* const host = ((u8*(__cdecl*)())(uintptr_t)TS3A(0x007692B0))();
        typedef const u8*(__fastcall* ArrayFn)(u8* host, void*, DWORD type, const u64* ids, DWORD n);
        const u8* const arr = (*(const ArrayFn* const*)host)[0xC0 / 4](host, NULL, type, a, (DWORD)left);
        if (arr) sims = *(const int*)(arr + 0xC);
    }
    c.checks++;
    if (sims || extra)
        if (c.wrong++ < 20) Log("sim range: check: %d Sims left out, %d too many (%d of %d within %.1f m)", sims, extra, m, n, r);
    if (w->begin) ((void(__cdecl*)(void*))(uintptr_t)TS3A(0x004E3F70))(w->begin);
}
static BYTE __fastcall SnrRangeHook(u8* world, DWORD type, const float* pos, float r, DWORD kind, TiVec* out) {
    SimRangeCounters& c = ts3native_simrange;
    if (kind != 12 || !SnrIsSim(type)) return g_snrRange(world, NULL, pos, r, kind, out);
    const int on = c.mode == 1 && !c.broken;
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    const BYTE got = g_snrRange(world, NULL, pos, r, on ? 6 : 12, out);
    const LONG us = (LONG)UsSince(t0);
    c.n[on]++, c.us[on] += us, c.found[on] += (LONG)(out->end - out->begin) / 2;
    if (us > c.maxUs[on]) c.maxUs[on] = us;
    static int at;
    if (on && c.check && ++at >= c.check) at = 0, SnrCheck(world, type, pos, r, out);
    static DWORD tick;
    const DWORD now = GetTickCount();
    if (now - tick >= 60000) {
        tick = now;
        Log("sim range: list: %ld questions in %ld us (max %ld), %ld found; tree: %ld in %ld us (max %ld), %ld found; %ld Sims and vehicles; all range "
            "questions: list %ld, tree %ld; checked %ld, wrong %ld",
            c.n[1], c.us[1], c.maxUs[1], c.found[1], c.n[0], c.us[0], c.maxUs[0], c.found[0], c.shapes, c.tree[1], c.tree[0], c.checks, c.wrong);
    }
    return got;
}
static __declspec(naked) void SnrRangeThunk() {  // inside the call's frame: [ebp + 8] = its System.Type
    __asm {
        mov edx, [ebp + 8]
        jmp SnrRangeHook
    }
}

static bool SnrPatch() {
    const DWORD query = TS3A(0x00681E00), insert = TS3A(0x006818F0), remove = TS3A(0x006819D0), range = TS3A(0x00686C20);
    g_snrQuery = (SnrQueryFn)(uintptr_t)query, g_snrInsert = (SnrShapeFn)(uintptr_t)insert, g_snrRemove = (SnrShapeFn)(uintptr_t)remove;
    g_snrRange = (SnrRangeFn)(uintptr_t)range, g_snrPush = (TiGrowFn)(uintptr_t)TS3A(0x008621C0);
    const CallSite sites[] = {{TS3A(0x00682470), insert, (void*)SnrInsertHook}, {TS3A(0x006820C1), remove, (void*)SnrRemoveHook},
                              {TS3A(0x006825D0), query, (void*)SnrQueryHook}, {TS3A(0x00682675), query, (void*)SnrQueryHook},
                              {TS3A(0x00749726), range, (void*)SnrRangeThunk}, {TS3A(0x007497BF), range, (void*)SnrRangeThunk}};
    return query && insert && remove && range && g_snrPush && PatchCalls("sim range", sites, _countof(sites));
}
static void InstallSimRange(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"SimRange", L"Enabled", 1, ini);  // 1 = on, 2 = installed with the switch off
    if (!on || !TS3A(0x00E70D50) || !TS3A(0x007692B0) || !TS3A(0x004E3F70) || !TS3A(0x01003D7C) || !TS3A(0x011D8A8C) || !SnrPatch()) return;
    ts3native_simrange.check = Clamp(GetPrivateProfileIntW(L"SimRange", L"Check", 0, ini), 0, 100000);
    ts3native_simrange.mode = on == 1;
    Log("sim range: Enabled=%d Check=%ld", on, ts3native_simrange.check);
}
