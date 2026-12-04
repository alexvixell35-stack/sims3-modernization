// TestCreateSplit ([CreateSplit], createsplit.cpp, ME-7 of docs/340). Included by selftest.cpp. No game code runs: a fake
// clock drives the window, the parts are pushed and popped through CsOp and CsPush / CsPop as the hooks do.
static LONGLONG s_csT;
static LONGLONG CsFakeNow() { return s_csT; }
static void TestCreateSplit() {
    const bool onSave = g_csOn;
    const LARGE_INTEGER qpfSave = g_qpf;
    g_qpf.QuadPart = 1000000;  // 1 tick = 1 us
    g_csNow = CsFakeNow;

    // the split sums to the row exactly; other is what is left, < 0 = over
    LONGLONG tk[CS_N] = {7, 1000, 2000, 300, 4000, 1500, 200, 900};  // other host resolve alloc compinit ctor place excl
    LONG us[CS_N];
    assert(CsSplit(tk, 1000000, 10000, us) && us[CS_OTHER] == 1000 && us[CS_EXCL] == 900);
    LONGLONG sum = 0;
    for (int p = CS_OTHER; p < CS_EXCL; p++) sum += us[p];
    assert(sum == 10000);
    assert(!CsSplit(tk, 1000000, 8000, us) && us[CS_OTHER] == -1000);
    for (LONG row = 0; row < 40000; row += 997) {  // any row, any tick rate: other .. place add up to the row
        const bool fit = CsSplit(tk, 3579545, row, us);
        assert(fit == (us[CS_OTHER] >= 0));
        sum = 0;
        for (int p = CS_OTHER; p < CS_EXCL; p++) sum += us[p];
        assert(sum == row);
    }

    // off: every op answers 0 and no window opens
    g_csOn = false;
    assert(!CsOp(0, 0) && !CsOp(1, 1) && !g_cs.open);
    g_csOn = true;
    const LONG wins = g_csWins, over = g_csOver, bad = g_csBad, nested = g_csNested;
    assert(CsOp(0, 0) == 1);

    // one create: other 10, host 5 (+3 after resolve), resolve 20 (+4 after alloc), alloc 6, excl 7, place 2
    s_csT = 100;
    assert(CsOp(42, 1) == 1 && g_cs.open && g_cs.id == 42);
    s_csT += 10;
    assert(CsOp(CS_HOST, 3) == 1);
    s_csT += 5;
    CsPush(g_cs, CS_RESOLVE), s_csT += 20;
    CsPush(g_cs, CS_ALLOC), s_csT += 6;
    CsPop(g_cs), s_csT += 4;
    CsPop(g_cs), s_csT += 3;
    assert(CsOp(CS_HOST, 4) == 1);
    assert(!CsOp(CS_ALLOC, 3));  // only host / place / excl come from ts3fixes
    assert(CsOp(CS_EXCL, 3) == 1);
    s_csT += 7;
    assert(CsOp(CS_EXCL, 4) == 1 && CsOp(CS_PLACE, 3) == 1);
    s_csT += 2;
    assert(CsOp(CS_PLACE, 4) == 1);
    assert(CsOp(9, 1) == 0 && g_cs.nest == 1 && g_csNested == nested + 1);  // a nested window stays in the outer one
    assert(CsOp(1, 2) == 0 && g_cs.open && g_cs.nest == 0);
    const LONGLONG t = g_cs.tk[CS_OTHER] + g_cs.tk[CS_HOST] + g_cs.tk[CS_RESOLVE] + g_cs.tk[CS_ALLOC] + g_cs.tk[CS_PLACE] + g_cs.tk[CS_EXCL];
    assert(t == s_csT - 100 && g_cs.tk[CS_HOST] == 8 && g_cs.tk[CS_RESOLVE] == 24 && g_cs.tk[CS_ALLOC] == 6 && g_cs.tk[CS_EXCL] == 7 &&
           g_cs.tk[CS_PLACE] == 2 && g_cs.tk[CS_OTHER] == 10);
    // the managed row (create minus OnCreation / OnStartup) = window - excl = 50: fits, balanced
    assert(CsOp(50, 2) == 1 && !g_cs.open && g_csWins == wins + 1 && g_csOver == over && g_csBad == bad);
    // a row smaller than the native parts: over; a pop with nothing pushed: unbalanced
    s_csT = 1000;
    assert(CsOp(43, 1) == 1);
    CsPush(g_cs, CS_ALLOC), s_csT += 30, CsPop(g_cs);
    assert(CsOp(20, 2) == 0 && g_csOver == over + 1);
    assert(CsOp(44, 1) == 1 && CsOp(CS_HOST, 4) == 1 && CsOp(5, 2) == 0 && g_csBad == bad + 1);
    // the stack never overflows: deeper parts stay with their parent
    assert(CsOp(45, 1) == 1);
    for (int i = 0; i < CS_DEPTH + 3; i++) CsPush(g_cs, CS_COMPINIT);
    assert(g_cs.depth == CS_DEPTH && g_cs.lost == 3);
    for (int i = 0; i < CS_DEPTH + 3; i++) CsPop(g_cs);
    assert(g_cs.depth == 0 && g_cs.lost == 0 && g_cs.top == CS_OTHER && CsOp(0, 2) == 1);
    assert(CsOp(0, 2) == 0);  // no window open
    assert(CsOp(0, 5) == 1);  // summary line

    g_csWins = wins, g_csOver = over, g_csBad = bad, g_csNested = nested;
    memset(&g_cs, 0, sizeof g_cs);
    g_csOn = onSave, g_csNow = CsQpc, g_qpf = qpfSave;
}
