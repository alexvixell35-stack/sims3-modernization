// docs/731: [RouteAsync] CutCellPoll (plancand.cpp PccCellLoopCut, plancand-rule.h CcpPollDue), FpPark (fppark-core.h FpkWhy,
// fppark.cpp FpkPark off the job path), the per-caller counts of the forced footprint flushes (discourage.cpp), and the
// AsSet refusal attribution (autshadow.cpp). Included by selftest.cpp after plancand-test.h; needs no game memory.
static void TestCutCellPollRule() {
    // every 4th expansion (CutCellPoll), every 32nd (CandidateCut alone); a managed call since the last poll polls at once
    assert(CcpPollDue(4, kCcpMask, false) && CcpPollDue(8, kCcpMask, false));
    assert(!CcpPollDue(1, kCcpMask, false) && !CcpPollDue(5, kCcpMask, false) && !CcpPollDue(7, kCcpMask, false));
    assert(CcpPollDue(5, kCcpMask, true));
    assert(CcpPollDue(32, kPccCellMask, false) && CcpPollDue(64, kPccCellMask, false));
    assert(!CcpPollDue(4, kPccCellMask, false) && !CcpPollDue(31, kPccCellMask, false) && !CcpPollDue(33, kPccCellMask, false));
    int polls = 0;
    for (uint32_t t = 1; t <= 64000; t++) polls += CcpPollDue(t, kCcpMask, false);
    assert(polls == 16000);  // the game's node cap 0xFA00: at most 16,000 clock reads in the longest search
}

// The loop stub's C part on a fake worker job (this thread stands in for the worker slot): no game code runs.
static void TestCutCellPollLoop() {
    if (!g_qpf.QuadPart) QueryPerformanceFrequency(&g_qpf);
    PlanCandCounters& c = ts3native_plancand;
    const PlanCandCounters savedC = c;
    const LONG savedMode = g_ccpMode, savedCuts = g_ccpCuts, savedUf = t_ufJob, savedScope = t_hcScope, savedHit = t_fbCapHit, savedHost = t_jobHostUs;
    const DWORD savedWk = g_pdWkTid;
    const LONGLONG savedDl = t_fbDeadline, savedT0 = t_jobT0, savedCap = t_jobCapAt;
    const bool savedOpen = t_pd.open;
    const auto savedCam = t_kdCam;
    t_pd.open = false;
    t_kdCam = 0;  // no camera recheck pending (KdCamHold passes)
    c.cutMode = 0;
    g_pdWkTid = GetCurrentThreadId();
    t_ufJob = 1, t_hcScope = 2, t_fbCapHit = 0, t_jobCapAt = 0, t_jobHostUs = 0;
    t_jobT0 = PdNow() - g_qpf.QuadPart;               // the job started 1 s ago
    t_fbDeadline = PdNow() + 60 * g_qpf.QuadPart;     // deadline far ahead
    // 1. both switches off: the stub's C part passes, whatever the deadline says
    g_ccpMode = 0;
    t_pccCellTick = 0;
    for (int i = 0; i < 64; i++) assert(!PccCellLoopCut(0));
    // 2. CutCellPoll on, before the deadline: never a cut
    g_ccpMode = 1;
    t_pccCellTick = 0, t_ccpHostSeen = 0;
    for (int i = 0; i < 64; i++) assert(!PccCellLoopCut(0));
    assert(!t_fbCapHit && !t_jobCapAt);
    // 3. past the deadline, unseen router: the next poll (4th expansion) cuts and marks the job as capped
    t_fbDeadline = PdNow() - 1;
    t_pccCellTick = 0;
    const LONG calls0 = c.cutCalls;
    assert(!PccCellLoopCut(0));  // expansion 1
    assert(!PccCellLoopCut(0));  // 2
    assert(!PccCellLoopCut(0));  // 3
    assert(PccCellLoopCut(0));   // 4: a poll
    assert(t_fbCapHit == 1 && t_jobCapAt != 0 && c.cutCalls == calls0 + 1 && g_ccpCuts == savedCuts + 1);
    // 4. a managed call of the job since the last poll: the very next expansion polls (and cuts)
    t_pccCellTick = 0;
    assert(!PccCellLoopCut(0));  // expansion 1, no host call
    t_jobHostUs += 1300;         // a door ask ran on the sim thread
    assert(PccCellLoopCut(0));   // expansion 2
    assert(!PccCellLoopCut(0));  // 3: the host time was seen, back to the cadence
    assert(PccCellLoopCut(0));   // 4
    // 5. every known scope is cut (docs/1024): household (1), unknown (0), a seen NPC (3); a value ts3fixes never sends (4)
    // is not, and counts exempt
    const LONG ex0 = c.cutExempt;
    t_hcScope = 4, t_pccCellTick = 0;
    for (int i = 0; i < 8; i++) assert(!PccCellLoopCut(0));
    assert(c.cutExempt == ex0 + 2);  // two polls
    t_hcScope = 1, t_pccCellTick = 3;
    assert(PccCellLoopCut(0));
    t_hcScope = 0, t_pccCellTick = 3;
    assert(PccCellLoopCut(0));
    t_hcScope = 3, t_pccCellTick = 3;
    assert(PccCellLoopCut(0));
    assert(c.cutExempt == ex0 + 2);
    // 6. not the worker slot (another thread's job, or no deadline): no cut
    t_hcScope = 2, t_pccCellTick = 3;
    g_pdWkTid = 0;
    assert(!PccCellLoopCut(0));
    g_pdWkTid = GetCurrentThreadId(), t_fbDeadline = 0, t_pccCellTick = 3;
    assert(!PccCellLoopCut(0));
    // 7. CandidateCut alone keeps its 32nd-expansion cadence and ignores managed calls
    g_ccpMode = 0, c.cutMode = 1;
    t_fbDeadline = PdNow() - 1, t_pccCellTick = 0;
    t_jobHostUs += 1300;
    for (int i = 1; i < 32; i++) assert(!PccCellLoopCut(0));
    assert(PccCellLoopCut(0));
    assert(g_ccpCuts == savedCuts + 6);  // steps 3, 4 (two), 5 (three): CandidateCut's own cut is not counted as a poll cut
    c = savedC;
    g_ccpMode = savedMode, g_ccpCuts = savedCuts, t_ufJob = savedUf, t_hcScope = savedScope, t_fbCapHit = savedHit, t_jobHostUs = savedHost;
    g_pdWkTid = savedWk, t_fbDeadline = savedDl, t_jobT0 = savedT0, t_jobCapAt = savedCap, t_pd.open = savedOpen;
    t_pccCellTick = 0, t_ccpHostSeen = 0, t_pccCutKey = 0;
    t_kdCam = savedCam;
}

