// Selftest of [CasSortMemo] (casortmemo.cpp): the table in front of a counting stand-in for the sort.
static int g_csoTestCalls;
static void __cdecl CsoTestSort(WORD* idx, const u8*, DWORD nIdx, DWORD, DWORD, DWORD) {  // swaps the first and the last triangle
    g_csoTestCalls++;
    for (int i = 0; i < 3; i++) { const WORD t = idx[i]; idx[i] = idx[nIdx - 3 + i]; idx[nIdx - 3 + i] = t; }
}
static void TestCasSortMemo() {
    enum { V = 1000, I = 3000, S = 12 };
    static u8 verts[V * S];
    static WORD mesh[I], a[I], b[I];
    const auto fill = [](WORD* p, int seed) { for (int i = 0; i < I; i++) p[i] = (WORD)((i * 7 + seed) % V); };
    for (int i = 0; i < V * S; i++) verts[i] = (u8)(i * 31);
    g_csoOrig = CsoTestSort;
    g_csoMaxBytes = I * 2 * 3;  // three entries
    fill(mesh, 0);
    memcpy(a, mesh, sizeof(a));
    CasSortHook(a, verts, I, V, S, 4);
    assert(g_csoTestCalls == 1 && g_csoMiss == 1 && memcmp(a, mesh, sizeof(a)) != 0);
    memcpy(b, mesh, sizeof(b));
    CasSortHook(b, verts, I, V, S, 4);
    assert(g_csoTestCalls == 1 && g_csoSame == 1 && memcmp(a, b, sizeof(a)) == 0);  // the same result without the sort
    verts[4] ^= 0x55;  // another body shape
    memcpy(b, mesh, sizeof(b));
    CasSortHook(b, verts, I, V, S, 4);
    assert(g_csoTestCalls == 1 && g_csoShape == 1 && memcmp(a, b, sizeof(a)) == 0);
    fill(b, 1);  // another mesh
    CasSortHook(b, verts, I, V, S, 4);
    assert(g_csoTestCalls == 2);
    for (int s = 2; s < 4; s++) { fill(b, s); CasSortHook(b, verts, I, V, S, 4); }
    assert(g_csoTestCalls == 4 && g_csoOut == 1 && g_csoBytes == g_csoMaxBytes);  // the oldest entry (mesh 0) went
    memcpy(b, mesh, sizeof(b));
    CasSortHook(b, verts, I, V, S, 4);
    assert(g_csoTestCalls == 5);
    CasSortHook(b, verts, 300, V, S, 4);
    assert(g_csoTestCalls == 6 && g_csoSmall == 1);
    for (CsoEntry& e : g_cso) if (e.order) CsoDrop(e);
    assert(g_csoBytes == 0);
    g_csoOrig = NULL;
    g_csoMiss = g_csoSame = g_csoShape = g_csoOut = g_csoSmall = 0, g_csoUs = g_csoSavedUs = 0;
    printf("cas sort memo: same mesh answered, other mesh sorted, oldest entry dropped\n");
}
