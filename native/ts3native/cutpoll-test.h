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
    const LONG savedPlans = g_ccpPlans, savedEx = g_ccpExempt, savedKeep = g_ccpKeep, savedKept = g_ccpKept;
    const LONGLONG savedCutKey = t_pccCutKey, savedExKey = t_pccExKey;
    t_pccCutKey = t_pccExKey = 0;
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
    for (int i = 0; i < 64; i++) assert(!PccCellLoopCut(0, 0));
    // 2. CutCellPoll on, before the deadline: never a cut
    g_ccpMode = 1;
    t_pccCellTick = 0, t_ccpHostSeen = 0;
    for (int i = 0; i < 64; i++) assert(!PccCellLoopCut(0, 0));
    assert(!t_fbCapHit && !t_jobCapAt);
    // 3. past the deadline, unseen router: the next poll (4th expansion) cuts and marks the job as capped
    t_fbDeadline = PdNow() - 1;
    t_pccCellTick = 0;
    const LONG calls0 = c.cutCalls;
    assert(!PccCellLoopCut(0, 0));  // expansion 1
    assert(!PccCellLoopCut(0, 0));  // 2
    assert(!PccCellLoopCut(0, 0));  // 3
    assert(PccCellLoopCut(0, 0));   // 4: a poll
    // CutCellPoll alone counts in its own numbers, never in CandidateCut's (review r1 #5)
    assert(t_fbCapHit == 1 && t_jobCapAt != 0 && c.cutCalls == calls0 && c.cutPlans == savedC.cutPlans);
    assert(g_ccpCuts == savedCuts + 1 && g_ccpPlans == savedPlans + 1);
    // 4. a managed call of the job since the last poll: the very next expansion polls (and cuts)
    t_pccCellTick = 0;
    assert(!PccCellLoopCut(0, 0));  // expansion 1, no host call
    t_jobHostUs += 1300;         // a door ask ran on the sim thread
    assert(PccCellLoopCut(0, 0));   // expansion 2
    assert(!PccCellLoopCut(0, 0));  // 3: the host time was seen, back to the cadence
    assert(PccCellLoopCut(0, 0));   // 4
    assert(g_ccpPlans == savedPlans + 1);  // the same job: one plan
    // 4b. CutKeepBest (docs/731 §2b): a cut with a best node leaves by the node-cap exit (2), without one by "no path" (1)
    assert(CcpCutExit(false, false) == 1 && CcpCutExit(false, true) == 1 && CcpCutExit(true, false) == 1 && CcpCutExit(true, true) == 2);
    t_pccCellTick = 3;
    assert(PccCellLoopCut(0, 0x1000) == 1 && g_ccpKept == savedKept);  // switch off
    g_ccpKeep = 1, t_pccCellTick = 3;
    assert(PccCellLoopCut(0, 0) == 1 && g_ccpKept == savedKept);       // no best node
    t_pccCellTick = 3;
    assert(PccCellLoopCut(0, 0x1000) == 2 && g_ccpKept == savedKept + 1);
    t_pccCellTick = 0;
    assert(!PccCellLoopCut(0, 0x1000));  // not a poll: the search goes on, whatever the switch says
    g_ccpKeep = 0;
    // 5. household (1) and unknown (0) scope: never cut, counted exempt; a seen NPC (3) past its deadline is cut
    const LONG ex0 = c.cutExempt;
    t_hcScope = 1, t_pccCellTick = 0;
    for (int i = 0; i < 8; i++) assert(!PccCellLoopCut(0, 0));
    assert(g_ccpExempt == savedEx + 1);  // two polls, one plan: counted once (review r1 #5)
    t_hcScope = 0, t_pccCellTick = 0, t_jobT0--;  // another job
    for (int i = 0; i < 8; i++) assert(!PccCellLoopCut(0, 0));
    assert(g_ccpExempt == savedEx + 2 && c.cutExempt == ex0);  // CandidateCut's own count is untouched with it off
    t_hcScope = 3, t_pccCellTick = 3;
    assert(PccCellLoopCut(0, 0));
    // 6. not the worker slot (another thread's job, or no deadline): no cut
    t_hcScope = 2, t_pccCellTick = 3;
    g_pdWkTid = 0;
    assert(!PccCellLoopCut(0, 0));
    g_pdWkTid = GetCurrentThreadId(), t_fbDeadline = 0, t_pccCellTick = 3;
    assert(!PccCellLoopCut(0, 0));
    // 7. CandidateCut alone keeps its 32nd-expansion cadence and ignores managed calls
    g_ccpMode = 0, c.cutMode = 1;
    t_fbDeadline = PdNow() - 1, t_pccCellTick = 0;
    t_jobHostUs += 1300;
    for (int i = 1; i < 32; i++) assert(!PccCellLoopCut(0, 0));
    assert(PccCellLoopCut(0, 0));
    assert(g_ccpCuts == savedCuts + 7);  // steps 3, 4 (two), 4b (three), 5: CandidateCut's own cut is not counted as a poll cut
    assert(c.cutCalls == calls0 + 1 && g_ccpPlans == savedPlans + 2);  // step 7 counts as CandidateCut's; plans: steps 3 and 5
    // 8. CandidateCut on, exempt scope: its own exempt count, once per plan at the loop
    t_hcScope = 1, t_pccCellTick = 0, t_jobT0--;
    for (int i = 0; i < 96; i++) assert(!PccCellLoopCut(0, 0));
    assert(c.cutExempt == ex0 + 1 && g_ccpExempt == savedEx + 2);
    g_ccpPlans = savedPlans, g_ccpExempt = savedEx, g_ccpKeep = savedKeep, g_ccpKept = savedKept;
    t_pccCutKey = savedCutKey, t_pccExKey = savedExKey;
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
    // "parked" only for a record FpPark itself caused (review r1 #4)
    assert(FpkDoneKind(-1, false, false) == FPKD_KEPT && FpkDoneKind(-1, false, true) == FPKD_KEPT);
    assert(FpkDoneKind(1, false, false) == FPKD_NOREC && FpkDoneKind(1, false, true) == FPKD_NOREC);  // duplicate remove: no record
    assert(FpkDoneKind(1, true, true) == FPKD_OWN && FpkDoneKind(1, true, false) == FPKD_PARKED);
    LONG savedDone[2][FPKD_N];
    memcpy(savedDone, g_fpkDone, sizeof(savedDone));
    FpkDone(0, -1, false, false), FpkDone(1, 1, true, false), FpkDone(1, 1, false, false), FpkDone(0, 1, true, true);
    assert(g_fpkDone[0][FPKD_KEPT] == savedDone[0][FPKD_KEPT] + 1 && g_fpkDone[1][FPKD_PARKED] == savedDone[1][FPKD_PARKED] + 1);
    assert(g_fpkDone[1][FPKD_NOREC] == savedDone[1][FPKD_NOREC] + 1 && g_fpkDone[0][FPKD_OWN] == savedDone[0][FPKD_OWN] + 1);
    assert(g_fpkDone[0][FPKD_PARKED] == savedDone[0][FPKD_PARKED]);
    memcpy(g_fpkDone, savedDone, sizeof(savedDone));
    assert(g_discCount == disc0);
    // 3b. FpPark without its call sites is switched off (review r1 #3)
    {
        const int mode0 = g_fpkMode, sites0 = g_pfSitesDone;
        assert(FpkSitesOk(1) && !FpkSitesOk(0) && !FpkSitesOk(-1));
        g_fpkMode = 1, g_pfSitesDone = 1;
        FpkSitesCheck();
        assert(g_fpkMode == 1);
        g_pfSitesDone = -1;
        FpkSitesCheck();
        assert(g_fpkMode == 0);
        g_fpkMode = 1, g_pfSitesDone = 0;
        FpkSitesCheck();
        assert(g_fpkMode == 0);
        FpkSitesCheck();  // off: silent
        g_fpkMode = mode0, g_pfSitesDone = sites0;
    }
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

