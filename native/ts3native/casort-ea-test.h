// steerro-test: CsoSortFast (casortmemo.cpp) against the game's own sort 0x5D1960 on the mapped image: same order, bit for bit.
// Meshes: random, sheets (many vertices in one plane, the equal-count case), and broken ones (same vertex twice, w = 0).
static void* __cdecl CsoEaNew(DWORD n, DWORD, DWORD, DWORD, DWORD, DWORD) { return HeapAlloc(GetProcessHeap(), 0, n); }
static void __cdecl CsoEaFree(void* p) { HeapFree(GetProcessHeap(), 0, p); }
static void TestCasSortEa() {
    enum { V = 1500, T = 2400, S = 20 };
    static u8 verts[V * S];
    static WORD mesh[T * 3], a[T * 3], b[T * 3];
    RkSite heap[] = {{0x004E3F90, (const void*)CsoEaNew}, {0x004E3F70, (const void*)CsoEaFree}};
    for (RkSite& s : heap) { memcpy(s.saved, (void*)(uintptr_t)s.at, 5); Jmp(s.at, s.to); }
    LARGE_INTEGER t0;
    LONGLONG eaUs = 0, ourUs = 0;
    int moved = 0;
    const DWORD seed = g_seed;  // the sections after this one count on it
    for (int c = 0; c < 60; c++) {
        const DWORD nv = c < 4 ? V : 1 + Rnd(c < 30 ? V : 40), nt = c < 4 ? T : Rnd(c < 30 ? T / 4 : 60), off = c % 3 * 4;
        for (DWORD i = 0; i < nv; i++) {
            short* v = (short*)(verts + i * S + off);
            for (int k = 0; k < 3; k++) v[k] = (short)(Rnd(20001) - 10000);
            if (c % 4 == 1) v[1] = 500;                             // all in one plane
            if (c % 4 == 2) v[0] = (short)(v[0] / 1000 * 1000);     // on a few planes
            v[3] = c % 4 == 3 && Rnd(50) == 0 ? 0 : 8192;
        }
        for (DWORD i = 0; i < nt * 3; i++) mesh[i] = (WORD)(Rnd(nv));
        if (c % 4 == 3) for (DWORD i = 0; i + 30 < nt * 3; i += 30) mesh[i + 1] = mesh[i];
        const DWORD n = nt * 3;
        memcpy(a, mesh, sizeof(a)), memcpy(b, mesh, sizeof(b));
        QueryPerformanceCounter(&t0);
        ((CasSortFn)(uintptr_t)0x005D1960)(a, verts, n, nv, S, off);
        eaUs += (LONGLONG)UsSince(t0);
        QueryPerformanceCounter(&t0);
        assert(CsoSortFast(b, verts, n, nv, S, off));
        ourUs += (LONGLONG)UsSince(t0);
        if (memcmp(a, b, sizeof(a)) != 0) { printf("cas sort FAIL: case %d, %lu triangles, %lu vertices\n", c, nt, nv); assert(false); }
        moved += memcmp(a, mesh, sizeof(a)) != 0;
    }
    for (RkSite& s : heap) memcpy((void*)(uintptr_t)s.at, s.saved, 5);
    g_seed = seed;
    assert(moved > 25);  // the flat ones (every fourth) stay as they are
    printf("cas sort: 60 meshes in the game's own order (%d reordered), game %lld us, ours %lld us\n", moved, eaUs, ourUs);
}
