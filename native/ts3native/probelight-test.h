// Selftest of [ProbeLight] (probelight.cpp): held only while the sky stands at a probe's hour; steps as in 0x6ADE40.
static LONG g_prltSet;
static void __fastcall PrltSet(u8*, void*, float) { g_prltSet++; }
static void TestProbeLight() {
    static u8 mgr[0x100], sky[0x680];
    ProbeLightCounters& c = ts3native_probelight;
    g_prlSet = PrltSet, g_prlLogAt = GetTickCount(), c.mode = 1;
    float& level = *(float*)(mgr + 0xF4);
    level = 1.0f;
    PrlSet(mgr, NULL, 0.0f), assert(g_prltSet == 1 && c.switched == 1 && !c.probes);  // no sky yet
    *(u8**)(mgr + 0xD0) = sky, *(float*)(sky + 0x674) = -1.0f;
    PrlSet(mgr, NULL, 0.0f), assert(g_prltSet == 2 && c.switched == 2);  // the live clock
    *(float*)(sky + 0x674) = 19.5f;
    PrlSet(mgr, NULL, 0.0f), assert(g_prltSet == 2 && c.held == 1);
    PrlSet(mgr, NULL, 0.9f), assert(g_prltSet == 2 && c.held == 1 && c.probes == 2);  // no step
    c.mode = 0, PrlSet(mgr, NULL, 0.0f), assert(g_prltSet == 3 && c.switched == 3);
    assert(PrlSwitches(0.75f, 0.85f) && !PrlSwitches(1.0f, 0.85f) && PrlSwitches(0.25f, 0.15f) && !PrlSwitches(0.0f, 0.15f) && PrlSwitches(0.3f, 0.6f) && !PrlSwitches(0.4f, 0.5f));
    memset(&c, 0, sizeof(c)), g_prlSet = NULL;
    printf("probe light: a probe's hour keeps the lamps, the live clock switches them\n");
}