// docs/731 §5b [AutShadow] WorkOverFullEvery: one full cut per N overflowing cuts, the refused owners carried
static void TestAsWorkOver() {
    // every 1 (default): each overflowing cut is full
    for (LONG cut = 0; cut < 8; cut++) assert(AsWorkOverFull(1, true, cut, cut + 100) && AsWorkOverFull(0, false, cut, 0));
    // every 4: the first overflow is full, then one in four
    bool any = false;
    LONG next = 0, fulls = 0;
    for (LONG cut = 10; cut < 30; cut++)
        if (AsWorkOverFull(4, any, cut, next)) fulls++, any = true, next = cut + 4;
    assert(fulls == 5);  // cuts 10, 14, 18, 22, 26
    assert(AsWorkOverFull(4, true, 0x7FFFFFFF, 0x7FFFFFFE) && !AsWorkOverFull(4, true, 5, 6));
    // the refused owners go into the dirty set, once each; a full dirty set is not asked and no refusal is counted
    static AsSet d;
    static AsCarry c;
    AsSetFullRow savedRows[AS_SETFULL_ROWS];
    memcpy(savedRows, g_asSetFull, sizeof(savedRows));
    const LONG capFull = ts3native_caps.r[CAP_ASSET].full, capHw = ts3native_caps.r[CAP_ASSET].hw;
    AsSetClear(d);
    c.n = c.lost = 0;
    assert(AsSetAdd(d, 9001));
    AsCarryNote(c, 9001), AsCarryNote(c, 9002), AsCarryNote(c, 9003), AsCarryNote(c, 9002);
    LONG lost = -1;
    assert(AsCarryFlush(c, d, &lost) == 2 && !lost && d.n == 3 && AsSetHas(d, 9002) && AsSetHas(d, 9003) && !c.n);
    for (AsU64 id = 1; d.n < 3072; id++) assert(AsSetAdd(d, id << 24));
    AsCarryNote(c, 9002), AsCarryNote(c, 9100), AsCarryNote(c, 9101);
    assert(AsCarryFlush(c, d, &lost) == 0 && lost == 2 && d.n == 3072);  // 9002 is in; two wait for the next full cut
    for (LONG i = 0; i < AS_CARRY_MAX + 5; i++) AsCarryNote(c, 9002);
    assert(c.n == AS_CARRY_MAX && c.lost == 5);
    assert(AsCarryFlush(c, d, &lost) == 0 && lost == 5 && !c.n && !c.lost);
    assert(ts3native_caps.r[CAP_ASSET].full == capFull);
    AsSetClear(d);
    memcpy(g_asSetFull, savedRows, sizeof(savedRows));
    ts3native_caps.r[CAP_ASSET].hw = capHw;
}

