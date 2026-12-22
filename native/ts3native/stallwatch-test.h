// TestStallWatch ([StallWatch], stallwatch.cpp, docs/67 §25). Included by selftest.cpp. A fake capture stands in for the
// sim thread; the real capture runs once on a helper thread parked in Sleep (its stack, no Simulate frame).
static bool g_swFakeInSim = true;
static LONG g_swFakeCalls;
static bool SwFakeCapture(DWORD, char* out, size_t cap, bool* inSim) {
    g_swFakeCalls++;
    *inSim = g_swFakeInSim;
    strcpy_s(out, cap, "eip TS3W+0x4E5EBF, stack scan (1): TS3W+0x4538B0");
    return true;
}
static DWORD WINAPI SwSleeper(LPVOID) { Sleep(3000); return 0; }
static void TestStallWatch() {
    static_assert(offsetof(Ts3nCounters, apFound) == 0x63E4 && offsetof(Ts3nCounters, ssReady) == 0x6404 && offsetof(Ts3nCounters, ssSpare) == 0x6418 &&
                      sizeof(Ts3nCounters) == 6902 * 4, "counters v202 (docs/registry.md)");
    Ts3nCounters& k = ts3native_counters;
    const LONG st0 = k.ssStalls, ln0 = k.ssLines;
    g_ssSt = {};
    g_ssTick = 0;
    SsCheck(100000, SwFakeCapture);  // no iteration seen yet: nothing
    assert(g_swFakeCalls == 0);
    g_ssTick = 100000;
    SsCheck(104000, SwFakeCapture);  // 4 s: fine
    assert(g_swFakeCalls == 0 && k.ssOpenMs == 4000);
    SsCheck(105000, SwFakeCapture);  // 5 s: first line
    assert(g_swFakeCalls == 1 && k.ssStalls == st0 + 1 && k.ssLines == ln0 + 1 && g_ssSt.in);
    SsCheck(106000, SwFakeCapture);  // inside EveryS: no line
    assert(g_swFakeCalls == 1);
    for (DWORD t = 115000; t <= 175000; t += 10000) SsCheck(t, SwFakeCapture);  // every 10 s up to Lines (6)
    assert(g_swFakeCalls == 6 && k.ssLines == ln0 + 6 && k.ssStalls == st0 + 1 && k.ssMaxMs >= 55000);
    assert(g_ssSt.age == 75000);    // the end line reports the last check's age, not the last line's (65 s)
    g_ssTick = 176000;
    SsCheck(176500, SwFakeCapture);  // the iteration ended
    assert(!g_ssSt.in && k.ssOpenMs == 500);
    // no Simulate frame on the stack (world load, travel): no stall, no line
    g_swFakeInSim = false;
    SsCheck(190000, SwFakeCapture);
    assert(g_swFakeCalls == 7 && k.ssStalls == st0 + 1 && k.ssLines == ln0 + 6 && !g_ssSt.in);
    SsCheck(191000, SwFakeCapture);  // same episode: the next sample waits EveryS instead of suspending at every poll
    assert(g_swFakeCalls == 7);
    SsCheck(200000, SwFakeCapture);
    assert(g_swFakeCalls == 8 && !g_ssSt.in);
    g_swFakeInSim = true;
    // [HangStack] (docs/885): an ini without the keys gives 30 s / 60 s / 5 and the deep capture keys
    {
        const DWORD st = g_ssStallMs, ev = g_ssEveryMs;
        const LONG ln = g_ssLines, fr = g_ssFrames, ke = g_ssKeepNoSim, ma = g_ssMain, na = g_ssNames, mg = g_ssManaged;
        SsHangPreset(L"C:\\nonexistent-ts3native-hangstack.ini");
        assert(g_ssHang == 1 && g_ssStallMs == 30000 && g_ssEveryMs == 60000 && g_ssLines == 5 && g_ssFrames == 48 && !g_ssKeepNoSim &&
               g_ssMain && g_ssNames && g_ssManaged == 16);
        g_ssHang = 0, g_ssStallMs = st, g_ssEveryMs = ev, g_ssLines = ln, g_ssFrames = fr, g_ssKeepNoSim = ke, g_ssMain = ma, g_ssNames = na, g_ssManaged = mg;
    }
    // docs/712 §2 Caller=N: engine frames after the leaf are skipped, then N gameplay frames; Managed alone prints its N
    {
        struct FakeK { char pad[0x34]; const char* name; const char* ns; };
        struct FakeM { char pad[8]; const FakeK* klass; char pad2[0x18 - 12]; const char* name; };
        static const FakeK kObj = {{}, "Object", "System"}, kQ = {{}, "Queries", "Sims3.SimIFace"}, kLot = {{}, "Lot", "Sims3.Gameplay.Core"},
                           kSim = {{}, "Sim", "Sims3.Gameplay.Actors"};
        static const FakeM mGt = {{}, &kObj, {}, "GetType"}, mQ = {{}, &kQ, {}, "GetObjects"}, mLot = {{}, &kLot, {}, "GetObjects"},
                           mSim = {{}, &kSim, {}, "Simulate"};
        assert(SsEngineFrame("System.Object.GetType") && SsEngineFrame("Sims3.SimIFace.Queries.GetObjects") && SsEngineFrame("?") &&
               !SsEngineFrame("Sims3.Gameplay.Core.Lot.GetObjects") && !SsEngineFrame("Ts3Fixes.Fixes.X"));
        static SsCap c;
        c = {};
        c.nMeth = 4;
        c.meth[0] = (DWORD)(uintptr_t)&mGt, c.meth[1] = (DWORD)(uintptr_t)&mQ, c.meth[2] = (DWORD)(uintptr_t)&mLot, c.meth[3] = (DWORD)(uintptr_t)&mSim;
        const LONG mg = g_ssManaged, ca = g_ssCaller;
        g_ssMoreN = 0, g_ssManaged = 1, g_ssCaller = 0;
        SsManagedLine("sim", 7, c);
        SsCallerLine("sim", 7, c);
        assert(g_ssMoreN == 1 && !strcmp(g_ssMore[0], "stall watch: sim thread 7 script stack (innermost first): System.Object.GetType"));
        g_ssMoreN = 0, g_ssManaged = 0, g_ssCaller = 1;
        SsManagedLine("sim", 7, c);
        SsCallerLine("sim", 7, c);
        assert(g_ssMoreN == 1 && !strcmp(g_ssMore[0], "stall watch: sim thread 7 caller of System.Object.GetType: Sims3.Gameplay.Core.Lot.GetObjects (1 engine frames skipped)"));
        g_ssMoreN = 0, g_ssCaller = 2;
        SsCallerLine("sim", 7, c);
        assert(g_ssMoreN == 1 && strstr(g_ssMore[0], ": Sims3.Gameplay.Core.Lot.GetObjects < Sims3.Gameplay.Actors.Sim.Simulate (1 engine"));
        c.nMeth = 2;  // nothing past the engine frames: no line
        g_ssMoreN = 0;
        SsCallerLine("sim", 7, c);
        assert(g_ssMoreN == 0);
        g_ssManaged = mg, g_ssCaller = ca;
    }
    // [HangStack]: the last first-chance exception per thread (ts3native.cpp XcptNote), read back by thread id
    {
        XcptLast keep[8];
        memcpy(keep, g_xcptLast, sizeof(keep));
        EXCEPTION_RECORD r = {};
        r.ExceptionCode = EXCEPTION_ACCESS_VIOLATION, r.NumberParameters = 2, r.ExceptionInformation[1] = 0x484;
        XcptNote(&r, 0x12345678);
        r.ExceptionInformation[1] = 0x488;
        XcptNote(&r, 0x12345679);
        const XcptLast* const x = XcptLastOf(GetCurrentThreadId());
        assert(x && x->code == EXCEPTION_ACCESS_VIOLATION && x->eip == 0x12345679 && x->addr == 0x488 && x->n >= 2 && !XcptLastOf(0));
        memcpy(g_xcptLast, keep, sizeof(keep));
    }
    // the real capture on a thread in Sleep: a context and a stack scan, no Simulate frame
    DWORD tid = 0;
    HANDLE th = CreateThread(NULL, 0, SwSleeper, NULL, 0, &tid);
    Sleep(50);
    char line[1400];
    bool inSim = true;
    assert(th && SsCapture(tid, line, sizeof(line), &inSim) && !inSim && !strncmp(line, "eip ", 4));
    WaitForSingleObject(th, INFINITE), CloseHandle(th);
    g_ssTick = 0, g_ssSt = {}, k.ssOpenMs = 0;
    printf("stall watch: line at 5 s, every 10 s up to 6, end line, no line without a Simulate frame (backs off EveryS), [HangStack] preset, last exception per thread, real capture: %s\n", line);
}
