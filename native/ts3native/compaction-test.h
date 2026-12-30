// TestCompaction ([Compaction], compaction.cpp, docs/204 §3). Included by selftest.cpp. Pure verdict rules plus the op 7
// value bits; no game, no walk.
static void TestCompaction() {
    const DWORD H = 3600000;  // ms per hour
    // threshold: Apex MemoryGuard lifts ours to at least 320, never lowers it
    assert(CpThreshold(320, false) == 320 && CpThreshold(200, false) == 200 && CpThreshold(200, true) == 320 && CpThreshold(500, true) == 500);
    // off / failed save / above the threshold: no
    CpState s;
    assert(!CpVerdict(s, 0, 320, 256, 60, false, 100, H, true));
    assert(!CpVerdict(s, 1, 320, 256, 60, false, 100, H, false));
    assert(!CpVerdict(s, 1, 320, 256, 60, false, 320, H, true) && s.armed);
    // first one this session: yes at once (no world load seen yet), and the arm is used up
    assert(CpVerdict(s, 1, 320, 256, 60, false, 319, H, true) && !s.armed && s.verdictMB == 319);
    // not re-armed: no, even after hours
    s.lastTick = H;
    assert(!CpVerdict(s, 1, 320, 256, 60, false, 200, 5 * H, true));
    // back above 320 + 256 re-arms (a sample or a save above it), then under 320 again but within 60 min of the last: no
    assert(!CpVerdict(s, 1, 320, 256, 60, false, 576, H + 10 * 60000, true) && s.armed);
    assert(!CpVerdict(s, 1, 320, 256, 60, false, 300, H + 59 * 60000, true) && s.armed);
    assert(CpVerdict(s, 1, 320, 256, 60, false, 300, 2 * H, true) && !s.armed);
    // 575 does not re-arm; Apex lifts a 200 threshold to 320 (and its re-arm line to 576)
    CpState a;
    a.armed = false;
    assert(!CpVerdict(a, 1, 200, 256, 0, true, 575, H, true) && !a.armed);
    assert(!CpVerdict(a, 1, 200, 256, 0, true, 576, H, true) && a.armed);
    assert(CpVerdict(a, 1, 200, 256, 0, true, 250, H, true));  // 250 < 320 with Apex, though >= our 200
    // did it help (§3.4): after >= threshold + rearm
    assert(CpHelped(576, 320, 256, false) && !CpHelped(575, 320, 256, false) && !CpHelped(500, 200, 256, true) && CpHelped(456, 200, 256, false));
    // off for the session: never compacts; the restart notice only after a compaction ran, once
    CpState o;
    o.off = true;
    assert(!CpVerdict(o, 1, 320, 256, 0, false, 100, H, true) && !o.noticeDue);  // off by a failure, nothing ran
    o.notHelped = true;
    assert(!CpVerdict(o, 1, 320, 256, 0, false, 100, H, true) && o.noticeDue);
    o.noticeDue = false, o.noticeGiven = true;
    assert(!CpVerdict(o, 1, 320, 256, 0, false, 100, H, true) && !o.noticeDue);
    // the save rule: this task's save (after op 7), result 0 = saved, within a minute; 1 and 12 are failed saves
    CpState v0;
    v0.saveSnap = 4, v0.lastSaveN = 5, v0.lastSaveR = 0, v0.lastSaveEnd = H;
    assert(CpSaveOk(v0, H + 59999) && !CpSaveOk(v0, H + 60000));
    v0.lastSaveR = 1;
    assert(!CpSaveOk(v0, H));
    v0.lastSaveR = 12;
    assert(!CpSaveOk(v0, H));
    v0.lastSaveR = 0, v0.lastSaveN = 4;  // the save before op 7
    assert(!CpSaveOk(v0, H));
    // op 7 value bits: largest free at the verdict and the gain, bit by bit; mode answers
    const int m0 = g_cpMode;
    const CpState c0 = g_cp;
    g_cpMode = 2;
    g_cp.verdictMB = 0x2A5, g_cp.beforeMB = 300, g_cp.afterMB = 1200;
    DWORD v = 0, gain = 0;
    for (DWORD b = 0; b < 16; b++) v |= (DWORD)CpOp(0x10000 | b) << b, gain |= (DWORD)CpOp(0x10000 | 1 << 5 | b) << b;
    assert(v == 0x2A5 && gain == 900 && CpOp(2) == 1);
    g_cp.afterMB = 200;
    assert(!CpOp(0x10000 | 1 << 5 | 2));  // no gain: 0, never a wrapped value
    g_cpMode = 0;
    assert(!CpOp(2) && !CpOp(0x10000));  // off: every op false
    // memory gate (docs/376 §11.8): strictly under the threshold, Apex lifts it; the op answers with the mode off (a live walk: 0 or 1)
    assert(CpTight(319, 320, false) && !CpTight(320, 320, false) && CpTight(319, 200, true) && !CpTight(200, 200, false));
    assert(CpOp(0x20000) <= 1);
    // docs/384 §4 P4 preload cap: Level map, override, bit read with the mode off
    assert(ClPreloadCap(L"normal", 0) == 30 && ClPreloadCap(L"aggressive", 0) == 15 && ClPreloadCap(L"OFF", 0) == 0 && ClPreloadCap(L"light", 0) == 45);
    assert(ClPreloadCap(L"bogus", 0) == 30 && ClPreloadCap(L"off", 12) == 12 && ClPreloadCap(L"normal", 999) == 255);
    { const DWORD k0 = g_clPreloadCap; g_clPreloadCap = 15; DWORD cb = 0;
      for (DWORD b = 0; b <= 8; b++) cb |= (DWORD)CpOp(0x20100 + b) << b;
      assert(cb == (0x100 | 15)); g_clPreloadCap = k0; }
    // [Clouded] UnboundHoldSteps: clamp and the bits, read with the mode off
    assert(ClHoldSteps(0) == 60 && ClHoldSteps(-5) == 60 && ClHoldSteps(61) == 61 && ClHoldSteps(9999) == 600);
    { const DWORD k0 = g_clHoldSteps; g_clHoldSteps = 600; DWORD cb = 0;
      for (DWORD b = 0; b <= 12; b++) cb |= (DWORD)CpOp(0x20200 + b) << b;
      assert(cb == (0x1000 | 600)); g_clHoldSteps = k0; }
    g_cpMode = m0, g_cp = c0;
    printf("selftest compaction: ok\n");
}