// docs/731 §5c: dirty-set refusals by event bit and by window (log only)
static void TestAsDirtyOver() {
    LONG savedEv[AS_DOV_EV];
    for (int i = 0; i < AS_DOV_EV; i++) savedEv[i] = g_asDirtyOverEv[i], g_asDirtyOverEv[i] = 0;
    const LONG sWin = g_asDirtyOverWinRef, sLast = g_asDirtyOverLastRef, sWins = g_asDirtyOverWins, sMax = g_asDirtyOverWinMax,
        sFr = g_asDirtyOverFramesMax;
    g_asDirtyOverWinRef = g_asDirtyOverLastRef = g_asDirtyOverWins = g_asDirtyOverWinMax = g_asDirtyOverFramesMax = 0;
    AsDirtyOverEvNote(1u << 5), AsDirtyOverEvNote(1u << 5), AsDirtyOverEvNote(1u << 8), AsDirtyOverEvNote(1u << 0);
    assert(g_asDirtyOverEv[5] == 2 && g_asDirtyOverEv[8] == 1 && g_asDirtyOverEv[0] == 1 && g_asDirtyOverEv[1] == 0);
    assert(g_asDirtyOverWinRef == 4);
    AsDirtyOverEvNote(0x200);  // no such event bit: a window refusal, no event row
    assert(g_asDirtyOverWinRef == 5);
    for (int i = 0; i < AS_DOV_EV; i++) assert(i == 5 || i == 8 || i == 0 ? g_asDirtyOverEv[i] > 0 : g_asDirtyOverEv[i] == 0);
    g_asDirtyOverLastRef = 5, g_asDirtyOverWinRef = 0;  // what the cut does under the lock
    AsDirtyOverWinEnd(40);
    assert(g_asDirtyOverWins == 1 && g_asDirtyOverWinMax == 5 && g_asDirtyOverFramesMax == 40 && !g_asDirtyOverLastRef);
    AsDirtyOverWinEnd(900);  // a window with no refusal: not counted, its length not kept
    assert(g_asDirtyOverWins == 1 && g_asDirtyOverFramesMax == 40);
    g_asDirtyOverLastRef = 2;
    AsDirtyOverWinEnd(3);
    assert(g_asDirtyOverWins == 2 && g_asDirtyOverWinMax == 5 && g_asDirtyOverFramesMax == 40);
    for (int i = 0; i < AS_DOV_EV; i++) g_asDirtyOverEv[i] = savedEv[i];
    g_asDirtyOverWinRef = sWin, g_asDirtyOverLastRef = sLast, g_asDirtyOverWins = sWins, g_asDirtyOverWinMax = sMax,
        g_asDirtyOverFramesMax = sFr;
}

