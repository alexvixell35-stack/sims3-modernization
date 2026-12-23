// steerro-test: [GcUnlink] (gcunlink.cpp) against the game's own sweep 0xE50380 on the mapped image: the same free lists in the same order, the
// same blocks given back, the same block headers. Then with time slices and slots used in between: no block in use goes, no slot of a gone one stays.
enum { GUT_N = 3000, GUT_HEAD = 0x120 };
static u8* g_gutHeap;
static u8 g_gutHead[GUT_N][GUT_HEAD];
static u8* g_gutBottom[4][1024];
static void* g_gutFree[2][0x201];
static u8* g_gutReclaim[2][0x201];
static u8* g_gutGone[GUT_N];
static LONG g_gutGoneN;
static LONG g_gutSlice;
static void __cdecl GutFree(u8* b) { g_gutGone[g_gutGoneN++] = b; }
static int __cdecl GutStop() { return --g_gutSlice < 0; }
static u8* GutHead(int i) { return g_gutHead[i]; }

static void GutBuild(DWORD seed, int kindOfCase) {
    static const DWORD kWords[4] = {2, 6, 18, 56};
    g_seed = seed;
    memset(g_gutHead, 0, sizeof(g_gutHead)), memset(g_gutFree, 0, sizeof(g_gutFree)), memset(g_gutReclaim, 0, sizeof(g_gutReclaim));
    memset(g_gutHeap, 0xEE, GUT_N * 0x1000);
    *(DWORD*)(uintptr_t)GUL_NUMBER = 7;
    DWORD* const kinds = (DWORD*)(uintptr_t)GUL_KINDS;
    *(DWORD*)(uintptr_t)(GUL_KINDS - 4) = 2;
    for (int k = 0; k < 2; k++) kinds[k * 5] = (DWORD)(uintptr_t)g_gutFree[k], kinds[k * 5 + 1] = (DWORD)(uintptr_t)g_gutReclaim[k], kinds[k * 5 + 4] = k;
    static DWORD order[GUT_N * 512];
    DWORD n = 0;
    for (int i = 0; i < GUT_N; i++) {
        u8* const h = GutHead(i);
        const DWORD words = kWords[Rnd(kindOfCase == 1 ? 2 : 4)], a = (DWORD)(uintptr_t)g_gutHeap + i * 0x1000;
        *(DWORD*)h = words, h[0x14] = (u8)Rnd(2), *(DWORD*)(h + 0x18) = Rnd(20) ? 6 : 7;
        g_gutBottom[(a >> 22) - ((DWORD)(uintptr_t)g_gutHeap >> 22)][a >> 12 & 0x3FF] = h;
        const DWORD how = Rnd(kindOfCase == 1 ? 3 : 6);  // 0..1 empty with free slots, 2 all free, 3 full, else mixed
        for (DWORD w = 0; w + words <= 0x400; w += words) {
            const bool isFree = how == 2 || (how < 2 && Rnd(3) == 0) || (how > 3 && Rnd(4) == 0), live = !isFree && (how == 3 || (how > 3 && Rnd(2)));
            if (isFree) ((DWORD*)(h + 0x9C))[w >> 5] |= 1u << (w & 31), order[n++] = a + w * 4;
            if (live || (isFree && Rnd(8) == 0)) ((DWORD*)(h + 0x1C))[w >> 5] |= 1u << (w & 31);  // a free slot can carry an old mark
        }
        u8** const r = &g_gutReclaim[h[0x14]][words];
        *(u8**)(h + 4) = *r, *r = (u8*)(uintptr_t)a;
    }
    for (DWORD i = n; i > 1; i--) { const DWORD k = (g_seed = g_seed * 1664525 + 1013904223, (DWORD)((u64)(g_seed ^ g_seed >> 15) * i >> 32)), t = order[i - 1]; order[i - 1] = order[k], order[k] = t; }
    for (DWORD i = 0; i < n; i++) {
        const u8* const h = GulHeader((u8*)(uintptr_t)(order[i] & ~0xFFFu));
        void** const f = &g_gutFree[h[0x14]][*(DWORD*)h];
        *(void**)(uintptr_t)order[i] = *f, *f = (void*)(uintptr_t)order[i];
    }
    g_gutGoneN = 0;
}
static DWORD GutHash(bool* clean) {  // every list in its order, every header
    DWORD h = 2166136261u;
    for (int i = 0; i < g_gutGoneN; i++) g_gulPages[(DWORD)(uintptr_t)g_gutGone[i] >> 17] |= 1u << ((DWORD)(uintptr_t)g_gutGone[i] >> 12 & 31);
    *clean = true;
    for (int k = 0; k < 2; k++)
        for (int w = 0; w <= 0x200; w++)
            for (void** p = (void**)g_gutFree[k][w]; p; p = (void**)*p) h = (h ^ (DWORD)(uintptr_t)p) * 16777619u, *clean = *clean && !GulPage(p);
    for (const DWORD* p = (const DWORD*)g_gutHead; p < (const DWORD*)(g_gutHead + GUT_N); p++) h = (h ^ *p) * 16777619u;
    memset(g_gulPages, 0, sizeof(g_gulPages));
    return h;
}
static int GutCompare(const void* a, const void* b) { return *(u8* const*)a < *(u8* const*)b ? -1 : *(u8* const*)a > *(u8* const*)b; }
static void TestGcUnlinkEa() {
    const DWORD seed = g_seed;
    GcUnlinkCounters& c = ts3native_gcunlink;
    g_gutHeap = (u8*)VirtualAlloc(NULL, GUT_N * 0x1000, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    assert(g_gutHeap);
    for (int i = 0; i < 4; i++) ((u8***)(uintptr_t)GUL_TOP)[((DWORD)(uintptr_t)g_gutHeap >> 22) + i] = g_gutBottom[i];
    g_gulFree = GutFree;
    const CallSite s[] = {{GUL_WALK_SITE, GUL_WALK, (void*)GulWalk}, {GUL_FREE_SITE, GUL_FREE, (void*)GulFree}};
    assert(PatchCalls("gc unlink test", s, 2));
    static u8* gone[GUT_N];
    LARGE_INTEGER t0;
    LONGLONG game = 0, ours = 0;
    LONG goneAll = 0, stayed = 0;
    bool clean;
    for (int k = 0; k < 24; k++) {
        c.batchAfter = k % 3 == 0 ? 0 : 4096;
        c.mode = 0;
        GutBuild(1000 + k, k % 2);
        QueryPerformanceCounter(&t0);
        assert(GulSweep(NULL, 0) == 1);
        game += UsSince(t0);
        const LONG n = g_gutGoneN;
        qsort(g_gutGone, n, 4, GutCompare), memcpy(gone, g_gutGone, n * 4);
        const DWORD h = GutHash(&clean);
        assert(clean && n > 100);
        c.mode = 1;
        GutBuild(1000 + k, k % 2);
        QueryPerformanceCounter(&t0);
        assert(GulSweep(NULL, 0) == 1);
        ours += UsSince(t0);
        qsort(g_gutGone, g_gutGoneN, 4, GutCompare);
        assert(g_gutGoneN == n && !memcmp(gone, g_gutGone, n * 4));
        assert(GutHash(&clean) == h && clean);
        assert(!c.lost && !g_gul.n);
        goneAll += n;
        // slices of a few blocks; the game takes slots in between (0xE4C1E0 clears the free bit and stamps the block)
        GutBuild(1000 + k, k % 2);
        c.batchAfter = 0;
        static u8 used[GUT_N];
        memset(used, 0, sizeof(used));
        for (int done = 0; !done;) {
            g_gutSlice = 1 + Rnd(60);
            done = GulSweep((void*)GutStop, 0);
            for (int i = Rnd(6); i && !done; i--) {
                const int kd = Rnd(2), w = "\x02\x06\x12\x38"[Rnd(4)];
                void** const p = (void**)g_gutFree[kd][w];
                if (!p) continue;
                g_gutFree[kd][w] = *p;
                ((void(__cdecl*)(void*))(uintptr_t)0x00E4C1E0)(p);
                used[((u8*)p - g_gutHeap) >> 12] = 1;
            }
        }
        GutHash(&clean);
        assert(clean && !g_gul.n && !c.lost);
        for (int i = 0; i < g_gutGoneN; i++) assert(!used[(g_gutGone[i] - g_gutHeap) >> 12]);
        qsort(g_gutGone, g_gutGoneN, 4, GutCompare);
        for (int i = 1; i < g_gutGoneN; i++) assert(g_gutGone[i] != g_gutGone[i - 1]);  // none twice
        for (int kd = 0; kd < 2; kd++) for (int w = 0; w <= 0x200; w++) assert(!g_gutReclaim[kd][w]);
        stayed += c.stayed, c.stayed = 0;
    }
    assert(stayed > 0 && c.batches > 24);
    for (const CallSite& x : s) { const LONG rel = (LONG)(x.target - (x.site + 5)); memcpy((void*)(uintptr_t)(x.site + 1), &rel, 4); }
    VirtualFree(g_gutHeap, 0, MEM_RELEASE);
    c = {}, g_gulFree = NULL, memset(&g_gul, 0, sizeof(g_gul));
    g_seed = seed;
    printf("gc unlink: 24 sweeps as the game's (%ld blocks given back), game %lld us, ours %lld us; sliced sweeps clean, %ld blocks taken into use while they waited\n", goneAll, game, ours, stayed);
}
