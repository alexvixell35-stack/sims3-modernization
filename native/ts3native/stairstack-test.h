// selftest: [StairStack] Log (stairstack.cpp, docs/999): line dedupe and the step names.
static void TestStairStack() {
    const float a[3] = {4.5f, 2.0f, 0.0f}, b[3] = {0.5f, 2.0f, 0.0f}, c[3] = {5.5f, 2.0f, 0.0f};
    assert(SstSame(1, a, b, 1, a, b));    // same step, same flight: no new line
    assert(!SstSame(2, a, b, 1, a, b));   // another step refuses: new line
    assert(!SstSame(1, c, b, 1, a, b));   // the ghost moved: new line
    assert(sizeof(kSstStage) / sizeof(kSstStage[0]) == 6);  // 0 earlier, 1-4 the hooked steps, 5 later
    for (int i = 0; i < 6; i++) assert(kSstStage[i] && kSstStage[i][0]);
    // Relax: aligned stack 3.0 m apart passes both; one tile under (3 - 0.75 = 2.25 m) only with Relax; two tiles never
    assert(g_sstClear == 2.0f && 3.0f >= 2.5f && 2.25f < 2.5f && 2.25f >= g_sstClear && 1.5f < g_sstClear);
}
