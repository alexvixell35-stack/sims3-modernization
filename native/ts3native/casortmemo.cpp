// [CasSortMemo] (2026-12-22): remembers the triangle order of a Sim part. Included by ts3native.cpp after savewrite.cpp (PatchCalls).
//
// The Sim model builder sorts the triangles of a see-through part (hair, lashes) at every build: 0x5D1960 counts, for each
// triangle, the vertices in front of its plane (triangles x vertices) and orders the list by that count. It runs on the main
// thread inside SimService_Update, 182-185 ms a part in EA's code (docs/247 §11.5) and 143 ms on average in four long frames with Apex's FastCasSort
// [inferred: Icopolis 1222j, 562 SimService frames of 20 ms and more in 43 min]. One step, so EA's time limit cannot split it.
// The order depends on the mesh only, and Sims of a town wear the same parts again and again.
// Fix: the call at 0x5D38F3 asks a table first. Key = the triangle list and the vertex count, so a hit can also be the same mesh
// with another body shape: its order is used too (the count only guides the draw order of see-through triangles).
// Works in front of either sort: a miss calls 0x5D1960, which Apex replaces at its entry.
// Log at a miss (first 40, then powers of two) and in the counter lines.
static const DWORD CSO_SITE = TS3A(0x005D38F3), CSO_SORT = TS3A(0x005D1960);
typedef void(__cdecl* CasSortFn)(WORD* idx, const u8* verts, DWORD nIdx, DWORD nVert, DWORD stride, DWORD off);
struct CsoEntry { u64 mesh, shape; WORD* order; DWORD n, used; LONG us; };
static const int kCsoEntries = 512;
static const DWORD kCsoSmall = 750000;  // indices x vertices under this: well under a millisecond, not worth an entry
static CsoEntry g_cso[kCsoEntries];
static SRWLOCK g_csoLock = SRWLOCK_INIT;
static CasSortFn g_csoOrig;
static DWORD g_csoBytes, g_csoMaxBytes, g_csoClock;
static LONG g_csoSmall, g_csoMiss, g_csoSame, g_csoShape, g_csoOut;  // calls: too small, sorted, same mesh and shape, same mesh only; entries dropped
static LONGLONG g_csoUs, g_csoSavedUs;

static u64 CsoMix(u64 h, u64 w) {
    h = (h ^ w) * 0x9E3779B97F4A7C15ull;
    return h ^ (h >> 32);
}
static u64 CsoHashMesh(const WORD* idx, DWORD nIdx, DWORD nVert) {
    u64 h = CsoMix(nIdx, nVert), w;
    DWORD i = 0;
    for (; i + 4 <= nIdx; i += 4) { memcpy(&w, idx + i, 8); h = CsoMix(h, w); }
    for (; i < nIdx; i++) h = CsoMix(h, idx[i]);
    return h;
}
static u64 CsoHashShape(const u8* v, DWORD nVert, DWORD stride) {  // x, y, z, w as the sort reads them: 4 shorts
    u64 h = nVert, w;
    for (DWORD i = 0; i < nVert; i++, v += stride) { memcpy(&w, v, 8); h = CsoMix(h, w); }
    return h;
}

static void CsoDrop(CsoEntry& e) {
    g_csoBytes -= e.n * 2;
    HeapFree(GetProcessHeap(), 0, e.order);
    e.order = NULL;
}

static void CsoStore(u64 mesh, u64 shape, const WORD* idx, DWORD n, LONG us) {
    if (n * 2 > g_csoMaxBytes) return;
    WORD* order = (WORD*)HeapAlloc(GetProcessHeap(), 0, n * 2);
    if (!order) return;
    memcpy(order, idx, n * 2);
    AcquireSRWLockExclusive(&g_csoLock);
    for (;;) {
        CsoEntry *spare = NULL, *oldest = NULL;
        for (CsoEntry& e : g_cso) {
            if (!e.order) { if (!spare) spare = &e; }
            else if (!oldest || (LONG)(e.used - oldest->used) < 0) oldest = &e;
        }
        if (spare && g_csoBytes + n * 2 <= g_csoMaxBytes) {
            const CsoEntry e = {mesh, shape, order, n, ++g_csoClock, us};
            *spare = e;
            g_csoBytes += n * 2;
            break;
        }
        CsoDrop(*oldest);  // there is one: the table is full, or its bytes are over the cap
        g_csoOut++;
    }
    ReleaseSRWLockExclusive(&g_csoLock);
}

static void CsoLogCounters() {
    if (!g_csoOrig) return;
    Log("cas sort memo: sorted %ld in %ld ms, remembered %ld (same shape %ld), saved %ld ms, small %ld, dropped %ld, %lu KB", g_csoMiss, (LONG)(g_csoUs / 1000),
        g_csoSame + g_csoShape, g_csoSame, (LONG)(g_csoSavedUs / 1000), g_csoSmall, g_csoOut, g_csoBytes / 1024);
}

static void __cdecl CasSortHook(WORD* idx, const u8* verts, DWORD nIdx, DWORD nVert, DWORD stride, DWORD off) {
    if ((u64)nIdx * nVert < kCsoSmall) {
        g_csoSmall++;
        g_csoOrig(idx, verts, nIdx, nVert, stride, off);
        return;
    }
    const u64 mesh = CsoHashMesh(idx, nIdx, nVert), shape = CsoHashShape(verts + (u8)off, nVert, (WORD)stride);
    bool hit = false;
    AcquireSRWLockExclusive(&g_csoLock);
    for (CsoEntry& e : g_cso)
        if (e.order && e.mesh == mesh && e.n == nIdx) {
            memcpy(idx, e.order, nIdx * 2);
            e.used = ++g_csoClock;
            (e.shape == shape ? g_csoSame : g_csoShape)++;
            g_csoSavedUs += e.us;
            hit = true;
            break;
        }
    ReleaseSRWLockExclusive(&g_csoLock);
    if (hit) return;
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    g_csoOrig(idx, verts, nIdx, nVert, stride, off);
    const LONG us = (LONG)UsSince(t0);
    g_csoUs += us;
    CsoStore(mesh, shape, idx, nIdx, us);
    const LONG n = ++g_csoMiss;
    if (n <= 40 || (n & (n - 1)) == 0) {
        Log("cas sort memo: %lu triangles x %lu vertices sorted in %ld.%ld ms", nIdx / 3, nVert, us / 1000, us / 100 % 10);
        CsoLogCounters();
    }
}

static void InstallCasSortMemo(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"CasSortMemo", L"Enabled", 1, ini)) return;
    const CallSite site = {CSO_SITE, CSO_SORT, (void*)CasSortHook};
    g_csoMaxBytes = (DWORD)Clamp(GetPrivateProfileIntW(L"CasSortMemo", L"MaxMB", 6, ini), 1, 64) << 20;
    g_csoOrig = (CasSortFn)(uintptr_t)CSO_SORT;
    if (!CSO_SITE || !PatchCalls("cas sort memo", &site, 1)) g_csoOrig = NULL;
}
