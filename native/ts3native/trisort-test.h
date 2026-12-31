// trisort.cpp: decode, kernel, memo and the hook against a plain copy of the game's function (scalar, the game's order of operations).
struct TstTri { WORD i[3]; DWORD front; };
static LONG g_tstRuns;

static float TstOne(float v) {  // rsqrtss + two steps
    const float r = _mm_cvtss_f32(_mm_rsqrt_ss(_mm_set_ss(v)));
    const float s = (1.0f - r * r * v) * (0.5f * r) + r;
    return (1.0f - s * s * v) * (0.5f * s) + s;
}
static void TstGet(const u8* verts, DWORD i, DWORD stride, DWORD off, float* o) {
    const short* const p = TsPos(verts, i, stride, off);
    for (int k = 0; k < 3; k++) o[k] = (float)p[k] / (float)p[3];
}
static void __cdecl TstSort(WORD* idx, const u8* verts, DWORD idxCount, DWORD n, DWORD stride, DWORD off) {
    ++g_tstRuns;
    static TstTri t[512];
    const DWORD tris = idxCount / 3;
    for (DWORD k = 0; k < tris; k++) {
        float v[3][3], a[3], b[3];
        for (int c = 0; c < 3; c++) TstGet(verts, t[k].i[c] = idx[k * 3 + c], stride, off, v[c]);
        for (int c = 0; c < 3; c++) a[c] = v[1][c] - v[0][c], b[c] = v[2][c] - v[0][c];
        const float la = TstOne(a[2] * a[2] + a[1] * a[1] + a[0] * a[0]), lb = TstOne(b[2] * b[2] + b[1] * b[1] + b[0] * b[0]);
        for (int c = 0; c < 3; c++) a[c] *= la, b[c] *= lb;
        const float nrm[3] = {a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]};
        DWORD front = 0;
        for (DWORD i = 0; i < n; i++) {
            float d[3];
            TstGet(verts, i, stride, off, d);
            for (int c = 0; c < 3; c++) d[c] -= v[0][c];
            const float l = TstOne(d[2] * d[2] + d[1] * d[1] + d[0] * d[0]);
            if (l * d[2] * nrm[2] + l * d[1] * nrm[1] + l * d[0] * nrm[0] > g_tsEps) ++front;
        }
        if (g_tsTid > 0) {
            const DWORD mine = TsCount(nrm, v[0]);
            assert(mine == front);
            if (g_tsMode == 2) { g_tsMine = mine; TsCompare(front); }
        }
        t[k].front = front;
    }
    for (DWORD k = 1; k < tris; k++)  // stable
        for (DWORD j = k; j && t[j].front < t[j - 1].front; j--) { const TstTri x = t[j]; t[j] = t[j - 1]; t[j - 1] = x; }
    for (DWORD k = 0; k < tris; k++) memcpy(idx + k * 3, t[k].i, 6);
}

