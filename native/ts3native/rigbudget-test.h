// Selftest of [RigBudget] (rigbudget.cpp): the walk over a stand-in hash set.
struct LrgtNode { u8* rig; LrgtNode* next; };
static u8 g_lrgtRig[64][0x228];
static int g_lrgtDone[64], g_lrgtSleep;
static DWORD __fastcall LrgtErase(u8* set, void*, u8** rig) {
    LrgtNode** b = &(*(LrgtNode***)(set + 4))[(DWORD)(uintptr_t)*rig % *(DWORD*)(set + 8)];
    for (; *b; b = &(*b)->next)
        if ((*b)->rig == *rig) { LrgtNode* d = *b; *b = d->next; delete d; --*(LONG*)(set + 0xC); return 1; }
    return 0;
}
static void __fastcall LrgtUpdate(u8* rig) {
    g_lrgtDone[(rig - g_lrgtRig[0]) / sizeof(g_lrgtRig[0])]++;
    rig[0x224] &= 0xF7;
    if (g_lrgtSleep) Sleep(g_lrgtSleep);
}
static void TestRigBudget() {
    static u8 grid[0x40];
    static LrgtNode* buckets[17];
    const auto mark = [](int i) {
        g_lrgtRig[i][0x224] |= 8;
        LrgtNode** b = &buckets[(DWORD)(uintptr_t)g_lrgtRig[i] % 17];
        *b = new LrgtNode{g_lrgtRig[i], *b};
        ++*(LONG*)(grid + 0x1C);
    };
    *(LrgtNode***)(grid + 0x14) = buckets, *(DWORD*)(grid + 0x18) = 17;
    g_lrgErase = LrgtErase, g_lrgUpdate = LrgtUpdate;
    LARGE_INTEGER t0;
    for (int i = 0; i < 64; i++) mark(i);
    g_lrgtRig[5][0x224] = 0;  // already worked out when drawn
    QueryPerformanceCounter(&t0);
    assert(LrgWalk(grid, 1000000000, t0) == 63 && *(LONG*)(grid + 0x1C) == 0 && g_lrgSum.drawn == 1);
    for (int i = 0; i < 64; i++) assert(g_lrgtDone[i] == (i != 5));
    for (int i = 0; i < 64; i++) mark(i);
    g_lrgtSleep = 1;
    int calls = 0, total = 0;
    while (*(LONG*)(grid + 0x1C)) {
        QueryPerformanceCounter(&t0);
        const LONG d = LrgWalk(grid, 1, t0);  // past the budget at the first check: 4 rigs a frame
        assert(d == 4);
        total += d, calls++;
    }
    assert(calls == 16 && total == 64);
    for (int i = 0; i < 64; i++) assert(g_lrgtDone[i] == 1 + (i != 5));  // each once more, none forgotten
    g_lrgErase = NULL, g_lrgUpdate = NULL, g_lrgtSleep = 0, g_lrgAt = 0;
    memset(&g_lrgSum, 0, sizeof(g_lrgSum));
    printf("rig budget: 64 rigs in 16 frames of 4, each once\n");
}
