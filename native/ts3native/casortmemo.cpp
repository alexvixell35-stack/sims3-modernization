// [CasSortMemo] (2026-12-22): remembers the triangle order of a Sim part. Included by ts3native.cpp after savewrite.cpp (PatchCalls).
//
// The Sim model builder sorts the triangles of a see-through part (hair, lashes) at every build: 0x5D1960 counts, for each
// triangle, the vertices in front of its plane (triangles x vertices) and orders the list by that count. It runs on the main
// thread inside SimService_Update, 182-185 ms a part in EA's code (docs/247 §11.5) and 143 ms on average in four long frames with Apex's FastCasSort
// [inferred: Icopolis 1222j, 562 SimService frames of 20 ms and more in 43 min]. One step, so EA's time limit cannot split it.
// The order depends on the mesh only, and Sims of a town wear the same parts again and again.
// Fix: the call at 0x5D38F3 asks a table first. Key = the triangle list and the vertex count, so a hit can also be the same mesh
// with another body shape: its order is used too (the count only guides the draw order of see-through triangles).
// A first-time mesh is sorted by CsoSortFast (FastSort=1): the game's own operations in the game's order, four vertices per
// instruction, so the counts and the order are bit for bit the same (steerro-test runs both). EA's code: about 29 ns a test,
// 60-100 ms a part. Apex Radiance has a fast sort too, but its first 16 calls of a session also run EA's code as a check, and
// behind this table the first 16 calls are nearly all the calls there are. FastSort=0: a miss calls 0x5D1960 as before.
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
static int g_csoFast, g_csoCheck;  // ini FastSort, SortCheck
static LONG g_csoChecked, g_csoWrong;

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

// 1 / sqrt(l) as the game does it: rsqrtps and two Newton steps, same grouping
static __forceinline __m128 CsoInvLen(__m128 l) {
    const __m128 one = _mm_set1_ps(1.0f), half = _mm_set1_ps(0.5f), r = _mm_rsqrt_ps(l);
    const __m128 s = _mm_add_ps(_mm_mul_ps(_mm_sub_ps(one, _mm_mul_ps(_mm_mul_ps(r, r), l)), _mm_mul_ps(half, r)), r);
    return _mm_add_ps(_mm_mul_ps(_mm_sub_ps(one, _mm_mul_ps(_mm_mul_ps(s, s), l)), _mm_mul_ps(half, s)), s);
}
static __forceinline __m128 CsoLen2(__m128 x, __m128 y, __m128 z) {
    return _mm_add_ps(_mm_add_ps(_mm_mul_ps(z, z), _mm_mul_ps(y, y)), _mm_mul_ps(x, x));
}