static void TestFpPark() {
    // 1. the rule: only a known far-unseen object behind a running job parks; every unknown keeps the wait
    FpkIn s = {};
    s.mode = 1, s.owner = true, s.jobRuns = true, s.camOk = true, s.cls = 1, s.viewer = 0;
    assert(FpkWhy(s) == FPK_PARK);
    FpkIn t = s;
    t.mode = 0;
    assert(FpkWhy(t) == FPK_OFF);
    t = s, t.owner = false;
    assert(FpkWhy(t) == FPK_OFF);
    t = s, t.jobRuns = false;
    assert(FpkWhy(t) == FPK_NOJOB);    // the flush is free: the exact call runs
    t = s, t.camOk = false;
    assert(FpkWhy(t) == FPK_NOCAM);    // no camera or the map view: seen
    t = s, t.cls = -1;
    assert(FpkWhy(t) == FPK_NOCLASS);
    t = s, t.cls = 0;
    assert(FpkWhy(t) == FPK_VISIBLE);
    t = s, t.viewer = 1;
    assert(FpkWhy(t) == FPK_VIEWER);   // a household Sim within the viewer radius (its own boat: distance 0)
    t = s, t.viewer = 2;
    assert(FpkWhy(t) == FPK_NOVIEW);   // no fresh viewer table: household
    // 2. FpkPark off the job path: switch off = no ask counted; on with no job = "no job", never the classifier
    const int savedMode = g_fpkMode;
    LONG savedWhy[2][FPK_N];
    memcpy(savedWhy, g_fpkWhy, sizeof(savedWhy));
    u8 obj[16] = {0};
    g_fpkMode = 0;
    assert(!FpkPark(obj, 0) && !FpkPark(obj, 1) && !memcmp(savedWhy, g_fpkWhy, sizeof(savedWhy)));
    g_fpkMode = 1;
    assert(!FpkPark(NULL, 0));
    if (g_async.state != A_RUNNING) {
        assert(!FpkPark(obj, 0) && !FpkPark(obj, 1));
        assert(g_fpkWhy[0][FPK_NOJOB] + g_fpkWhy[0][FPK_OFF] == savedWhy[0][FPK_NOJOB] + savedWhy[0][FPK_OFF] + (GetCurrentThreadId() == g_async.owner ? 1 : 0));
        assert(g_fpkWhy[0][FPK_PARK] == savedWhy[0][FPK_PARK] && g_fpkWhy[1][FPK_PARK] == savedWhy[1][FPK_PARK]);
    }
    g_fpkMode = savedMode;
    memcpy(g_fpkWhy, savedWhy, sizeof(savedWhy));
    // 3. the record rules with the FpPark flag and no job: today's call (-1), nothing queued
    const int disc0 = g_discCount;
    FpkDone(0, -1), FpkDone(1, 1);
    assert(g_fpkRefused[0] >= 1 && g_fpkParked[1] >= 1);
    g_fpkRefused[0]--, g_fpkParked[1]--;
    assert(g_discCount == disc0);
    // 4. forced flushes by caller (log only)
    LONG by[FP2F_N], job[FP2F_N], us[FP2F_N];
    memcpy(by, g_fp2ForcedBy, sizeof(by)), memcpy(job, g_fp2ForcedJob, sizeof(job)), memcpy(us, g_fp2ForcedUs, sizeof(us));
    memset(g_fp2ForcedBy, 0, sizeof(by)), memset(g_fp2ForcedJob, 0, sizeof(job)), memset(g_fp2ForcedUs, 0, sizeof(us));
    Fp2ForcedNote(FP2F_ADD, true, 230000);
    Fp2ForcedNote(FP2F_ADD, false, 0);
    Fp2ForcedNote(FP2F_REMOVE, true, 5000);
    Fp2ForcedNote(FP2F_FULL_UOL, false, 0);
    char b[256];
    Fp2ForcedFmt(b, sizeof(b));
    assert(!strcmp(b, "remove IC 1 (job ran 1, 5 ms), add IC 2 (job ran 1, 230 ms), full FromTool 0 (job ran 0, 0 ms), full UpdateObjectLot 1 (job ran 0, 0 ms)"));
    memcpy(g_fp2ForcedBy, by, sizeof(by)), memcpy(g_fp2ForcedJob, job, sizeof(job)), memcpy(g_fp2ForcedUs, us, sizeof(us));
}

