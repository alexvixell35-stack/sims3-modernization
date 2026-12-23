// [SimRange] (simrange.cpp) on the game's own tree: shapes come and go through Realm_AddShape 0x6823E0 / Realm_RemoveShape 0x682080 with our
// call patches in, move through LooseQuadTree_Reinsert 0x6819B0, lose and get their enabled bit. Every question must give the shapes that
// the game's walk 0x681E00 gives, whatever the order.
static float __fastcall SnrtHeight(const u8* s) { return *(const float*)(s + 0x58); }
static void __fastcall SnrtDelete(u8*, void*, DWORD) {}
static DWORD g_snrtSeed = 5;
static DWORD SnrtRnd(DWORD n) { return (g_snrtSeed = g_snrtSeed * 214013 + 2531011) >> 8 & 0xFFFFFF ? (g_snrtSeed >> 8) % n : 0; }
static float SnrtF(float lo, float hi) { return lo + (hi - lo) * (float)SnrtRnd(65536) / 65536.0f; }
static int SnrtCmp(const void* a, const void* b) { return *(const DWORD*)a < *(const DWORD*)b ? -1 : *(const DWORD*)a > *(const DWORD*)b; }
static void TestSimRange() {
    static const int N = 6000, NODES = 60000;
    typedef void(__fastcall* ShapeFn)(void* self, void*, u8* shape);
    typedef void(__fastcall* AddFn)(DWORD* realm, void*, u8* shape, DWORD group);
    typedef void(__fastcall* SizeFn)(void* tree, void*, float size);
    static __declspec(align(16)) u8 tree[0x60], shape[N][0x60];
    static DWORD nodes[NODES][10], links[N * 2][4], all[N * 40], grp[N * 40], group[0x10], vt[8], a[N], b[N];
    static bool in[N];
    if (!SnrPatch()) { printf("sim range: patch FAILED\n"); ExitProcess(1); }
    for (int i = 0; i < NODES; i++) nodes[i][0] = i + 1 < NODES ? (DWORD)(uintptr_t)nodes[i + 1] : 0;
    for (int i = 0; i < N * 2; i++) links[i][0] = i + 1 < N * 2 ? (DWORD)(uintptr_t)links[i + 1] : 0;
    *(DWORD*)(uintptr_t)0x1158808 = (DWORD)(uintptr_t)nodes, *(DWORD*)(uintptr_t)0x11587F8 = (DWORD)(uintptr_t)links;
    ((void(__fastcall*)(void*))(uintptr_t)0x681770)(tree);
    ((SizeFn)(uintptr_t)0x681A70)(tree, NULL, 4096.0f);
    for (int i = 0; i < 8; i++) vt[i] = (DWORD)(uintptr_t)SnrtDelete;
    vt[5] = (DWORD)(uintptr_t)SnrtHeight;
    group[5] = group[6] = (DWORD)(uintptr_t)(group + 5), group[7] = group[8] = (DWORD)(uintptr_t)grp, group[9] = (DWORD)(uintptr_t)(grp + N * 40);
    DWORD realm[6] = {(DWORD)(uintptr_t)group, (DWORD)(uintptr_t)tree, (DWORD)(uintptr_t)all, (DWORD)(uintptr_t)all, (DWORD)(uintptr_t)(all + N * 40), 0};
    SimRangeCounters& c = ts3native_simrange;
    DWORD tid = GetCurrentThreadId();
    g_snrSimTid = &tid;
    c.mode = 1;
    static const DWORD kMask[] = {0x90040, 0x90040, 0x90020, 0x90010, 0x90010, 0x90004, 0x90100, 0xF0040};
    long asked = 0, hits = 0, moves = 0, over = 0;
    for (int step = 0; step < 60000; step++) {
        const int i = (int)SnrtRnd(N);
        u8* const s = shape[i];
        const DWORD what = SnrtRnd(10);
        if (!in[i]) {
            memset(s, 0, 0x60);
            *(DWORD*)s = (DWORD)(uintptr_t)vt, *(DWORD*)(s + 0x4C) = 1, *(DWORD*)(s + 0x34) = kMask[SnrtRnd(8)] & ~(what == 0 ? 0x10000u : 0);
            float* p = (float*)(s + 0x10);
            p[0] = SnrtF(1900, 2100), p[1] = SnrtF(0, 12), p[2] = SnrtF(1900, 2100), *(float*)(s + 0x58) = SnrtF(-1, 3);
            if (what == 1) p[0] = -50, over++;  // outside the world: the tree does not take it
            *(float*)(s + 0x30) = what == 2 ? 90000.0f : SnrtF(0.01f, 9);
            ((AddFn)(uintptr_t)0x6823E0)(realm, NULL, s, 0);
            in[i] = true;
        } else if (what < 2) {
            ((ShapeFn)(uintptr_t)0x682080)(realm, NULL, s);
            in[i] = false;
        } else if (what < 6) {
            float* p = (float*)(s + 0x10);
            p[0] = what == 2 ? 5000.0f : p[0] + SnrtF(-3, 3), p[2] = SnrtF(1900, 2100);
            ((ShapeFn)(uintptr_t)0x6819B0)(tree, NULL, s);
            moves++;
        } else if (what == 6) *(DWORD*)(s + 0x34) ^= 0x10000;
        __declspec(align(16)) float at[4] = {SnrtF(1890, 2110), SnrtF(0, 12), SnrtF(1890, 2110), 0};
        if (step % 7 == 0) memcpy(at, s + 0x10, 12);
        const float r = step % 5 ? SnrtF(0, 12) : SnrtF(0, 120);
        const DWORD mask = step % 3 ? 0x10040 : step & 1 ? 0x10060 : 0x10020;
        TiVec va = {a, a, a + N}, vb = {b, b, b + N};
        const DWORD ra = g_snrQuery(tree, NULL, at, r, mask, 0, &va) & 0xFF, was = (DWORD)c.tree[1];
        const DWORD rb = SnrQueryHook(tree, NULL, at, r, mask, 0, &vb) & 0xFF;
        const int n = (int)(va.end - a), m = (int)(vb.end - b);
        qsort(a, n, 4, SnrtCmp), qsort(b, m, 4, SnrtCmp);
        if (n != m || ra != rb || memcmp(a, b, n * 4) || (DWORD)c.tree[1] == was) {
            printf("sim range: step %d FAILED: %d against %d shapes, answer %lu against %lu\n", step, m, n, rb, ra);
            ExitProcess(1);
        }
        asked++, hits += n;
        // every other type and the grown radius stay the tree's
        if (step % 50 == 0) {
            const LONG list = c.tree[1];
            vb.end = b, SnrQueryHook(tree, NULL, at, r, 0x10070, 0, &vb), vb.end = b, SnrQueryHook(tree, NULL, at, r, 0x10040, 1, &vb);
            c.mode = 0, vb.end = b, SnrQueryHook(tree, NULL, at, r, 0x10040, 0, &vb), c.mode = 1;
            if (c.tree[1] != list) { printf("sim range: a question for others went to the list\n"); ExitProcess(1); }
        }
    }
    int live = 0;
    for (int i = 0; i < N; i++) live += in[i] && (*(DWORD*)(shape[i] + 0x34) & SNR_TYPES);
    if (live != g_snrN || c.broken) { printf("sim range: %d in the list, %d in the world\n", g_snrN, live); ExitProcess(1); }
    LARGE_INTEGER f, t0, t1, t2;
    QueryPerformanceFrequency(&f), QueryPerformanceCounter(&t0);
    __declspec(align(16)) float mid[4] = {2000, 0, 2000, 0};
    for (int i = 0; i < 20000; i++) { TiVec v = {a, a, a + N}; g_snrQuery(tree, NULL, mid, 10, 0x10040, 0, &v); }
    QueryPerformanceCounter(&t1);
    for (int i = 0; i < 20000; i++) { TiVec v = {a, a, a + N}; SnrQueryHook(tree, NULL, mid, 10, 0x10040, 0, &v); }
    QueryPerformanceCounter(&t2);
    printf("sim range: %ld questions, %ld shapes found, %ld moves, %ld outside, %d in the list: the same answers; a question %.2f us by the tree, %.2f by the list\n",
           asked, hits, moves, over, g_snrN, (t1.QuadPart - t0.QuadPart) * 1e6 / f.QuadPart / 20000, (t2.QuadPart - t1.QuadPart) * 1e6 / f.QuadPart / 20000);
}