// The game's 0x5D1960: per triangle the number of vertices in front of its plane, then a stable sort, highest count first.
// false = no memory, nothing changed.
static bool CsoSortFast(WORD* idx, const u8* verts, DWORD nIdx, DWORD nVert, DWORD stride, DWORD off) {
    const DWORD nTri = nIdx / 3, quads = (nVert + 3) / 4;
    if (nVert > 0xFFFF) return false;  // the game's vertex index is 16 bits
    const DWORD fl = quads * 16, bytes = 16 + fl * 3 + nTri * 4 + (nVert + 1) * 4 + nTri * 6;
    u8* mem = (u8*)HeapAlloc(GetProcessHeap(), 0, bytes);
    if (!mem) return false;
    float* px = (float*)(((uintptr_t)mem + 15) & ~(uintptr_t)15);
    float *py = px + quads * 4, *pz = py + quads * 4;
    DWORD *cnt = (DWORD*)(pz + quads * 4), *at = cnt + nTri;
    WORD* out = (WORD*)(at + nVert + 1);
    const auto load = [&](DWORD i) {  // x, y, z over w
        const short* v = (const short*)(verts + i * (WORD)stride + (u8)off);
        return _mm_div_ps(_mm_setr_ps(v[0], v[1], v[2], v[0]), _mm_set1_ps(v[3]));
    };
    for (DWORD i = 0; i < quads * 4; i++) {
        __m128 p = _mm_castsi128_ps(_mm_set1_epi32(0x7FC00000));  // past the end: not a number, never counted
        if (i < nVert) p = load(i);
        _mm_store_ss(px + i, p);
        _mm_store_ss(py + i, _mm_shuffle_ps(p, p, 1));
        _mm_store_ss(pz + i, _mm_shuffle_ps(p, p, 2));
    }
    memset(at, 0, (nVert + 1) * 4);
    const __m128 eps = _mm_set1_ps(1.1920928955078125e-07f);  // [0xFE3474]
    for (DWORD t = 0; t < nTri; t++) {
        const __m128 a = load(idx[t * 3]), d1 = _mm_sub_ps(load(idx[t * 3 + 1]), a), d2 = _mm_sub_ps(load(idx[t * 3 + 2]), a);
        const auto unit = [](__m128 d) {
            const __m128 l = CsoLen2(_mm_shuffle_ps(d, d, 0), _mm_shuffle_ps(d, d, 0x55), _mm_shuffle_ps(d, d, 0xAA));
            return _mm_mul_ps(CsoInvLen(l), d);
        };
        const __m128 u = unit(d1), v = unit(d2);
        const __m128 n = _mm_sub_ps(_mm_mul_ps(_mm_shuffle_ps(v, v, 0x12), _mm_shuffle_ps(u, u, 9)),
                                    _mm_mul_ps(_mm_shuffle_ps(v, v, 9), _mm_shuffle_ps(u, u, 0x12)));
        const __m128 nx = _mm_shuffle_ps(n, n, 0), ny = _mm_shuffle_ps(n, n, 0x55), nz = _mm_shuffle_ps(n, n, 0xAA);
        const __m128 ax = _mm_shuffle_ps(a, a, 0), ay = _mm_shuffle_ps(a, a, 0x55), az = _mm_shuffle_ps(a, a, 0xAA);
        __m128i sum = _mm_setzero_si128();
        for (DWORD q = 0; q < quads * 4; q += 4) {
            const __m128 x = _mm_sub_ps(_mm_load_ps(px + q), ax), y = _mm_sub_ps(_mm_load_ps(py + q), ay), z = _mm_sub_ps(_mm_load_ps(pz + q), az);
            const __m128 r = CsoInvLen(CsoLen2(x, y, z));
            const __m128 d = _mm_add_ps(_mm_add_ps(_mm_mul_ps(_mm_mul_ps(r, z), nz), _mm_mul_ps(_mm_mul_ps(r, y), ny)), _mm_mul_ps(_mm_mul_ps(r, x), nx));
            sum = _mm_sub_epi32(sum, _mm_castps_si128(_mm_cmpgt_ps(d, eps)));
        }
        DWORD s[4];
        _mm_storeu_si128((__m128i*)s, sum);
        at[cnt[t] = s[0] + s[1] + s[2] + s[3]]++;
    }
    for (DWORD c = nVert + 1, pos = 0; c--;) { const DWORD k = at[c]; at[c] = pos; pos += k; }  // where each count starts, highest first
    for (DWORD t = 0; t < nTri; t++) memcpy(out + at[cnt[t]]++ * 3, idx + t * 3, 6);
    memcpy(idx, out, nTri * 6);
    HeapFree(GetProcessHeap(), 0, mem);
    return true;
}

static void CsoSort(WORD* idx, const u8* verts, DWORD nIdx, DWORD nVert, DWORD stride, DWORD off) {
    WORD* ea = NULL;
    if (g_csoFast && g_csoChecked < g_csoCheck && (ea = (WORD*)HeapAlloc(GetProcessHeap(), 0, nIdx * 2)) != NULL) memcpy(ea, idx, nIdx * 2);
    if (!g_csoFast || !CsoSortFast(idx, verts, nIdx, nVert, stride, off)) g_csoOrig(idx, verts, nIdx, nVert, stride, off);
    if (!ea) return;
    g_csoOrig(ea, verts, nIdx, nVert, stride, off);
    const bool same = memcmp(ea, idx, nIdx * 2) == 0;
    g_csoWrong += !same;
    Log("cas sort memo: check %ld of %d: %lu triangles x %lu vertices, %s", ++g_csoChecked, g_csoCheck, nIdx / 3, nVert, same ? "the same order as the game's sort" : "ANOTHER order than the game's sort");
    HeapFree(GetProcessHeap(), 0, ea);
}

static void __cdecl CasSortHook(WORD* idx, const u8* verts, DWORD nIdx, DWORD nVert, DWORD stride, DWORD off) {
    if ((u64)nIdx * nVert < kCsoSmall) {
        g_csoSmall++;
        CsoSort(idx, verts, nIdx, nVert, stride, off);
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
    CsoSort(idx, verts, nIdx, nVert, stride, off);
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
    g_csoFast = GetPrivateProfileIntW(L"CasSortMemo", L"FastSort", 1, ini) != 0;
    g_csoCheck = Clamp(GetPrivateProfileIntW(L"CasSortMemo", L"SortCheck", 0, ini), 0, 1000);
    g_csoOrig = (CasSortFn)(uintptr_t)CSO_SORT;
    if (!CSO_SITE || !PatchCalls("cas sort memo", &site, 1)) g_csoOrig = NULL;
}