// docs/731 §5: a refused add names its set and counts the cut windows it happened in
static void TestAsSetFull() {
    static AsSet a, b;
    AsSetFullRow savedRows[AS_SETFULL_ROWS];
    memcpy(savedRows, g_asSetFull, sizeof(savedRows));
    const LONG savedOther = g_asSetFullOther, savedCut = g_asCut;
    const LONG capHw = ts3native_caps.r[CAP_ASSET].hw, capFull = ts3native_caps.r[CAP_ASSET].full, capCap = ts3native_caps.r[CAP_ASSET].cap;
    memset(g_asSetFull, 0, sizeof(g_asSetFull));
    g_asSetFullOther = 0;
    AsSetClear(a), AsSetClear(b);
    for (AsU64 id = 1; id <= 3072; id++) assert(AsSetAdd(a, id));
    assert(AsSetAdd(a, 7));  // already in: no refusal
    g_asCut = 100;
    assert(!AsSetAdd(a, 4000) && !AsSetAdd(a, 4001));
    g_asCut = 101;
    assert(!AsSetAdd(a, 4000));
    assert(g_asSetFull[0].s == &a && g_asSetFull[0].n == 3 && g_asSetFull[0].cuts == 2 && !g_asSetFull[1].s);
    for (AsU64 id = 1; id <= 3072; id++) assert(AsSetAdd(b, id << 20));
    assert(!AsSetAdd(b, 5));
    assert(g_asSetFull[1].s == &b && g_asSetFull[1].n == 1 && g_asSetFull[1].cuts == 1 && g_asSetFull[0].n == 3);
    char line[256];
    const int all = AsSetFullFmt(line, sizeof(line));
    assert(all == 4 && strstr(line, "3 (2 cuts)") && strstr(line, "1 (1 cuts)"));
    AsSetClear(a), AsSetClear(b);
    assert(AsSetAdd(a, 4000) && a.n == 1);  // a cleared set takes ids again
    AsSetClear(a);
    memcpy(g_asSetFull, savedRows, sizeof(savedRows));
    g_asSetFullOther = savedOther, g_asCut = savedCut;
    assert(ts3native_caps.r[CAP_ASSET].full == capFull + 4);  // the cap counter still counts every refusal
    ts3native_caps.r[CAP_ASSET].hw = capHw, ts3native_caps.r[CAP_ASSET].full = capFull, ts3native_caps.r[CAP_ASSET].cap = capCap;
}

static void TestCutPoll() {
    TestCutCellPollRule();
    TestCutCellPollLoop();
    TestFpPark();
    TestAsSetFull();
    printf("cut poll: OK (cell loop poll rule and stub part, fp park rule, forced flush callers, asSet refusals by set)\n");
}