// review r5 F4: the vouch note is one word
static void TestDmxNoteWord() {
    const uint32_t h = 0x9E3779B1u, y = 0x12345678u;
    assert(DsNoteWordVouches(DsNoteWord(h, true), h) && !DsNoteWordVouches(DsNoteWord(h, false), h));
    assert(!DsNoteWordVouches(DsNoteWord(y, true), h));  // another ask's vouch
    assert(!DsNoteWordVouches(DsNoteWord(h + 1, true), h) && !DsNoteWordVouches(DsNoteWord(h ^ 1, true), h));  // the low bit counts
    assert(!DsNoteWordVouches(0, h) && !DsNoteWordVouches(0, 0) && !DsNoteWordVouches(0, 1));  // cleared: never vouched
    assert(DsNoteWord(0, true) == 1 && DsNoteWordVouches(1, 0));
    const LONG saved = g_dmxNote;
    DWORD key[9] = {1, 2, 3, 4, 5, 6, 7, 8, 9};
    const DWORD kh = DsNoteHashKey((const uint32_t*)key);
    DmxNoteClear();
    assert(!DmxNoted(key));
    assert(DmxScriptOp(kh, 3) == 1 && DmxNoted(key));   // vouched for this ask
    assert(DmxScriptOp(kh, 4) == 1 && !DmxNoted(key));  // answered, not vouched
    assert(DmxScriptOp(kh ^ 0x100, 3) == 1 && !DmxNoted(key));  // a later ask's vouch: one word, so never (its verdict, our hash)
    DmxNoteClear();
    assert(!DmxNoted(key));
    InterlockedExchange(&g_dmxNote, saved);
}

static void TestCutPoll() {
    TestAsWorkOver();
    TestAsDirtyOver();
    TestDmxNoteWord();
    TestCutCellPollRule();
    TestCutCellPollLoop();
    TestFpPark();
    TestAsSetFull();
    printf("cut poll: OK (cell loop poll rule and stub part, fp park rule, forced flush callers, asSet refusals by set)\n");
}
