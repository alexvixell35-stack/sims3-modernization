// [SimBuffer] (simbuffer.cpp): the five replaced functions on a fake FrameDatabase, a sim with late frames against a 60 fps screen
#pragma once
static u8 g_jbtMem[JB_MAX][64];
static int g_jbtUsed;
static u8* __fastcall JbtChunk(JbSlot*, void*, DWORD) {
    u8* m = g_jbtMem[g_jbtUsed++];
    *(u8**)(m + 4) = m + 16, *(u8**)(m + 8) = m + 64;
    return m;
}
static float __fastcall JbtClock(u8* c, void*, float dt, float ta, float tb, u8*) {  // 0x693660 without the fixed step
    float& t = *(float*)(c + 4);
    if (dt < 1e-7f) return -1.0f;
    t += dt;
    if (t < ta) { t = ta; return 0.0f; }
    if (t > tb) { t = tb; return -1.0f; }
    return (t - ta) / (tb - ta);
}
struct JbtRun { int hold50, pairs; double still, maxBehind; };
static JbtRun JbtPlay(u8* db, u8* clock, int mode, double from) {
    JbtRun r = {};
    float dt = 1.0f / 60;
    g_jbDt = &dt;
    ts3native_counters.jbMode = mode;
    double simAt = from, run = 0, last = -1;
    LONG lastA = -1;
    int k = 0;
    static LONG next = 1;
    for (double now = from; now < from + 20; now += 1.0 / 60) {
        while (simAt <= now) {  // 15 ms frames, every 12th takes 70 ms; the frame carries the time that passed
            g_jbTestNow = simAt;
            JbSlot* s = JbSync(db);
            u8* d = *(u8**)(s->block + 4);
            *(LONG*)d = next++, *(float*)(d + 4) = (float)simAt, s->ready = 1;
            JbPublish(db);
            simAt += ++k % 12 ? 0.015 : 0.070;
        }
        g_jbTestNow = now;
        JbSlot *a, *b;
        JbPair(db, NULL, &a, &b);
        if (JbInt(db, 0x70) < 2) continue;
        const u8 *da = *(u8**)(a->block + 4), *dbk = *(u8**)(b->block + 4);
        const float ta = *(const float*)(da + 4), tb = *(const float*)(dbk + 4);
        assert(*(const LONG*)dbk == *(const LONG*)da + 1);  // neighbours: b's records point into a
        assert(*(const LONG*)da >= lastA);                  // the message list is never asked to go back
        lastA = *(const LONG*)da;
        u8 past = 0;
        const float f = JbClock(clock, NULL, dt, ta, tb, &past);
        assert(f == -1.0f || (f >= 0.0f && f <= 1.0f));
        const double shown = *(float*)(clock + 4);
        assert(shown >= ta - 1e-3 && shown <= tb + 1e-3);
        if (now > from + 3) {
            r.pairs++;
            if (now - shown > r.maxBehind) r.maxBehind = now - shown;
            if (shown - last < 1e-5) run += dt, r.still += dt;
            else { if (run >= 0.045) r.hold50++; run = 0; }
        }
        last = shown;
    }
    return r;
}
static void TestSimBuffer() {
    static u8 db[0x100], clock[0x20];
    const LONG mode0 = ts3native_counters.jbMode;
    InitializeCriticalSection((CRITICAL_SECTION*)(db + 0x48));
    for (int i = 0; i < 3; i++) JbAt(db, i)->block = JbtChunk(NULL, NULL, 1);
    clock[0x10] = 1;
    g_jbChunk = JbtChunk, g_jbClockOrig = JbtClock, g_jbDb = NULL, g_jbLive = false;
    const JbtRun off = JbtPlay(db, clock, 0, 1.0);
    assert(g_jbN == g_jbFrames && JbInt(db, 0x70) == 2);     // the longer ring, EA's two frames in it
    const JbtRun on = JbtPlay(db, clock, 1, 21.0);
    assert(JbInt(db, 0x70) > 2);
    assert(off.hold50 > 20 && on.hold50 == 0 && on.still < off.still / 10);
    assert(on.maxBehind < 0.080 + 0.070 + 0.02);             // the kept distance plus one late frame
    float zero = 0;                                          // paused: the newest pair
    g_jbDt = &zero;
    JbSlot *a, *b;
    JbPair(db, NULL, &a, &b);
    assert(!g_jbSel && b == JbAt(db, (JbInt(db, 0x6C) + g_jbN - 1) % g_jbN));
    db[0xFC] = 1;                                            // fixed step: a full ring refuses a slot until the reader steps on
    assert(!JbSync(db) && JbNext(db));
    while (JbNext(db)) {}
    assert(JbInt(db, 0x70) == 2 && JbSync(db));
    printf("sim buffer: neighbours only, never back, paused / fixed step as EA; holds >= 50 ms %d -> %d, still %.1f -> %.1f s in 17 s, at most %.0f ms behind: ok\n",
           off.hold50, on.hold50, off.still, on.still, on.maxBehind * 1000);
    DeleteCriticalSection((CRITICAL_SECTION*)(db + 0x48));
    ts3native_counters.jbMode = mode0, g_jbTestNow = -1, g_jbDb = NULL, g_jbN = 3, g_jbLive = false, g_jbShown = 0, g_jbPubAt = 0;
    memset(&g_jbStat, 0, sizeof(g_jbStat));
}