static void TestTriSort() {
    static u8 verts[1024 * 20 + 16];
    static WORD idx[1536], a[1536], b[1536];
    DWORD seed = 12345;
    const TsFn keep = g_tsOrig;
    g_tsOrig = TstSort;
    g_tsEps = 0.01f, g_tsOne = 1.0f, g_tsHalf = 0.5f;
    g_tsTick = GetTickCount();
    for (int round = 0; round < 60; round++) {
        const DWORD n = round < 9 ? (DWORD)round : 50 + round * 7, tris = 20 + (DWORD)round * 5, stride = 20, off = round & 1 ? 4 : 0;
        for (DWORD i = 0; i < sizeof(verts); i++) seed = seed * 1103515245 + 12345, verts[i] = (u8)(seed >> 16);
        for (DWORD i = 0; i < n; i++) {
            short* const p = (short*)(verts + i * stride + off);
            p[3] = i % 13 == 5 ? 0 : 32767;                         // w = 0: infinities and NaN
            if (i % 11 == 3) memcpy(p, verts + off, 8);             // the same place as vertex 0
        }
        for (DWORD i = 0; i < tris * 3 + 2; i++) seed = seed * 1103515245 + 12345, idx[i] = (WORD)(n ? (seed >> 16) % n : 0);
        for (int mode = 1; mode <= 3; mode++) {
            memcpy(a, idx, sizeof(a)), memcpy(b, idx, sizeof(b));
            g_tsMode = mode, g_tsMemoOn = 0;
            TstSort(a, verts, tris * 3 + 2, n, stride, off);
            TsHook(b, verts, tris * 3 + 2, n, stride | 0xAB0000, off | 0xCD00);  // the upper bits are the caller's rubbish
            assert(memcmp(a, b, sizeof(a)) == 0 && g_tsTid == 0);
        }
    }
    assert(g_tsWrong == 0 && g_tsKernel > 0 && g_tsGame > 0);

    // memo: second time without the game; one changed position, index or count is a new sort
    const DWORD n = 1000, tris = 400;
    for (DWORD i = 0; i < n; i++) ((short*)(verts + i * 20))[3] = 32767;
    for (DWORD i = 0; i < tris * 3; i++) seed = seed * 1103515245 + 12345, idx[i] = (WORD)((seed >> 16) % n);
    g_tsMode = 1, g_tsMemoOn = 1;
    memcpy(a, idx, sizeof(a)), memcpy(b, idx, sizeof(b));
    TsHook(a, verts, tris * 3, n, 20, 0);
    LONG runs = g_tstRuns;
    TsHook(b, verts, tris * 3, n, 20, 0);
    assert(g_tstRuns == runs && g_tsMemoHits == 1 && memcmp(a, b, sizeof(a)) == 0);
    verts[999 * 20 + 9] ^= 1;  // outside the position: still the same
    memcpy(b, idx, sizeof(b));
    TsHook(b, verts, tris * 3, n, 20, 0);
    assert(g_tstRuns == runs && memcmp(a, b, sizeof(a)) == 0);
    verts[999 * 20 + 4] ^= 1;  // z of the last vertex
    memcpy(b, idx, sizeof(b));
    TsHook(b, verts, tris * 3, n, 20, 0);
    assert(g_tstRuns == ++runs);
    memcpy(b, idx, sizeof(b));
    TsHook(b, verts, tris * 3, n - 1, 20, 0);
    assert(g_tstRuns == ++runs);
    memcpy(b, idx, sizeof(b));
    b[1199] ^= 1;
    TsHook(b, verts, tris * 3, n, 20, 0);
    assert(g_tstRuns == ++runs);
    g_tsMode = 2;  // shadow runs the game on a hit too, and compares
    memcpy(b, idx, sizeof(b));
    TsHook(b, verts, tris * 3, n, 20, 0);
    assert(g_tstRuns == ++runs && g_tsMemoWrong == 0);
    for (int m = 0; m < kTsMemos; m++) {  // a spoiled entry is seen
        if (g_tsMemo[m].tris) g_tsMemo[m].mem[g_tsMemo[m].tris * 6] ^= 1;
    }
    memcpy(b, idx, sizeof(b));
    TsHook(b, verts, tris * 3, n, 20, 0);
    assert(g_tsMemoWrong == 1);

    // busy (another thread inside) and too many vertices: the game's function, nothing kept
    g_tsTid = 77;
    runs = g_tstRuns;
    const LONG calls = g_tsCalls;
    memcpy(b, idx, sizeof(b));
    { const LONG t = g_tsTid; g_tsTid = -1; TsHook(b, verts, 3, 100, 20, 0); assert(g_tsTid == -1); g_tsTid = t; }
    assert(g_tstRuns == runs + 1 && g_tsCalls == calls);
    g_tsTid = 0;
    for (int m = 0; m < kTsMemos; m++) {
        if (g_tsMemo[m].mem) VirtualFree(g_tsMemo[m].mem, 0, MEM_RELEASE);
        memset(&g_tsMemo[m], 0, sizeof(TsMemo));
    }
    g_tsOrig = keep, g_tsMode = 0;
    g_tsCalls = g_tsKernel = g_tsGame = g_tsWrong = g_tsMemoWrong = g_tsMemoHits = g_tsMemoStored = g_tsWrongLogged = 0;
    printf("trisort ok\n");
}
