// TestFar ([Far] Surface, docs/900 §9, far.cpp): the exported reads answer from the ts3fixes mirror only while its key is
// current. A fake script host gives the sim tick (+0xC24), the lot hub counters give the generations, LhOp gives the state.

static bool FarTestOpen(DWORD swGen, u64 sel, u64 hh) {
    return FarOp(swGen, 1) && FarOp((DWORD)sel, 2) && FarOp((DWORD)(sel >> 32), 3) && FarOp((DWORD)hh, 4) && FarOp((DWORD)(hh >> 32), 5) && FarOp(0, 6);
}
static bool FarTestRow(DWORD kind, u64 id, DWORD val) { return FarOp((DWORD)id, 7) && FarOp((DWORD)(id >> 32), 8 | (kind | val << 4) << 8); }

static void TestFar() {
    Ts3nCounters& k = ts3native_counters;
    static_assert(offsetof(Ts3nFar, version) == 4 && offsetof(Ts3nFar, ScopeOfSim) == 8 && sizeof(Ts3nFar) == 8 + 6 * sizeof(void*),
                  "ts3native_far is size first and append-only (docs/900 §9)");
    const Ts3nFar& f = ts3native_far;
    assert(f.size == sizeof(Ts3nFar) && f.version == 0 && f.ScopeOfSim && f.ScopeOfLot && f.ScopeOfObject && f.ScopeGeneration && f.IsLotParked && f.IsSimHeld);

    const int on0 = g_farOn;
    const DWORD host0 = g_mtHostThis, at0 = g_simStateAt;
    const DWORD* const sim0 = g_rtSimTidSlot;
    const LONG state0 = g_simState, ready0 = k.lhReady, lot0 = k.lhLotGen, world0 = k.lhWorldGen;
    static DWORD host[0xC28 / 4];
    static u64 tick;
    DWORD simTid = GetCurrentThreadId();
    const u64 simA = 0x1122334455667788ull, lotA = 0x0000000700000009ull;
    tick = 5000, host[0xC24 / 4] = (DWORD)(uintptr_t)&tick;
    g_mtHostThis = (DWORD)(uintptr_t)host, g_rtSimTidSlot = &simTid, k.lhReady = 1;
    assert(LhOp(5 | SS_LIVE << 8) == 1 && SimLiveNow());

    // [Far] Surface=0: no message is taken, every read is 0
    g_farOn = 0;
    assert(!FarTestOpen(1, 2, 3) && !FarTestRow(FAR_SIM, simA, 3) && f.ScopeOfSim(simA) == 0 && f.ScopeGeneration() == 0);

    // on: no mirror yet = 0; then one generation with rows of every kind
    g_farOn = 1;
    assert(f.ScopeOfSim(simA) == 0 && f.ScopeGeneration() == 0 && !FarTestRow(FAR_SIM, simA, 3));  // a row with no open generation is refused
    assert(FarTestOpen(7, 11, 22));
    assert(FarTestRow(FAR_SIM, simA, 3) && FarTestRow(FAR_LOT, lotA, 1) && FarTestRow(FAR_OBJECT, 5, 1) && FarTestRow(FAR_LOTPARKED, lotA, 1) && FarTestRow(FAR_SIMHELD, simA, 0));
    assert(f.ScopeOfSim(simA) == 3 && f.ScopeOfLot(lotA) == 1 && f.ScopeOfObject(5) == 1 && f.IsLotParked(lotA) == 1 && f.IsSimHeld(simA) == 0);
    assert(f.ScopeOfSim(lotA) == 0 && f.ScopeOfLot(simA) == 0 && f.ScopeOfSim(simA ^ 1) == 0);  // kinds do not alias; an id never asked is 0
    assert(!FarTestRow(FAR_KINDS, 1, 1) && !FarTestRow(FAR_SIM, 1, 4));                          // unknown kind or value: refused
    const u64 g1 = f.ScopeGeneration();
    assert(g1 != 0 && f.ScopeGeneration() == g1);

    // native half of the key, each part alone, with no message from ts3fixes: stale at once
    tick++;
    assert(f.ScopeOfSim(simA) == 0 && f.ScopeOfLot(lotA) == 0 && f.IsLotParked(lotA) == 0 && f.ScopeGeneration() == 0);
    tick--;
    assert(f.ScopeOfSim(simA) == 0);  // once stale, never current again without a new generation
    assert(!FarTestRow(FAR_SIM, simA, 3));
    assert(FarTestOpen(7, 11, 22) && f.ScopeOfSim(simA) == 0 && FarTestRow(FAR_SIM, simA, 3) && f.ScopeOfSim(simA) == 3);  // a new generation starts empty
    k.lhLotGen++;
    assert(f.ScopeOfSim(simA) == 0 && f.ScopeGeneration() == 0);
    assert(FarTestOpen(7, 11, 22) && FarTestRow(FAR_SIM, simA, 3) && f.ScopeOfSim(simA) == 3);
    k.lhWorldGen++;
    assert(f.ScopeOfSim(simA) == 0 && f.ScopeGeneration() == 0);

    // managed half of the key: a new generation under another switch generation, selected Sim or household forgets the
    // old rows, and the generation value differs for each part
    assert(FarTestOpen(7, 11, 22) && FarTestRow(FAR_SIM, simA, 3));
    const u64 g2 = f.ScopeGeneration();
    assert(FarTestOpen(8, 11, 22) && f.ScopeOfSim(simA) == 0);
    const u64 g3 = f.ScopeGeneration();
    assert(FarTestRow(FAR_SIM, simA, 3) && FarTestOpen(8, 0x100000000ull | 11, 22) && f.ScopeOfSim(simA) == 0);
    const u64 g4 = f.ScopeGeneration();
    assert(FarTestRow(FAR_SIM, simA, 3) && FarTestOpen(8, 0x100000000ull | 11, 23) && f.ScopeOfSim(simA) == 0);
    const u64 g5 = f.ScopeGeneration();
    assert(g2 && g3 && g4 && g5 && g2 != g1 && g2 != g3 && g3 != g4 && g4 != g5 && g2 != g4 && g2 != g5 && g3 != g5);
    assert(FarOp(8, 1) && f.ScopeGeneration() == 0 && !FarTestRow(FAR_SIM, simA, 3));  // begun but not opened: nothing is current

    // not live (paused, CAS, Build/Buy, a stale state push): no read, and a generation cannot open
    assert(FarTestOpen(8, 11, 22) && FarTestRow(FAR_SIM, simA, 3) && f.ScopeOfSim(simA) == 3);
    assert(LhOp(5 | SS_PAUSED << 8) == 1 && f.ScopeOfSim(simA) == 0 && f.ScopeGeneration() == 0);
    assert(!FarTestOpen(8, 11, 22) && !FarTestRow(FAR_SIM, simA, 3));
    assert(LhOp(5 | SS_LIVE << 8) == 1 && f.ScopeOfSim(simA) == 0);  // the pause ended the generation
    assert(FarTestOpen(8, 11, 22) && FarTestRow(FAR_SIM, simA, 3) && f.ScopeOfSim(simA) == 3);
    // a pause nobody read through (same tick before and after: scope can change in it) still ends the generation
    assert(LhOp(5 | SS_PAUSED << 8) == 1 && LhOp(5 | SS_LIVE << 8) == 1 && f.ScopeOfSim(simA) == 0);
    assert(FarTestOpen(8, 11, 22) && FarTestRow(FAR_SIM, simA, 3) && f.ScopeOfSim(simA) == 3);
    g_simStateAt = GetTickCount() - 3000;  // the state task stopped: not live, and the generation ends with the read that saw it
    assert(f.ScopeOfSim(simA) == 0);
    g_simStateAt = GetTickCount();
    assert(f.ScopeOfSim(simA) == 0 && FarTestOpen(8, 11, 22) && FarTestRow(FAR_SIM, simA, 3) && f.ScopeOfSim(simA) == 3);

    // another thread, or the sim thread id not set yet (the internal call would also say "not the sim thread"): 0
    DWORD other = simTid + 1, none = 0;
    g_rtSimTidSlot = &other;
    assert(f.ScopeOfSim(simA) == 0 && f.ScopeGeneration() == 0 && !FarTestOpen(8, 11, 22));
    g_rtSimTidSlot = &none;
    assert(f.ScopeOfSim(simA) == 0 && f.IsLotParked(lotA) == 0);
    g_rtSimTidSlot = &simTid;
    assert(f.ScopeOfSim(simA) == 3);

    // no script host (no [MonoThread] stub), an unreadable tick pointer, no lot hub: 0
    g_mtHostThis = 0;
    assert(f.ScopeOfSim(simA) == 0 && f.ScopeGeneration() == 0 && !FarTestOpen(8, 11, 22));
    g_mtHostThis = (DWORD)(uintptr_t)host, host[0xC24 / 4] = 8;
    assert(!FarTestOpen(8, 11, 22) && f.ScopeOfSim(simA) == 0);
    host[0xC24 / 4] = (DWORD)(uintptr_t)&tick, k.lhReady = 0;
    assert(!FarTestOpen(8, 11, 22) && f.ScopeOfSim(simA) == 0);
    k.lhReady = 1;

    // the table grows with the ids of one generation and a new generation starts empty; drop ends one
    assert(FarTestOpen(8, 11, 22));
    for (u64 i = 1; i <= 3000; i++) assert(FarTestRow(FAR_SIM, i << 20 | i, (DWORD)(i & 3)));
    for (u64 i = 1; i <= 3000; i++) assert(f.ScopeOfSim(i << 20 | i) == (int)(i & 3));
    assert(g_farN == 3000 && g_farCap >= 6000 && FarTestRow(FAR_SIM, 1 << 20 | 1, 2) && g_farN == 3000 && f.ScopeOfSim(1 << 20 | 1) == 2);  // same id: the row is replaced
    assert(FarTestOpen(8, 11, 22) && g_farN == 0 && f.ScopeOfSim(2 << 20 | 2) == 0 && FarTestRow(FAR_SIM, 9, 3) && f.ScopeOfSim(9) == 3);
    assert(FarOp(0, 9) && f.ScopeOfSim(9) == 0 && f.ScopeGeneration() == 0);
    g_farGen = 0xFFFFFFFF;  // generation counter wrap: old rows cannot come back
    assert(FarTestOpen(8, 11, 22) && g_farGen == 1 && f.ScopeOfSim(9) == 0 && FarTestRow(FAR_SIM, 9, 3) && f.ScopeOfSim(9) == 3);

    FarOp(0, 9);
    g_farOn = on0, g_mtHostThis = host0, g_rtSimTidSlot = sim0, g_simStateAt = at0;
    InterlockedExchange(&g_simState, state0);
    k.lhReady = ready0, k.lhLotGen = lot0, k.lhWorldGen = world0;
    printf("far surface mirror ok\n");
}
