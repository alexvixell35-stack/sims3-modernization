// [RouteAsync] PlanDeadlineMs / PlanDeadlineOwnMs (docs/164 §4 D1-D4) and FailMemo (D5), docs/164 §7, counters v99. Included by
// ts3native.cpp after earlyout.cpp and replandedupe.cpp (RdRun), before routephases.cpp (RjpOwner takes our trampolines).
//
// D1-D4: one wall deadline per sim-thread sync plan (a "session"), opened at the outermost of
//   - SyncIc, the route IC's sync path (the whole IC: goal step, every nested Route_PlanLocked, result mapping). Deadline by
//     reason: NoStart / Foreign (no own task: docs/141 classes b and c, ThreadedObjects, alarms, resets, other Sims' tasks) =
//     pdUs; any other reason (the route Sim's own task could not go async: NoYield, QueueFull, M1*, Unstarted, ...) = pdOwnUs,
//     0 by default = never cut (a route the Sim must take is not failed for time);
//   - CallPlanBudget on the sim thread with no session open (Replan / PlanFromPoint / ReplanFromPosition with A10 off, any other
//     non-IC sim plan) = pdUs. The goal step of such a plan runs before Route_PlanLocked, outside the session.
//   docs/164 §7.8 (0.36.78): an exempt sync IC (own task with pdOwnUs 0, or a stuck-check round whose own START carried a tag
//   but no probe mark = the last round, the only one that resets, as KindDeadlines' kdExemptSc) runs with t_pdNoCut set, so
//   its nested Route_PlanLocked opens no pdUs session either (before, those plans were cut at pdUs through CallPlanBudget).
// Past the deadline every search of the plan answers the way the game's own no-path exit does, so the planner's own failure
// handling runs and the plan ends as an ordinary failed plan (the script callers already handle that):
//   world A* 0x676260 (D1; D2 = every later candidate of the goal-lot entry loop 0x65F809 and open-ground loop 0x65FB99 /
//     0x65FDA5): the built FbJobCapMs path. The session sets t_fbDeadline; CallPlanBudget gives each Route_PlanLocked a Budget
//     with it; BudgetStep reads the clock on every 4th cost call (the first included) and from then on every edge costs the
//     wall, the open list drains through the A*'s "open list empty" exit 0x676BF7 (b.capped stays set for that Route_PlanLocked)
//   cell A* 0x61E500 (D3; lot legs D4 through it: LotPlan_Inner takes its own code-5 path, LotPlan 0x6410B0 its own retry per
//     goal room, each retry cut again): the A*'s empty-start-set exit (0x61E53C je 0x61E62F): [this+0x24] = 0, AL = 0,
//     ret 0x18, nothing else written [verified disassembly, Steam 1.67]
//   water 0x671930 (D4): its "not the same water body" exit (0x671948 ja 0x671B98): out vector (arg 9) end = begin, AL = 0,
//     ret 0x24 [verified disassembly]
// Not cut (no exact no-write exit, or not a search; docs/164 §7.2): portal A* 0x63E340 (writes its context fields before any
// exit), LotPlan 0x6410B0 itself (PathPlanner_PlanHierarchical hands its out indices to 0x650950 whatever the code), one cell
// A* already running (bounded by the game's 64,000-node cap), LotGraph_Build, pending lot updates, post pass / insert (success
// path only), the IC's goal step and script callbacks.
// A plan that finishes before its deadline runs exactly as before: the stubs pass (one thread compare), the cost stubs read
// the clock every 4th call. With a deadline, SyncCapMs's node clock is not used inside that plan (CallPlanBudget: dl wins).
//
// docs/178 T1 [RouteAsync] FbJobDeadline=1 (counters v103 fbjd*, runtime switch fbjdMode): the same two entry stubs also answer
// the route worker while it runs a foreign (FallbackAsync) job whose FbJobCapMs deadline is set (t_fbDeadline from the job's
// start, ServeAsync; g_pdWkTid = the worker's id for that job only). Before, only the world A* cost stubs read that deadline,
// so a foreign job that spent its time in cell A* (SV crowds: 2.08 s) was never cut. Past the deadline each further cell A* /
// water search takes the exit above; the job's IC continues through the game's own failure handling and its failed result
// is collected like any failed job (IcCollect copies j->result), as with the world A* cap. Own and A10 jobs: no deadline.
//
// docs/163 §10 (ts3fixes stuckcheckcap): a stuck-check probe job (own START right after a PROBE mark, ts3native.cpp
// ScProbeMark) takes the same worker slot with PlanDeadlineMs as its deadline (t_scProbe), whatever fbjdMode says.
//
// D5 FailMemo: replandedupe.cpp's RdRun with kind 0 on SyncIc's Plan call (CallIc, t_fmSync): a repeat of a FAILED plan within
// 500 ms with the same follower, goal, start within 10 cm, route state as that plan left it and no routing write since is
// answered with that plan's result bytes.

static int g_ufIni;  // docs/202 [UnseenFallback] Enabled as read (unseenfb.cpp, included after this file)
static void ReadUnseenFallback(const wchar_t* ini);
static void UfInstalled();
static void* g_pdOrig[2];          // trampolines: [0] cell A*, [1] water ([RouteJobPhases] puts its stubs here, RjpOwner)
static volatile DWORD g_pdTid;     // the sim's id while its session has a deadline (the entry stubs' thread compare), else 0
static int g_fmIni;                // [RouteAsync] FailMemo as read
static int g_fbjdIni;              // [RouteAsync] FbJobDeadline as read (docs/178 T1)
static int g_cwIni;                // [RouteAsync] ClosestWpsCut as read (0 off, 1 cut, 2 count only)
static int g_cwsIni;               // [RouteAsync] ClosestWpsSyncCut as read (docs/657 §3: 0 off, 1 on)
struct PdSess {
    bool open;
    int entry;                     // 0 IC, 1 Route_PlanLocked
    LONGLONG t0, dl, savedDl;
    LONG skip[2], capped;
    bool scLast;                   // a stuck-check last round's IC ran nested in this session (could not be exempted)
    char ent[48];
    DWORD handle;
    bool ceil;                     // docs/197 §7: runs under KdSeenCeilMs instead of the caps below
    LONG wouldUs;                  // that plan's old cap (us), <= 0 = none
    LONG scope;                    // docs/663: the router's scope at the session's open (KdScopeTag; 0 unknown = household)
};
static __declspec(thread) PdSess t_pd;
static DWORD g_pdMinute, g_pdLinesMin;

// docs/197 [RouteAsync] KindDeadlines=1 (counters v134 kd*, runtime switch kdMode): every worker job gets the deadline of its
// kind (ini per kind, ms from the job's start; 0 = that kind is never cut), through the same exits as FbJobDeadline: world A*
// cost stubs (CallPlanBudget reads t_fbDeadline), cell A* / water entry stubs on the worker slot (g_pdWkTid). A cut job's IC
// runs on through the game's own failure handling and its failed result is collected like any failed job: the script caller
// sees an ordinary failed plan (route-fail reaction, interaction retries or cancels, caller's own retry).
// Behaviour guards: (1) per-follower backoff: a follower (route +0x40/+0x44, read at START) whose job was cut within 10 s gets
// the next job's deadline doubled, after a second cut its next job runs uncut; a success resets it. So a route a Sim must take
// fails for time at most twice in a row, then plans as without the switch. (2) An own job with a stuck-check tag but no probe
// mark (the last round, the only one that resets) is never cut (kdExemptSc). (3) The probe kind (stuck-check rounds before
// the last) has no backoff: ts3fixes stuckcheckcap already plans the last round uncut.
// Not distinguished here (no field in the job): car / boat drivers, NRaas GoHere, crowds: they are own or foreign jobs by START.
// P5/P6 clone runs (p5.cpp) read only a foreign job's deadline: with [RouteSnap] Mode=2 an own clone job is not cut (off in release).
// docs/321 H2: 64 follower rows to start; a new follower takes a free row, else the row cut longest ago once that cut is older
// than kKdStuckMs (no rule reads it then: the same pick as before), else the table doubles (up to g_kdCapMax), so a follower
// cut in the last 30 s keeps its backoff on a world with more Sims. Only at the ceiling a live row is evicted (CAP_KD full).
enum { KD_PLAN, KD_REPLAN, KD_PFP, KD_RFP, KD_A10F, KD_FGN, KD_PROBE, KD_N };
static const wchar_t* const kKdIniKey[KD_N] = {L"KdOwnPlanMs", L"KdOwnReplanMs", L"KdOwnPlanFromPointMs", L"KdOwnReplanFromPositionMs",
                                               L"KdA10ForeignMs", L"KdForeignPlanMs", L"KdProbeMs"};
static const int kKdDefMs[KD_N] = {250, 250, 250, 250, 200, 200, 180};  // docs/197 §3
static const char* const kKdName[KD_N] = {"own Plan", "own Replan", "own PlanFromPoint", "own ReplanFromPosition", "A10 foreign",
                                          "foreign Plan", "probe"};
static int g_kdIni;
// docs/197 §7 [RouteAsync] KdUnseenForeignCap (next version, default 0): a foreign job (no Sim of its own waits on it) of a
// follower known unseen never runs uncut by the backoff; it keeps the doubled deadline. Uncut, a failing one held +0x918 for
// up to 21 s (Isla Paradiso, 2026-11-12: 85 such jobs >= 1 s in 7 of 118 logs, all foreign, all unseen).
// 2 = own kinds of an unseen follower too (next version, docs/264 §1 (b)): uncut, failing own Plans ran up to 4.6 s (23 jobs
// >= 1 s in 11 of 62 test games on 0.36.253+, 2026-11-13/14; 10.5 s with an 11 s locomotion lock wait on a local build); level-2
// own retries that succeeded took 45 ms median, 525 ms max (49 in 20 games).
static int g_kdUfCap;
static volatile LONG g_kdUfCapLines;
static const DWORD kKdWinMs = 10000, kKdStuckMs = 30000;
static const int kKdRows = 64;
struct KdRow { u64 id; DWORD cutTick; LONG level, pending; DWORD cutH; u64 cutGoal; };  // level = cuts in a row (1 doubled, 2 uncut); pending = a cut not yet followed; cutH / cutGoal = that job (routefail retry)
static KdRow g_kdTab0[kKdRows];
static KdRow* g_kdTab = g_kdTab0;  // g_kdTab0 or a heap block; replaced only under g_kdLock exclusive
static int g_kdCap = kKdRows, g_kdCapMax = 4096;  // 4096 rows = 160 KB; selftest lowers the ceiling
static SRWLOCK g_kdLock = SRWLOCK_INIT;
static __declspec(thread) bool t_kdUncut;  // this job runs uncut because of its follower's backoff
// docs/197 §7 [RouteAsync] KdExemptSeen: a job of a Sim the player can see never gets a KindDeadlines cut (player report 2026-11-07:
// 6 of 12 active-Sim no-paths followed a cut). Scope = UfWhy: ts3fixes sends the answer per route right before START (UserDiag ops
// 10 seen, 11 unseen or not a Sim or ts3fixes' own check, 12 plan over, lo = route handle). Unknown (no answer) = household (docs/249),
// every kind; only a route known unseen or marked keeps its cuts. Exempt jobs and sync plans get KdSeenCeilMs instead (a
// job with no deadline holds +0x918 as long as it runs, a sync plan freezes the sim thread). Op 13 = a seen NPC (scope 3): exempt
// the same, but its ceiling is KdSeenNpcCeilMs. Household, unknown and no-answer scopes stay at KdSeenCeilMs.
static __declspec(thread) LONG t_kdExemptUs;  // this job is exempt: the deadline it would have had
static __declspec(thread) LONG t_kdJobScope;  // worker: the running job's scope, 2 = unseen
static bool KdExempt(const AsyncJob* j) {
    // docs/249: cut only a route known unseen or MARKed unseen by ts3fixes (uf, its own channel). No scope answer yet (session
    // start, older ts3fixes package) = unknown = household: exempt (rc1110b; before, every route was cut as in v0.2.8)
    return ts3native_counters.kdExMode == 1 && !j->uf && j->kdScope != 2;
}
static LONG KdCeilUs(LONG scope) { return scope == 3 ? ts3native_counters.kdNpcCeilUs : ts3native_counters.kdCeilUs; }
static DWORD g_kdScopeH;
static LONG g_kdScope, g_kdScopeIa;
// sim thread (UdTextMsg): this route's scope, good for its next START only; ia = the routefail interaction id sent with it (RfIaName)
static void KdScopeSet(DWORD handle, LONG scope, LONG ia) { g_kdScopeH = handle, g_kdScope = scope, g_kdScopeIa = ia, ts3native_counters.kdScopeN++; }
static LONG RfIaPeek(DWORD handle) { return handle && g_kdScopeH == handle ? g_kdScopeIa : 0; }  // START, before KdScopeTake
static LONG KdScopePeek(DWORD handle) { return handle && g_kdScopeH == handle ? g_kdScope : 0; }  // docs/288 §4
static LONG KdScopeTake(DWORD handle) {
    const LONG s = handle && g_kdScopeH == handle ? g_kdScope : 0;
    g_kdScopeH = 0;
    return s;
}
static void KdScopeClear(DWORD handle) { if (g_kdScopeH == handle) g_kdScopeH = 0; }  // the plan is over: not an answer for a later plan
static __declspec(thread) bool t_kdSeen, t_kdNpc;  // this sync plan's scope was known (log only); it is a seen NPC's
// docs/197 §7 [RouteAsync] KdCutCamRecheck: a cut of a route known unseen tests its start and goals against the camera of the last sim
// pass, because the scope was read once, at START. The worker may not call the frustum query, so this is the reach rule only, in xz:
// never farther than the 3D distance of UfSphereUnseen, so it can only hold more than that rule. In view or no fresh snapshot = no cut:
// the job or plan runs on to the NPC ceiling (scope 2 is never household). One test per job or plan, at its first cut; a hold is not retested.
// Stale: 1 s, above every kind deadline (backoff doubled = 500 ms), because the sim stops publishing while it waits on the job's +0x918.
// "Held" = not cut: the job or plan simply runs on, as a seen NPC's does under KdExemptSeen (same KdSeenNpcCeilMs, same exempt
// records); nothing waits on the sim thread that a seen Sim's job would not make it wait for. Mode 2 = mode 1, plus: if that
// ceiling still cuts it, VIEW? (0x83 optLo 4, asked by ts3fixes after CUT? answered 1) answers 1, so ts3fixes skips its unseen-only
// recovery (teleport, no-retry window, not-a-failure) as for a seen NPC's ceiling cut. Older ts3fixes never asks.
static const LONG kKdCamStaleMs = 1000;
static void UfCamFresh();
static bool KdCamRead(KdCamSnap* out) {
    for (int i = 0; i < 8; i++) {
        const LONG s = g_kdCamSeq;
        if (!s || (s & 1)) { YieldProcessor(); continue; }
        _ReadWriteBarrier();
        *out = g_kdCam;
        _ReadWriteBarrier();
        if (g_kdCamSeq == s) return true;
    }
    return false;
}
static bool KdCamInView(const KdCamSnap& c, const float (*p)[2], LONG n) {
    if (c.reach >= kUfWideReachM) return true;
    const float r = c.reach + kUfSimRadiusM;
    for (LONG i = 0; i < n; i++)
        for (int k = 0; k < 2; k++) {
            const float* q = k ? c.tgt : c.pos;
            const float dx = p[i][0] - q[0], dz = p[i][1] - q[2];
            if (dx * dx + dz * dz < r * r) return true;
        }
    return false;
}
// shortcut: the first KD_CAM_PTS - 1 goals; a plan with more tests those only. Records: 64 bytes, x +0, z +8 (P4TieN, docs/99 §4.1)
static void KdCamPlanArgs(const int* starts, const int* goals) {
    LONG n = 0;
    const u8* s = (const u8*)(uintptr_t)starts[0];
    const u8* e = (const u8*)(uintptr_t)starts[1];
    if (s && e >= s + 64) t_kdCamP[n][0] = *(const float*)s, t_kdCamP[n][1] = *(const float*)(s + 8), n++;
    s = (const u8*)(uintptr_t)goals[0], e = (const u8*)(uintptr_t)goals[1];
    for (; s && s + 64 <= e && n < KD_CAM_PTS; s += 64) t_kdCamP[n][0] = *(const float*)s, t_kdCamP[n][1] = *(const float*)(s + 8), n++;
    t_kdCamN = n;
}
static void KdCamJobArm() { t_kdCam = t_fbDeadline && t_kdJobScope == 2 ? 1 : 0, t_kdCamN = 0, t_kdCamNote = 0, t_kdCamView = 0; }
// past a deadline (BudgetStep, PdWorkerSkip, PdSkip): false = cut as ever; true = no cut, *dl = the deadline now in force
static bool KdCamHold(LONGLONG now, LONGLONG* dl) {
    if (!t_kdCam) return false;
    if (t_kdCam == 2) return *dl = t_kdCamDl, now < t_kdCamDl;
    Ts3nCounters& k = ts3native_counters;
    const bool act = k.kdCamMode >= 1, viewAsk = k.kdCamMode == 2;
    const LONGLONG t0 = t_pd.open ? t_pd.t0 : t_jobT0, ceil = t0 + (LONGLONG)k.kdNpcCeilUs * g_qpf.QuadPart / 1000000;
    if (!t_kdCamN) {  // before the IC's first plan: no points yet, the next cut point asks again; the ceiling still holds
        if (viewAsk) t_kdCamView = 1;  // untestable counts as in view, also for the cut at the ceiling
        if (act && now < ceil) return true;
        t_kdCam = 0;
        return false;
    }
    t_kdCam = 0;
    InterlockedIncrement(&k.kdCamChecks);
    if (act && t_pd.open) UfCamFresh();  // a sync plan: the sim publishes nothing while it plans, and this is the sim
    KdCamSnap c;
    const bool fresh = KdCamRead(&c) && (now - c.at) * 1000 < kKdCamStaleMs * g_qpf.QuadPart;
    if (fresh && !KdCamInView(c, t_kdCamP, t_kdCamN)) { t_kdCamView = 0; return false; }  // unseen after all: recovery as ever
    if (!fresh) InterlockedIncrement(&k.kdCamStale);
    t_kdCamNote = fresh ? (act ? 1 : 3) : (act ? 2 : 4);
    if (viewAsk) t_kdCamView = 1;  // a later ceiling cut of this job or plan answers VIEW? 1
    if (!act) { if (fresh) InterlockedIncrement(&k.kdCamWould); return false; }
    if (fresh) InterlockedIncrement(&k.kdCamHeld);
    if (now >= ceil) return false;
    const LONG wouldUs = (LONG)((*dl - t0) * 1000000 / g_qpf.QuadPart);
    t_kdCam = 2, t_kdCamDl = *dl = t_fbDeadline = ceil;
    t_ufHostLateQ = 0;  // docs/202 §3.1.1: waits so far lie before the new deadline
    if (t_pd.open) {  // from here on it reads as an exempt plan or job: ceiling lines and would-cut records
        t_pd.wouldUs = wouldUs, t_pd.dl = ceil, t_pd.ceil = true, t_kdNpc = true;
    } else {
        t_kdExemptUs = t_fbCapUs, t_fbCapUs = k.kdNpcCeilUs;
    }
    return true;
}
// sim thread: the ceiling of this sync plan, 0 = its usual caps. handle 0 = non-IC plan: the plan ts3fixes is running. Unknown = exempt,
// also with no scope answer from ts3fixes yet (session start, older package): household, as KdExempt (rc1110c)
static LONG KdSyncCeilUs(DWORD handle) {
    const Ts3nCounters& k = ts3native_counters;
    if (k.kdExMode != 1 || k.pdMode != 1 || t_pd.open) return 0;
    const LONG s = g_kdScopeH && (!handle || g_kdScopeH == handle) ? g_kdScope : 0;
    if (s == 2) return 0;
    t_kdSeen = s != 0, t_kdNpc = s == 3;
    return KdCeilUs(s);
}
// ReplanDedupe's repeat after footprint writes (docs/249): not proven exact, so only for a route known unseen (scope 2 or a ts3fixes
// mark, t_kdJobScope). No scope answer yet = unknown = household: not known unseen (rc1110c)
static bool KdKnownUnseen(DWORD handle) {
    if (ts3native_counters.kdExMode != 1) return true;
    return t_kdJobScope ? t_kdJobScope == 2 : g_kdScopeH == handle && g_kdScope == 2;
}

// docs/264 (issue #338) [RouteAsync] KdUncutCeilMs: the never-freeze-forever guard. A route job that would run with no deadline
// at all (KindDeadlines backoff level 2, a stuck-check or watchdog-tagged job, a kind set to 0 ms, KindDeadlines off for an own
// job) holds +0x918 for as long as it plans, and the sim thread waits for all of it at its next acquire (LockAcquireAsync; JobYield
// cannot reach those waits). Such a job gets this one long ceiling, every scope, household included: a crash guard (CLAUDE.md),
// not a cut rule. It ends through the existing deadline exits (world A* cost stubs, cell / water stubs), so its IC runs the
// game's own failure handling and the job releases +0x918 as any cut job does. A job with any other deadline keeps it.
// The 5-300 s clamp is the ini (player) range only; UcCapUs uses kdUncutCeilUs as it is, so native_set kduncutceilus can test-lower it
static LONG UcIniUs(int ms) { return ms <= 0 ? 0 : Clamp(ms, 5000, 300000) * 1000; }
static LONG UcCapUs(LONG capUs) {
    const Ts3nCounters& k = ts3native_counters;
    return capUs || k.kdUncutMode != 1 || k.kdUncutCeilUs <= 0 ? capUs : k.kdUncutCeilUs;
}
// worker, after the job (t_ucJob still set): a capped job under the ceiling hit it (it had no other deadline)
static void UcJobEnd(const AsyncJob* j, bool capped, LONG us) {
    if (!t_ucJob || !capped) return;
    Ts3nCounters& k = ts3native_counters;
    InterlockedIncrement(&k.kdUncutHit);
    Max(&k.kdUncutMaxUs, us);
    const LONG c = k.kdUncutCeilUs;
    Log("[RouteAsync] uncut ceiling hit job=%08lX us=%ld scope=%s, %s START, IC kind %d, kd kind %d: route plan cancelled after %ld.%ld s (KdUncutCeilMs)",
        j->handle, us, KdScopeTag(j->uf ? 2 : j->kdScope), j->fb ? "foreign" : j->af ? "A10 foreign" : "own", j->kind, t_kdKind - 1, c / 1000000, c / 100000 % 10);
}
static void ReadKindDeadlines(const wchar_t* ini) {
    Ts3nCounters& k = ts3native_counters;
    g_kdIni = Clamp(GetPrivateProfileIntW(L"RouteAsync", L"KindDeadlines", 0, ini), 0, 1);
    k.kdExMode = Clamp(GetPrivateProfileIntW(L"RouteAsync", L"KdExemptSeen", 1, ini), 0, 1);
    k.kdCeilUs = Clamp(GetPrivateProfileIntW(L"RouteAsync", L"KdSeenCeilMs", 10000, ini), 1000, 60000) * 1000;
    k.kdNpcCeilUs = Clamp(GetPrivateProfileIntW(L"RouteAsync", L"KdSeenNpcCeilMs", 2000, ini), 1000, 60000) * 1000;
    k.kdCamMode = Clamp(GetPrivateProfileIntW(L"RouteAsync", L"KdCutCamRecheck", 0, ini), 0, 2);
    g_pfMode = Clamp(GetPrivateProfileIntW(L"RouteAsync", L"PlayerFirst", 0, ini), 0, 2);  // docs/631
    if (g_pfMode) Log("route async: PlayerFirst=%ld: queued jobs of player-ordered routes (ts3fixes playerfirst) run first (docs/631)%s", g_pfMode,
                      g_pfMode == 1 ? "; an unmarked job is passed at most 8 times, a replan after a failed job keeps START order (docs/631 §5)" : "; no limits");
    g_kdUfCap = Clamp(GetPrivateProfileIntW(L"RouteAsync", L"KdUnseenForeignCap", 0, ini), 0, 2);
    if (g_kdUfCap) Log("route async: KdUnseenForeignCap=%d: %s jobs of unseen followers keep the doubled deadline at backoff level 2 (docs/197 §7)",
                       g_kdUfCap, g_kdUfCap == 2 ? "foreign and own" : "foreign");
    for (int i = 0; i < KD_N; i++) {
        const int ms = GetPrivateProfileIntW(L"RouteAsync", kKdIniKey[i], kKdDefMs[i], ini);
        k.kdUs[i] = ms > 0 ? Clamp(ms, 50, 60000) * 1000 : 0;
    }
    if (g_kdIni)
        Log("route async: KindDeadlines=1 own Plan %ld Replan %ld PlanFromPoint %ld ReplanFromPosition %ld, A10 foreign %ld, foreign "
            "Plan %ld, probe %ld ms", k.kdUs[0] / 1000, k.kdUs[1] / 1000, k.kdUs[2] / 1000, k.kdUs[3] / 1000, k.kdUs[4] / 1000,
            k.kdUs[5] / 1000, k.kdUs[6] / 1000);
    Log("route async: KdExemptSeen=%ld KdSeenCeilMs=%ld KdSeenNpcCeilMs=%ld KdCutCamRecheck=%ld", k.kdExMode, k.kdCeilUs / 1000, k.kdNpcCeilUs / 1000, k.kdCamMode);
    // docs/264 (issue #338): 0 = off, else 5-300 s; the player-facing setting (ini comment and README say what a player sees)
    k.kdUncutCeilUs = UcIniUs(GetPrivateProfileIntW(L"RouteAsync", L"KdUncutCeilMs", 30000, ini));
    k.kdUncutMode = k.kdUncutCeilUs > 0 ? 1 : 0;
    if (k.kdUncutMode)
        Log("[RouteAsync] KdUncutCeilMs=%ld: a route plan with no other deadline is cancelled after %ld.%ld s and treated as a failed route "
            "(route plan cancelled after %ld.%ld s (KdUncutCeilMs))", k.kdUncutCeilUs / 1000, k.kdUncutCeilUs / 1000000, k.kdUncutCeilUs / 100000 % 10,
            k.kdUncutCeilUs / 1000000, k.kdUncutCeilUs / 100000 % 10);
    else
        Log("[RouteAsync] KdUncutCeilMs=0: no ceiling, a route plan with no other deadline runs until it ends (as before docs/264)");
}
static void KdInstalled() {  // after PdInstallAt: world A* through the cost stubs, cell A* and water through the entry stubs
    Ts3nCounters& k = ts3native_counters;
    k.kdReady = k.budgetReady && g_pdOrig[0] && g_pdOrig[1] ? 1 : 0;
    k.kdMode = k.kdReady;
    Log("%s kind deadlines: ready %ld (needs the cost stubs and both entry stubs), mode %ld", k.kdReady ? "OK  " : "FAIL", k.kdReady,
        k.kdMode);
}
static LONG ScProbeUs() {
    const Ts3nCounters& k = ts3native_counters;
    return k.kdMode == 1 && k.kdReady ? k.kdUs[KD_PROBE] : k.pdUs;
}
static int KdKind(const AsyncJob* j) { return j->probe ? KD_PROBE : j->fb ? KD_FGN : j->af ? KD_A10F : j->kind & 3; }
// sim thread (START, stuck-check mark): the route's follower id, 0 = no route or no follower
static u64 KdFollower(DWORD handle) {
    __try {
        const u8* rm = *g_orRmSlot;
        const u8* route = rm && handle ? g_orRoute(rm, NULL, handle) : NULL;
        return route ? *(const u64*)(route + 0x40) : 0;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return 0;
    }
}
// caller holds g_kdLock (shared for add = false; add needs it exclusive); add = take a free row, else the one cut longest
// ago if that cut is stale, else grow (docs/321 H2)
static KdRow* KdFind(u64 id, bool add) {
    KdRow* victim = &g_kdTab[0];
    for (int i = 0; i < g_kdCap; i++) {
        KdRow& r = g_kdTab[i];
        if (r.id == id) return &r;
        if (victim->id && (!r.id || (LONG)(r.cutTick - victim->cutTick) < 0)) victim = &r;
    }
    if (!add) return NULL;
    if (victim->id) {  // no free row
        const DWORD now = GetTickCount();
        LONG live = 0;
        for (int i = 0; i < g_kdCap; i++) live += now - g_kdTab[i].cutTick < kKdStuckMs;
        CapSee(CAP_KD, live + 1, g_kdCap);
        if (now - victim->cutTick < kKdStuckMs) {  // the oldest cut still counts: grow rather than drop its backoff
            const int cap = g_kdCap * 2 > g_kdCapMax ? g_kdCapMax : g_kdCap * 2;
            KdRow* t = cap > g_kdCap ? (KdRow*)HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, sizeof(KdRow) * cap) : NULL;
            if (t) {
                memcpy(t, g_kdTab, sizeof(KdRow) * g_kdCap);
                if (g_kdTab != g_kdTab0) HeapFree(GetProcessHeap(), 0, g_kdTab);
                victim = &t[g_kdCap];
                g_kdTab = t, g_kdCap = cap;
            } else CapFull(CAP_KD);  // ceiling: the old eviction
        }
    }
    memset(victim, 0, sizeof(*victim));
    victim->id = id;
    return victim;
}
// worker, before the job's IC: its deadline in us (0 = uncut), -1 = KindDeadlines off (the old rules apply)
static LONG KdJobBegin(const AsyncJob* j) {
    Ts3nCounters& k = ts3native_counters;
    t_kdKind = 0, t_kdWhy = UCW_NONE, t_kdUncut = false, t_kdExemptUs = 0, t_kdJobScope = j->uf ? 2 : j->kdScope;
    static LONG noScope;
    static LONG lastExMode = -1;  // the KdExemptSeen switch flipped (native_set / --ab): one line, so a log reads by arm
    if (InterlockedExchange(&lastExMode, k.kdExMode) != k.kdExMode) Log("route async: KdExemptSeen switch now %ld (cuts so far unknown %ld seen %ld unseen %ld, exempt %ld)", k.kdExMode, k.kdCutUnk, k.kdCutSeen, k.kdCutUnseen, k.kdExempt);
    static LONG lastCamMode = -1;  // the same for KdCutCamRecheck
    if (InterlockedExchange(&lastCamMode, k.kdCamMode) != k.kdCamMode) Log("route async: KdCutCamRecheck switch now %ld (checks %ld held %ld stale %ld would hold %ld)", k.kdCamMode, k.kdCamChecks, k.kdCamHeld, k.kdCamStale, k.kdCamWould);
    if (ts3native_counters.kdExMode == 1 && !ts3native_counters.kdScopeN && !InterlockedExchange(&noScope, 1)) Log("route seen exempt: no scope answer from ts3fixes yet (session start or old package), unmarked routes exempt as household");
    if (k.kdMode != 1 || !k.kdReady) {  // docs/249: FbJobCapMs and the probe's PlanDeadlineMs (KindDeadlines off): the same rule
        const LONG old = j->fb && k.fbjcMode == 1 ? k.fbjcCapUs : j->probe && !j->fb ? k.pdUs : 0;
        if (!old || !KdExempt(j)) return -1;
        InterlockedIncrement(&ts3native_counters.kdExempt);
        t_kdExemptUs = old;
        return KdCeilUs(j->kdScope);
    }
    const int kind = KdKind(j);
    t_kdKind = kind + 1;
    if (kind != KD_PROBE && j->sc) {  // a stuck-check round without the probe mark: the last one, the only one that resets
        InterlockedIncrement(&k.kdExemptSc);
        t_kdWhy = j->sc & 0x400 ? UCW_WATCHDOG : UCW_SCLAST;  // docs/264 §1 (a): the watchdog tag lands here too
        return 0;
    }
    LONG us = k.kdUs[kind];
    if (!us) return t_kdWhy = UCW_KIND0, 0;
    if (KdExempt(j)) {
        InterlockedIncrement(&k.kdExempt);
        t_kdExemptUs = us;
        return KdCeilUs(j->kdScope);
    }
    LONG level = 0;
    if (kind != KD_PROBE && j->kdId) {
        AcquireSRWLockShared(&g_kdLock);
        const KdRow* r = KdFind(j->kdId, false);
        if (r && GetTickCount() - r->cutTick < kKdWinMs) level = r->level;
        ReleaseSRWLockShared(&g_kdLock);
    }
    if (level >= 2 && g_kdUfCap && t_kdJobScope == 2 && (kind == KD_FGN || kind == KD_A10F || g_kdUfCap == 2)) {  // KdUnseenForeignCap
        level = 1;
        if (InterlockedIncrement(&g_kdUfCapLines) <= 20)
            Log("route async: KdUnseenForeignCap: route %08X (%s, follower unseen) keeps %ld ms at backoff level 2 instead of running uncut",
                j->handle, kKdName[kind], us * 2 / 1000);
    }
    if (level >= 2) {
        InterlockedIncrement(&k.kdBackoff[1]);
        t_kdUncut = true;
        t_kdWhy = UCW_BACKOFF;
        return 0;
    }
    if (level == 1) {
        InterlockedIncrement(&k.kdBackoff[0]);
        us *= 2;
    }
    InterlockedIncrement(&k.kdJobs[kind]);
    return us;
}
struct RfRetry { bool on, same; DWORD cutH, agoMs; LONG level; };
static __declspec(thread) RfRetry t_rfRetry;  // set under g_kdLock in KdJobEnd, logged after the job's lock is released (RfJobNote)
// worker, after the job's IC (j->result filled): counters, the follower's backoff row and the outcome of an earlier cut
static void KdJobEnd(const AsyncJob* j, bool capped, LONG us, LONGLONG end, LONGLONG dl) {
    Ts3nCounters& k = ts3native_counters;
    if (!t_kdKind) return;
    const int kind = t_kdKind - 1;
    const bool ok = *(const DWORD*)j->result == 1;  // RoutePlanResult type 1 = succeeded
    if (us >= 300000) InterlockedIncrement(&k.kdLong[kind]);
    if (capped && !t_ucJob) {  // docs/264: a KdUncutCeilMs hit has its own counter (kdUncutHit)
        InterlockedIncrement(&k.kdCut[kind]);
        InterlockedIncrement(t_kdJobScope == 2 ? &k.kdCutUnseen : t_kdJobScope == 1 ? &k.kdCutSeen : t_kdJobScope == 3 ? &k.kdCutNpc : &k.kdCutUnk);  // per-arm proof of the scope rule (docs/249)
        if (ok) InterlockedIncrement(&k.kdCutOk);
        const LONGLONG late = dl && end > dl ? (end - dl) * 1000000 / g_qpf.QuadPart : 0;
        Max(&k.kdLateMaxUs, late > 0x7FFFFFFF ? 0x7FFFFFFF : (LONG)late);
    }
    if (kind == KD_PROBE || !j->kdId) return;
    const DWORD now = GetTickCount();
    AcquireSRWLockExclusive(&g_kdLock);
    KdRow* r = KdFind(j->kdId, capped);
    if (r) {
        const bool fresh = now - r->cutTick < kKdWinMs;
        if (r->pending && fresh) {
            InterlockedIncrement(ok ? &k.kdAfterOk : &k.kdAfterFail);
            if (ok && t_kdUncut) InterlockedIncrement(&k.kdUncutOk);
            t_rfRetry.on = true, t_rfRetry.cutH = r->cutH, t_rfRetry.level = r->level, t_rfRetry.agoMs = now - r->cutTick;
            t_rfRetry.same = r->cutGoal == j->rfGoal;
        }
        if (capped) {
            r->level = fresh && r->level ? (r->level >= 2 ? 2 : r->level + 1) : 1;
            r->cutTick = now;
            r->pending = 1;
            r->cutH = j->handle, r->cutGoal = j->rfGoal;
        } else {
            r->pending = 0;
            if (ok) r->level = 0;  // a success ends the backoff
        }
    }
    ReleaseSRWLockExclusive(&g_kdLock);
}
// docs/197 §7 routefail logging: the destinations hash of a route (ReplanDedupe's walk, replandedupe.cpp), 0 = no route or none set
static u64 RfGoal(DWORD handle) {
    __try {
        const u8* rm = *g_orRmSlot;
        const u8* route = rm && handle ? g_orRoute(rm, NULL, handle) : NULL;
        const u8* ds = route ? *(const u8* const*)(route + 0x144) : NULL;
        if (!ds) return 0;
        u64 g = 0xCBF29CE484222325ull;
        const u8* head = ds + 0x18;
        const u8* n = *(const u8* const*)head;
        for (int i = 0; n && n != head && i < 16; i++, n = *(const u8* const*)n)
            for (int w = 0; w < 16; w++) g = Fnv(g, ((const DWORD*)(n - 4))[w]);
        return g;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return 0;
    }
}

// One record per finished job, read back by the route id when a ts3fixes "routefail:" / "gohere" line names it, so the line carries
// the job's fields itself. "routefail job:" lines cover the Sims ts3fixes does not log (no active household): failed or cut jobs.
// Not marked unseen = never dropped; unseen 30 a minute. Worker writes under g_rfLock, sim thread reads; off the job's +0x918.
struct RfRec {
    DWORD h, seq;
    LONG us, planUs, hostUs, capAtUs, tailUs, capUs, wouldUs, nodes, plans, res, kdKind, uf, scope, cutMask, ia;
    const char* why;  // the cut's owner, NULL = uncut
    u64 follower;
    JobDoor door;     // docs/183 §8: the job's portal lock asks
};
static const int kRfN = 64;
static RfRec g_rfJobs[kRfN];
static LONG g_rfNext;
static SRWLOCK g_rfLock = SRWLOCK_INIT;
// Interaction names for the job lines (docs/226 Logging): ts3fixes sends "rfia: N <Interaction> target <Type>" once per
// pair (RouteFailLog.cs RflIaId, the same text its own routefail lines carry), then N with each plan's scope op (hi bits 0-15).
// 0 = no answer (old package, not a Sim's plan, our own check, table full). Sim thread writes, worker reads, both under g_rfLock.
static const int kRfIaN = 1024, kRfIaLen = 48;
static char g_rfIa[kRfIaN][kRfIaLen];
static void RfIaName(const char* line) {  // "rfia: N text"
    char* end;
    const unsigned long n = strtoul(line + 6, &end, 10);
    if (n == 0 || n >= (unsigned long)kRfIaN || *end != ' ') return;
    AcquireSRWLockExclusive(&g_rfLock);
    strncpy_s(g_rfIa[n], end + 1, _TRUNCATE);
    ReleaseSRWLockExclusive(&g_rfLock);
}
// ", <Interaction> target <Type>" for a job line; caller holds g_rfLock (any mode)
static void RfIaText(LONG ia, char* b, size_t n) {
    _snprintf_s(b, n, _TRUNCATE, ", %s", ia > 0 && ia < kRfIaN && g_rfIa[ia][0] ? g_rfIa[ia] : "interaction unknown");
}
static void RfText(const RfRec& r, char* b, size_t n) {
    char dl[48];
    if (r.why) SFmt(dl, "cut (%s, mask %ld)", r.why, r.cutMask);
    else if (r.wouldUs) SFmt(dl, "uncut (exempt)");
    else SFmt(dl, "uncut");
    // docs/183 §8: which answer left a household with no way down. "locked" = event 59 answers 1 (a script lock: a privacy
    // situation is the only vanilla one for a stair), "native" = asks that came in already locked (cost, age / species mask,
    // the route's forbidden list). The scope word stays last (unseen-scorecard.ts RE_JOB ends on it).
    char door[96] = "";
    const JobDoor& d = r.door;
    if (d.locked) SFmt(door, ", first locked portal %08lX%08lX rooms %lu>%lu%s", d.first[1], d.first[0], d.first[2], d.first[3], d.first[4] ? " native" : "");
    _snprintf_s(b, n, _TRUNCATE, ", job seq %lu %ld ms result %ld, %s, kind %s deadline %ld ms, follower %016I64X, plan %ld host %ld other %ld ms, "
                "capAt %ld tail %ld ms, nodes %ld in %ld plans, door asks %ld live %ld locked %ld discouraged %ld native %ld%s, %s", r.seq, r.us / 1000,
                r.res, dl, r.kdKind ? kKdName[r.kdKind - 1] : "off",
                (r.capUs ? r.capUs : r.wouldUs) / 1000, r.follower, r.planUs / 1000, r.hostUs / 1000, (r.us - r.planUs - r.hostUs) / 1000,
                r.capAtUs < 0 ? -1 : r.capAtUs / 1000, r.tailUs < 0 ? -1 : r.tailUs / 1000, r.nodes, r.plans, d.asks, d.live, d.locked, d.discouraged,
                d.nativeLocked, door, r.uf || r.scope == 2 ? "unseen" : r.scope == 3 ? "seen npc" : r.scope == 1 ? "seen" : "scope unknown");
}
// "KD NPC CEILING CUT" lines, 30 a minute; a lost race between the worker and the sim costs a line at most
static bool KdNpcLineOk() {
    static DWORD minute;
    static LONG lines;
    const DWORD now = GetTickCount();
    if (now - minute >= 60000) minute = now, lines = 0;
    return lines++ < 30;
}
// after the job or plan, off the cut path (the cut holds +0x918): how the recheck answered
static void KdCamNoteLog(DWORD h, const char* t) {
    static const char* const kWhy[] = {"", "held, in view", "held, stale snapshot", "would hold, in view (switch off)", "would hold, stale snapshot (switch off)"};
    const LONG w = t_kdCamNote;
    t_kdCamNote = 0;
    if (KdNpcLineOk()) Log("kd cam recheck: route %08lX %s%s", h, kWhy[w], t);
}
static bool RfLineOk(bool unseen) {  // worker only
    static LONG total;
    if (total >= 50000) return false;  // disk guard only
    if (unseen) {
        static DWORD minute;
        static LONG lines;
        const DWORD now = GetTickCount();
        if (now - minute >= 60000) minute = now, lines = 0;
        if (lines++ >= 30) return false;
    }
    total++;
    return true;
}
// worker, after the job's lock is released, before J_DONE
static void RfJobNote(const AsyncJob* j, bool capped, LONG us, const JobSplit& s, LONG capUs, int cutMask) {
    RfRec r = {};
    r.h = j->handle, r.seq = j->seq, r.us = us, r.planUs = s.planUs, r.hostUs = s.hostUs, r.capAtUs = s.capAtUs, r.tailUs = s.tailUs;
    r.capUs = capUs, r.wouldUs = t_kdExemptUs, r.nodes = t_jobNodes, r.plans = t_jobPlans, r.res = *(const LONG*)j->result;
    r.kdKind = t_kdKind, r.uf = j->uf, r.scope = j->kdScope, r.cutMask = cutMask, r.follower = j->kdId;
    r.why = !capped ? NULL : t_kdExemptUs ? "KdSeenCeilMs" : j->uf ? "UnseenFallback" : t_kdKind ? "KindDeadlines" : j->probe ? "PlanDeadlineMs" : "FbJobCapMs";
    r.ia = j->rfIa;
    r.door = t_jobDoor;
    char ia[kRfIaLen + 4];
    AcquireSRWLockExclusive(&g_rfLock);
    g_rfJobs[g_rfNext++ % kRfN] = r;
    RfIaText(r.ia, ia, sizeof(ia));
    ReleaseSRWLockExclusive(&g_rfLock);
    const bool unseen = r.uf || r.scope == 2;
    char t[480];
    RfText(r, t, sizeof(t));
    if (t_kdExemptUs) Max(&ts3native_counters.kdExemptMaxUs, us);
    if (t_kdExemptUs && us >= t_kdExemptUs) {
        InterlockedIncrement(&ts3native_counters.kdWouldCut);
        Log("kd exempt: would cut route %08lX%s", r.h, t);  // the job's length is the hitch cost
    }
    if (t_kdExemptUs && capped) {
        InterlockedIncrement(&ts3native_counters.kdCeilCut);
        if (r.scope >= 2 || r.uf) {  // scope 2 / uf: held by KdCutCamRecheck
            InterlockedIncrement(&ts3native_counters.kdCeilNpc);
            if (KdNpcLineOk()) Log("KD NPC CEILING CUT: route %08lX sim %016I64X kind %s, %ld ms%s", r.h, r.follower, r.kdKind ? kKdName[r.kdKind - 1] : "off", us / 1000, t);
        } else Log("KD CEILING CUT: route %08lX%s", r.h, t);
    }
    if ((r.res != 1 || capped) && RfLineOk(unseen)) Log("routefail job: route %08lX%s%s", r.h, ia, t);
    if (t_rfRetry.on) {
        t_rfRetry.on = false;
        if (RfLineOk(unseen)) Log("routefail retry: route %08lX%s, after cut route %08lX %lu ms ago, request %s, backoff level %ld, %s%s", r.h, ia, t_rfRetry.cutH,
                                  t_rfRetry.agoMs, t_rfRetry.same ? "same" : "changed", t_rfRetry.level, r.res == 1 ? "succeeded" : "failed", t);
    }
    if (t_kdCamNote) KdCamNoteLog(r.h, t);
    t_kdExemptUs = 0;
}
// sim thread: the fields of the newest job of the route a ts3fixes line names (", route XXXXXXXX"); nothing for a sync plan
static void RfAppend(const char* line, char* out, size_t n) {
    out[0] = 0;
    const char* p = strstr(line, ", route ");
    if (!p || strstr(line, " sync ")) return;
    const DWORD h = strtoul(p + 8, NULL, 16);
    RfRec r = {};
    AcquireSRWLockShared(&g_rfLock);
    for (LONG i = g_rfNext - 1; i >= 0 && i >= g_rfNext - kRfN; i--)
        if (g_rfJobs[i % kRfN].h == h) { r = g_rfJobs[i % kRfN]; break; }
    ReleaseSRWLockShared(&g_rfLock);
    if (r.h) RfText(r, out, n);
}

// sim thread, every stuck-check mark (ScProbeMark): its follower had a job cut within 30 s
static void KdStuckMark(DWORD handle) {
    if (ts3native_counters.kdMode != 1) return;
    const u64 id = KdFollower(handle);
    if (!id) return;
    AcquireSRWLockShared(&g_kdLock);
    const KdRow* r = KdFind(id, false);
    const bool hit = r && r->level && GetTickCount() - r->cutTick < kKdStuckMs;
    ReleaseSRWLockShared(&g_kdLock);
    if (hit) InterlockedIncrement(&ts3native_counters.kdAfterStuckCheck);
}
static void KdLogCounters() {
    const Ts3nCounters& c = ts3native_counters;
    char b[512];
    int n = 0;
    for (int i = 0; i < KD_N; i++) {
        const int w = _snprintf_s(b + n, sizeof(b) - n, _TRUNCATE, "%s%s %ld/%ld/%ld", i ? ", " : "", kKdName[i], c.kdJobs[i],
                                  c.kdCut[i], c.kdLong[i]);
        if (w < 0) break;
        n += w;
    }
    Log("route kind deadlines: mode %ld; jobs/cut/>=300 ms by kind: %s; late max %ld ms, cut ok %ld; backoff doubled %ld uncut %ld; "
        "after a cut ok %ld fail %ld (uncut ok %ld), stuck checks %ld; stuck-check last round exempt %ld; seen exempt mode %ld plans %ld would cut %ld max %ld ms ceiling cuts %ld, scope answers %ld, repeats planned %ld, anim held %ld (pose calls in %ld seen %ld parented %ld no class %ld, tables %ld rows %ld); cuts by scope unknown %ld seen %ld unseen %ld npc %ld; npc ceiling %ld ms cuts %ld; camera recheck mode %ld checks %ld held %ld stale %ld would hold %ld",
        c.kdMode, b, c.kdLateMaxUs / 1000, c.kdCutOk, c.kdBackoff[0], c.kdBackoff[1], c.kdAfterOk, c.kdAfterFail, c.kdUncutOk,
        c.kdAfterStuckCheck, c.kdExemptSc, c.kdExMode, c.kdExempt, c.kdWouldCut, c.kdExemptMaxUs / 1000, c.kdCeilCut, c.kdScopeN, c.kdRdHeld, c.kdAaHeld, c.kdAaHeldIn, c.kdAaHeldSeen, c.kdAaHeldPar, c.kdAaHeldNoClass, c.kdAaHeldPush, c.kdAaHeldRows, c.kdCutUnk, c.kdCutSeen, c.kdCutUnseen, c.kdCutNpc, c.kdNpcCeilUs / 1000, c.kdCeilNpc, c.kdCamMode, c.kdCamChecks, c.kdCamHeld, c.kdCamStale, c.kdCamWould);
}

static void ReadPlanDeadline(const wchar_t* ini) {
    Ts3nCounters& k = ts3native_counters;
    const int ms = GetPrivateProfileIntW(L"RouteAsync", L"PlanDeadlineMs", 0, ini);
    const int own = GetPrivateProfileIntW(L"RouteAsync", L"PlanDeadlineOwnMs", 0, ini);
    k.pdUs = ms > 0 ? Clamp(ms, 50, 60000) * 1000 : 0;
    k.pdOwnUs = own > 0 ? Clamp(own, 50, 60000) * 1000 : 0;
    k.pdMode = k.pdUs || k.pdOwnUs ? 1 : 0;
    g_fmIni = Clamp(GetPrivateProfileIntW(L"RouteAsync", L"FailMemo", 0, ini), 0, 2);
    g_fbjdIni = Clamp(GetPrivateProfileIntW(L"RouteAsync", L"FbJobDeadline", 0, ini), 0, 1);  // docs/178 T1
    g_cwIni = Clamp(GetPrivateProfileIntW(L"RouteAsync", L"ClosestWpsCut", 0, ini), 0, 2);    // CowFindSkip below
    g_cwsIni = GetPrivateProfileIntW(L"RouteAsync", L"ClosestWpsSyncCut", 0, ini) ? 1 : 0;   // CwSkip below (docs/657 §3)
    k.owReady = GetPrivateProfileIntW(L"RouteAsync", L"OwnJobWait", 0, ini) ? 1 : 0;          // docs/178 T4 (observe only)
    k.jyMode = GetPrivateProfileIntW(L"RouteAsync", L"JobYield", 0, ini) ? 1 : 0;             // docs/183 (runtime switch)
    g_jyFollowed = GetPrivateProfileIntW(L"RouteAsync", L"JobYieldFollowed", 0, ini) ? 1 : 0; // docs/183 §7: 1 = a followed route's plan steps aside too
    k.rwMode = GetPrivateProfileIntW(L"RouteAsync", L"WorkerWait", 0, ini) ? 1 : 0;           // docs/203 §6 (runtime switch)
    ts3native_readydrain.mode = GetPrivateProfileIntW(L"RouteAsync", L"ReadyDrain", 0, ini) ? 1 : 0;  // ts3native.cpp ReadyDrain
    ts3native_readydrain.budgetUs = Clamp((LONG)GetPrivateProfileIntW(L"RouteAsync", L"ReadyDrainUs", 2000, ini), 100, 10000);
    ts3native_readydrain.frameUs = Clamp((LONG)GetPrivateProfileIntW(L"RouteAsync", L"ReadyDrainFrameUs", 3000, ini), 0, 20000);
    ts3native_readydrain.gapUs = Clamp((LONG)GetPrivateProfileIntW(L"RouteAsync", L"ReadyDrainGapUs", 300, ini), 50, 5000);
    if (ts3native_readydrain.mode) Log("route async: ReadyDrain=1, budget %ld us per READY poll, %ld us per frame, gap %ld us",
                                       ts3native_readydrain.budgetUs, ts3native_readydrain.frameUs, ts3native_readydrain.gapUs);
    ReadKindDeadlines(ini);                                                                    // docs/197
    ReadCutOnWait(ini);                                                                        // docs/850 [RouteAsync] CutOnWait
    ReadUnseenFallback(ini);                                                                   // docs/202 (unseenfb.cpp)
    Log("route async: PlanDeadlineMs=%ld PlanDeadlineOwnMs=%ld FailMemo=%d FbJobDeadline=%d OwnJobWait=%ld JobYield=%ld WorkerWait=%ld "
        "JobYieldFollowed=%ld", k.pdUs / 1000, k.pdOwnUs / 1000, g_fmIni, g_fbjdIni, k.owReady, k.jyMode, k.rwMode, g_jyFollowed);
}

static LONGLONG PdNow() { LARGE_INTEGER q; QueryPerformanceCounter(&q); return q.QuadPart; }

// sim thread, a session just opened: a known unseen plan's first cut asks the camera. handle 0 = non-IC plan: the plan ts3fixes runs
static void KdCamSyncArm(DWORD handle) {
    t_kdCam = !t_pd.ceil && (t_ufSess || (g_kdScopeH && (!handle || g_kdScopeH == handle) && g_kdScope == 2)) ? 1 : 0, t_kdCamN = 0, t_kdCamNote = 0, t_kdCamView = 0;
}

static void PdOpen(int entry, LONG us) {
    PdSess& s = t_pd;
    memset(&s, 0, sizeof(s));
    s.open = true;
    s.entry = entry;
    s.t0 = PdNow();
    s.dl = s.t0 + (LONGLONG)us * g_qpf.QuadPart / 1000000;
    s.savedDl = t_fbDeadline;
    t_fbDeadline = s.dl;  // read by CallPlanBudget for every Route_PlanLocked of the session (D1, D2)
    SCpy(s.ent, "Route_PlanLocked (no IC)");
    InterlockedExchange((volatile LONG*)&g_pdTid, (LONG)GetCurrentThreadId());
    InterlockedIncrement(&ts3native_counters.pdSessions[entry]);
}

// docs/197 §7, a sync plan under the ceiling ended: what its old cap would have done, and the loud line at the ceiling
static void KdCeilClose(const PdSess& s, LONGLONG now, bool ok) {
    Ts3nCounters& k = ts3native_counters;
    const LONG us = (LONG)((now - s.t0) * 1000000 / g_qpf.QuadPart);
    InterlockedIncrement(&k.kdExempt);
    Max(&k.kdExemptMaxUs, us);
    const char* res = ok ? "succeeded" : "failed";
    const char* scope = t_kdSeen ? "seen" : "scope unknown";
    if (s.wouldUs > 0 && us >= s.wouldUs) {
        InterlockedIncrement(&k.kdWouldCut);
        Log("kd exempt: would cut sync route %08lX, %ld ms %s, cap %ld ms, entry %s, %s", s.handle, us / 1000, res, s.wouldUs / 1000, s.ent, scope);
    }
    if (now < s.dl) return;
    InterlockedIncrement(&k.kdCeilCut);
    if (t_kdNpc) {
        InterlockedIncrement(&k.kdCeilNpc);
        if (KdNpcLineOk()) Log("KD NPC CEILING CUT: sync route %08lX sim %016I64X kind sync, %ld ms %s, entry %s", s.handle, KdFollower(s.handle), us / 1000, res, s.ent);
        return;
    }
    Log("KD CEILING CUT: sync route %08lX follower %016I64X, %ld ms %s, ceiling %ld ms, entry %s, %s; world A* capped %ld, cell skipped %ld, water skipped %ld", s.handle,
        KdFollower(s.handle), us / 1000, res, k.kdCeilUs / 1000, s.ent, scope, s.capped, s.skip[0], s.skip[1]);
}

// ok = the plan's own result: succeeded
static void PdClose(bool ok) {
    Ts3nCounters& k = ts3native_counters;
    PdSess& s = t_pd;
    const LONGLONG now = PdNow();
    t_fbDeadline = s.savedDl;
    InterlockedExchange((volatile LONG*)&g_pdTid, 0);
    s.open = false;
    t_kdCam = 0;
    if (t_kdCamNote) KdCamNoteLog(s.handle, "");
    if (s.ceil) KdCeilClose(s, now, ok);
    if (s.scLast && (s.capped || s.skip[0] || s.skip[1])) InterlockedIncrement(&k.pdCutSc);
    t_pdHitLast = now >= s.dl;  // docs/202 (UfSyncEnd)
    if (now < s.dl) return;
    const LONGLONG lateUs = (now - s.dl) * 1000000 / g_qpf.QuadPart;  // a test sets dl = 1 ("already past")
    const LONG us = (LONG)((now - s.t0) * 1000000 / g_qpf.QuadPart), late = lateUs > 0x7FFFFFFF ? 0x7FFFFFFF : (LONG)lateUs;
    t_pdLastLateUs = late;  // docs/202 §3.1.1 (UfSyncEnd): the overrun and the exits that cut this session
    t_pdLastMask = (s.capped ? 1u : 0u) | (s.skip[0] ? 2u : 0u) | (s.skip[1] ? 4u : 0u);
    InterlockedIncrement(&k.pdHit);
    if (ok) InterlockedIncrement(&k.pdHitOk);
    InterlockedExchangeAdd(&k.pdHitUs, us);
    Max(&k.pdLateMaxUs, late);
    const DWORD tick = GetTickCount();
    if (tick - g_pdMinute >= 60000) g_pdMinute = tick, g_pdLinesMin = 0;
    if (g_pdLinesMin >= 20) return;
    g_pdLinesMin++;
    InterlockedIncrement(&k.pdLines);
    Log("route deadline: sync plan %ld ms %s, %ld ms past its deadline, entry %s, route %08lX; world A* capped %ld, cell skipped %ld, "
        "water skipped %ld", us / 1000, ok ? "succeeded" : "failed", late / 1000, s.ent, s.handle, s.capped, s.skip[0], s.skip[1]);
}

// > 0 the IC's deadline (us); 0 no session of its own (switch off, or nested: the open session's deadline applies);
// < 0 exempt (§7.8): no session, nor for its nested Route_PlanLocked (SyncIc sets t_pdNoCut)
static LONG PdIcUs(int why, bool scLast) {
    Ts3nCounters& k = ts3native_counters;
    if (k.pdMode != 1) return 0;
    if (t_pd.open) {
        if (scLast) t_pd.scLast = true;
        return 0;
    }
    if (scLast) {
        InterlockedIncrement(&k.pdExemptSc);
        return -1;
    }
    if (why == RFB_NOSTART || why == RFB_FOREIGN) return k.pdUs;
    if (k.pdOwnUs) return k.pdOwnUs;
    InterlockedIncrement(&k.pdOwnExempt);  // pdMode 1 with pdOwnUs 0: pdUs is set
    return -1;
}
// docs/663 ([RouteSpeed] NeighbourMemo's router scope): the scope this session's plan was asked with, read as KdSyncCeilUs
// reads it; a marked UnseenFallback session is unseen. Read once at the open, so a later answer for another route cannot
// change it mid-plan.
static LONG PdScopeAt(DWORD handle) {
    if (t_ufSess) return 2;
    return g_kdScopeH && (!handle || g_kdScopeH == handle) ? g_kdScope : 0;
}
static void PdIcBegin(LONG us, int kind, int why, const char* entry, DWORD handle) {
    const LONG scope = PdScopeAt(handle);
    PdOpen(0, us);
    t_pd.scope = scope;
    SFmt(t_pd.ent, "IC %s/%s/%s", kArIcName[kind & 3], kRfbName[why], entry);
    t_pd.handle = handle;
    t_pd.ceil = t_kdCeil != 0, t_pd.wouldUs = t_kdCeil;
    KdCamSyncArm(handle);
}
static void PdIcEnd(const u8* out) { if (t_pd.open && t_pd.entry == 0) PdClose(*(const DWORD*)out == 1); }  // type 1 = succeeded

static bool PdPlanBegin() {
    const Ts3nCounters& k = ts3native_counters;
    if (k.pdMode != 1 || !k.pdUs || t_pd.open || t_pdNoCut || !RgIsSim(GetCurrentThreadId())) return false;
    const LONG ceil = KdSyncCeilUs(0);
    const LONG scope = PdScopeAt(0);
    PdOpen(1, ceil ? ceil : k.pdUs);
    t_pd.scope = scope;
    if (ceil) t_pd.ceil = true, t_pd.wouldUs = k.pdUs, t_pd.handle = g_kdScopeH;
    else KdCamSyncArm(0);
    return true;
}
static void PdPlanEnd(u8 r) { if (t_pd.open && t_pd.entry == 1) PdClose(r != 0); }

static void PdCapped() {
    if (!t_pd.open) return;
    t_pd.capped++;
    InterlockedIncrement(&ts3native_counters.pdWorldCapped);
}

// [RouteAsync] CutOnWait (docs/850, next version, default 0; counters v922 cowMode +0x5C58 .. cowNpcCut +0x5C68, --ab cutonwait).
// Isla Paradiso logs (6 JobYield games): 95% of the sim thread's job waits >= 150 ms are behind another Sim's running job and
// want nothing from it (deferred footprint drain 60%, the event-9 insert flush 34%, destroy 5%); 83% of that time is behind
// foreign Plan jobs of seen NPCs that run 1-2 s under KdSeenNpcCeilMs and fail anyway in 94-100% of the cases.
// With the switch on, a sim-thread wait at disc / rtwait / runplan (foreign job) or, with CutOnWaitLock, a +0x918 wait in the lock
// pump asks the running job to end. The ask moves the job's deadline to its START + the scope's minimum run (CutOnWaitUnseenMs,
// CutOnWaitNpcMs), never later than the deadline it had and never earlier than that minimum: a job a few ms old is not cut (the
// 2026-11-12 v1 cut at once, and a job cut at 1-90 ms then failed every candidate's world A* and walked the whole candidate
// list: 1-4 s tails, more >= 1 s freezes). The job ends as an ordinary deadline cut (no path, kdCut, the follower's backoff,
// "capped" lines), and an asked job also takes the ClosestWaypoints_Find exit (CowFindSkip) so its candidate loop ends too.
// Scope gate, read by the worker at the job's start: known unseen (scope 2) or seen NPC (scope 3; CutOnWaitNpcMs 0 = never).
// Household, selected, another seen household Sim and unknown scope (0 / 1) are never asked, nor stuck-check rounds and probes,
// nor a job without a deadline or outside the worker slot. A job held in view by KdCutCamRecheck runs on to its ceiling.
static volatile LONG g_cowOk;        // the running job's seq while a wait may end it, else 0
static volatile LONG g_cowDecided;   // the seq of the last job CowJobBegin looked at (CowPoll)
static volatile LONG g_cowCapSeq;    // the last asked job that ended cut
static volatile LONG g_cowScope;     // g_cowOk's scope (log text)
static volatile LONGLONG g_cowT0;    // its start (QPC), for the line
static LONG g_cowUnseenUs = 200000, g_cowNpcUs = 500000, g_cowLock = 1;  // ini
static void ReadCutOnWait(const wchar_t* ini) {
    Ts3nCounters& k = ts3native_counters;
    k.cowMode = GetPrivateProfileIntW(L"RouteAsync", L"CutOnWait", 0, ini) ? 1 : 0;
    g_cowUnseenUs = Clamp(GetPrivateProfileIntW(L"RouteAsync", L"CutOnWaitUnseenMs", 200, ini), 50, 10000) * 1000;
    const int npc = GetPrivateProfileIntW(L"RouteAsync", L"CutOnWaitNpcMs", 500, ini);
    g_cowNpcUs = npc > 0 ? Clamp(npc, 100, 10000) * 1000 : 0;
    g_cowLock = GetPrivateProfileIntW(L"RouteAsync", L"CutOnWaitLock", 1, ini) ? 1 : 0;
    Log("route async: CutOnWait=%ld (docs/850): a sim wait behind a townie's job ends it at its start + %ld ms (unseen) / %ld ms (seen NPC, 0 = never), lock waits ask %ld; "
        "household, selected and unknown scope never", k.cowMode, g_cowUnseenUs / 1000, g_cowNpcUs / 1000, g_cowLock);
}
static void CowJobBegin(const AsyncJob* j, LONGLONG t0) {  // worker, after KdJobBegin, the deadline and the worker slot (ServeAsync)
    t_cowSeq = 0;
    if (ts3native_counters.cowMode != 1) return;
    const LONG minUs = t_kdJobScope == 2 ? g_cowUnseenUs : t_kdJobScope == 3 && !j->uf ? g_cowNpcUs : 0;
    if (minUs > 0 && j->seq && t_fbDeadline && !t_pd.open && !j->probe && !j->sc && GetCurrentThreadId() == g_pdWkTid) {
        t_cowSeq = (LONG)j->seq;
        t_cowDl = t0 + (LONGLONG)minUs * g_qpf.QuadPart / 1000000;
        InterlockedExchange(&g_cowScope, t_kdJobScope);
        InterlockedExchange64(&g_cowT0, t0);
        InterlockedExchange(&g_cowOk, (LONG)j->seq);
    }
    InterlockedExchange(&g_cowDecided, (LONG)j->seq);
}
static void CowJobEnd(bool capped) {  // worker, before the job's +0x918 release
    if (!t_cowSeq) return;
    if (g_cowReq == t_cowSeq && capped) {
        InterlockedIncrement(&ts3native_counters.cowCut);
        if (t_kdJobScope == 3) InterlockedIncrement(&ts3native_counters.cowNpcCut);
        InterlockedExchange(&g_cowCapSeq, t_cowSeq);
    }
    InterlockedCompareExchange(&g_cowOk, 0, t_cowSeq);
    t_cowSeq = 0;
}
// sim thread, in a wait loop: true = the running job is not decided yet, look again soon
static bool CowPoll() { return ts3native_counters.cowMode == 1 && g_async.state == A_RUNNING && g_cowDecided != (LONG)g_asyncSeq; }
static void CowDone(CowWait* w) {  // sim thread, the wait (or the asked job) is over: one line, 20 a minute
    if (!w->seq) return;
    const LONGLONG us = (PdNow() - w->at) * 1000000 / g_qpf.QuadPart;
    Max(&ts3native_counters.cowLateMaxUs, us > 0x7FFFFFFF ? 0x7FFFFFFF : (LONG)us);
    static DWORD minute, lines;
    const DWORD now = GetTickCount();
    if (now - minute >= 60000) minute = now, lines = 0;
    if (lines++ < 20) {
        static const char* const kSite[SW_N + 1] = {"runplan", "rtwait", "disc", "collect", "drop", "other", "lock"};
        Log("cut on wait: route %08lX (%s), site %s, job had run %ld ms, wait ended %ld ms after the ask (%s)", w->handle, KdScopeTag(w->scope), kSite[w->site],
            w->jobT0 && w->at > w->jobT0 ? (LONG)((w->at - w->jobT0) * 1000 / g_qpf.QuadPart) : -1, (LONG)(us / 1000),
            g_cowCapSeq == w->seq ? "cut" : "not cut: it ended first, lent the lock or runs on");
    }
    w->seq = 0;
}
// sim thread, about to wait behind the running job: ask it once (g_cowReq), if the worker said it may be asked
static void CowAsk(int site, CowWait* w) {
    Ts3nCounters& k = ts3native_counters;
    if (k.cowMode != 1 || (site != SW_DISC && site != SW_RTWAIT && site != SW_RUNPLAN && (site != SW_LOCK || !g_cowLock))) return;
    const LONG s = (LONG)g_asyncSeq;
    if (!s || g_cowOk != s || g_async.state != A_RUNNING || GetCurrentThreadId() != g_async.owner) return;
    // the worker writes g_jobOwn before this job's seq and g_cowOk: a plan waiting at runplan asks foreign jobs only (an own job may be the one it collects next)
    if (site == SW_RUNPLAN && g_jobOwn) return;
    if (InterlockedExchange(&g_cowReq, s) == s) return;  // asked by an earlier wait
    InterlockedIncrement(&k.cowAsks);
    CowDone(w);  // this wait outlasted a job it asked before
    w->seq = s, w->site = site, w->handle = g_async.handle, w->scope = g_cowScope;
    w->jobT0 = InterlockedCompareExchange64(&g_cowT0, 0, 0), w->at = PdNow();
}

static int g_pdSkipMask = 3;  // bit 0 cell, bit 1 water (steerro-test cuts one phase at a time; always 3 in game)
// docs/178 T1: the worker inside a foreign job with a deadline (g_pdWkTid, set by ServeAsync while t_fbDeadline is set): the
// same exits past t_fbDeadline (FbJobCapMs from the job's start), with the runtime switch fbjdMode. Counted per job
// (t_fbjdCut, ServeAsync -> FbjdJobEnd) and per search; the first cut is the job's capAt (as BudgetCap's)
static int PdWorkerSkip(int which) {
    Ts3nCounters& k = ts3native_counters;
    if ((k.fbjdMode != 1 && !t_scProbe && !t_kdKind && !t_ufJob) || !t_fbDeadline || GetCurrentThreadId() != g_pdWkTid || !(g_pdSkipMask >> which & 1)) return 0;
    const LONGLONG now = PdNow();
    PdCowApply(&t_fbDeadline);  // [RouteAsync] CutOnWait
    if (now < t_fbDeadline || KdCamHold(now, &t_fbDeadline)) return 0;
    if (t_jobT0 && !t_jobCapAt) t_jobCapAt = now;
    t_fbjdCut[1 + which]++;
    if (!t_scProbe && !t_kdKind && !t_ufJob) InterlockedIncrement(&k.fbjdSkip[which]);  // docs/163 §10: probe cuts show in the job's long-job line only
    return 1;
}
// the entry stubs' question (sim thread inside a session, or the worker in a foreign job): 1 = answer "no path" without searching
static int __cdecl PdSkip(int which) {
    PdSess& s = t_pd;
    if (!s.open) return PdWorkerSkip(which);
    if ((ts3native_counters.pdMode != 1 && !t_ufSess) || !(g_pdSkipMask >> which & 1)) return 0;  // docs/202: t_ufSess
    const LONGLONG now = PdNow();
    if (now < s.dl || KdCamHold(now, &s.dl)) return 0;
    s.skip[which]++;
    InterlockedIncrement(which ? &ts3native_counters.pdSkipWater : &ts3native_counters.pdSkipCell);
    return 1;
}

// docs/178 T1: one foreign job's end (ServeAsync, worker): >= 300 / >= 1000 ms counted in either mode; a cut job's phases and
// its time past the deadline (end - dl: the work after the first cut that no exit stopped)
static void FbjdJobEnd(LONG us, LONGLONG end, LONGLONG dl) {
    Ts3nCounters& k = ts3native_counters;
    if (us >= 300000) InterlockedIncrement(&k.fbjdLong[0]);
    if (us >= 1000000) InterlockedIncrement(&k.fbjdLong[1]);
    if (!t_fbjdCut[0] && !t_fbjdCut[1] && !t_fbjdCut[2]) return;
    for (int i = 0; i < 3; i++)
        if (t_fbjdCut[i]) InterlockedIncrement(&k.fbjdCapped[i]);
    const LONGLONG late = dl && end > dl ? (end - dl) * 1000000 / g_qpf.QuadPart : 0;
    const LONG lateUs = late > 0x7FFFFFFF ? 0x7FFFFFFF : (LONG)late;
    InterlockedExchangeAdd(&k.fbjdLateUs, lateUs);
    Max(&k.fbjdLateMaxUs, lateUs);
}

// cell A* 0x61E500 (thiscall, 6 stack args): past the deadline its empty-start-set exit, else on to the trampoline
static __declspec(naked) void PdCellStub() {
    __asm {
        push eax
        mov eax, dword ptr fs:[0x24]
        cmp eax, g_pdTid
        je on
        cmp eax, g_pdWkTid
        jne off
    on:
        pushad
        pushfd
        push 0
        call PdSkip
        add esp, 4
        test eax, eax
        jnz skip
        popfd
        popad
    off:
        pop eax
        jmp dword ptr [g_pdOrig]
    skip:
        popfd
        popad
        pop eax
        mov dword ptr [ecx + 0x24], 0  // 0x61E539: the inserted-node counter
        mov eax, dword ptr [esp + 8]   // eax as the game's exit leaves it (argument 2), AL = 0
        xor al, al
        ret 0x18
    }
}

// water 0x671930 (thiscall, 9 stack args): past the deadline its "not the same water body" exit
static __declspec(naked) void PdWaterStub() {
    __asm {
        push eax
        mov eax, dword ptr fs:[0x24]
        cmp eax, g_pdTid
        je on
        cmp eax, g_pdWkTid
        jne off
    on:
        pushad
        pushfd
        push 1
        call PdSkip
        add esp, 4
        test eax, eax
        jnz skip
        popfd
        popad
    off:
        pop eax
        jmp dword ptr [g_pdOrig + 4]
    skip:
        popfd
        popad
        pop eax
        mov eax, dword ptr [esp + 0x24]  // 0x671930..0x67193C: the out vector's end = its begin
        mov ecx, dword ptr [eax]
        mov dword ptr [eax + 4], ecx
        xor al, al                       // 0x671B98
        ret 0x24
    }
}

// [RouteAsync] CutOnWait (docs/850 §2): the world A* of an asked job fails at its moved deadline, but before each candidate's
// A* PathPlanner_PlanHierarchical calls ClosestWaypoints_Find 0x65BB90 (docs/99 §4.5/§10.2: up to 3 widening tries of
// 0x6595B0, each running the routability test 0x659390 -> Routing_SegmentClearOfRings 0x658A00 on every gathered waypoint
// while none passes, with the sea-level ray 0xC6C810 and the bisection rays 0x658870). Nothing in that has a deadline exit, so
// a cut job keeps paying it for every remaining candidate. Past the moved deadline of a job a sim wait asked to end (CowAsked:
// unseen or seen NPC only) the call returns AL = 0 at once: "no waypoint", which EA returns when no waypoint passes. All 8
// callers [verified disassembly, Steam 1.67] either test AL (0x65C401, 0x65D4CC, 0x65DFE5, 0x65E045, 0x65FA0E, 0x65FB55,
// 0x65FC97) or read an output vector they emptied just before the call (0x65F731), so nothing stale is read. Every job no
// wait asked, and every other thread, runs the game's function unchanged.
// [RouteAsync] ClosestWpsCut (contributor 2026-11-13, ini ON since import 2026-11-20, code default 0): the same exit, without a wait's ask, past the deadline of a
// worker job whose route is known unseen (t_kdJobScope 2; household, selected, seen and unknown-scope jobs never). Such a job
// is cut at its world A* but still runs this search for every remaining candidate: a local test build (trace3 + tr1, 6 Isla
// Paradiso games) had 84 sim-thread waits (103 s) on unseen foreign jobs capped at 400 ms that ran 1.0-2.3 s, one (bg5-tbpro)
// 8.4 s in this call from PlanHierarchical 0x65FC97 after its cut at 250 ms. 1 = cut (ts3native_closestwps.cuts), 2 = count
// only (would); the detour is installed for CutOnWait=1 or ClosestWpsCut 1 / 2.
static void* g_cowFindOrig;
static int CowPast(bool count) {
    Ts3nCounters& k = ts3native_counters;
    const bool cow = CowAsked();  // CutOnWait: a job a sim wait asked to end (unseen or seen NPC)
    if (!t_fbDeadline || (t_kdJobScope != 2 && !cow) || (k.fbjdMode != 1 && !t_scProbe && !t_kdKind && !t_ufJob)) return 0;
    const LONGLONG now = PdNow();
    PdCowApply(&t_fbDeadline);
    if (now < t_fbDeadline || KdCamHold(now, &t_fbDeadline)) return 0;
    ClosestWpsCounters& cw = ts3native_closestwps;
    if (cw.mode != 1 && !cow) {
        if (count) InterlockedIncrement(&cw.would);
        return 0;
    }
    if (t_jobT0 && !t_jobCapAt) t_jobCapAt = now;
    if (!cow && count) InterlockedIncrement(&cw.cuts);
    return 1;
}
static int __cdecl CowFindSkip() { return CowPast(true); }
static int __cdecl CwSkip(int site);  // below (docs/657 §3): the sim-thread slot of the same exit
static __declspec(naked) void CowFindStub() {
    __asm {
        push eax
        mov eax, dword ptr fs:[0x24]
        cmp eax, g_pdWkTid
        je wk
        cmp eax, g_pdTid                 // docs/657 §3: a sim-thread session with a deadline (CwSkip answers 0 with the switch off)
        jne off
        pushad
        pushfd
        push 0
        call CwSkip
        add esp, 4
        jmp ask
    wk:
        pushad
        pushfd
        call CowFindSkip
    ask:
        test eax, eax
        jnz skip
        popfd
        popad
    off:
        pop eax
        jmp dword ptr [g_cowFindOrig]
    skip:
        popfd
        popad
        pop eax
        xor al, al                       // as 0x65BBFF..0x65BC04 after 3 failed tries: AL = 0, thiscall ret 0x2C
        ret 0x2C
    }
}
static const u8 kCowFindPro[] = {0x51, 0x53, 0x8B, 0x5C, 0x24, 0x2C};  // push ecx; push ebx; mov ebx,[esp+2Ch]
static void CowFindInstall() {
    g_cowFindOrig = InstallDetour("ClosestWaypoints_Find (cut on wait, closest waypoint cut)", TS3A(0x0065BB90), kCowFindPro, sizeof(kCowFindPro), (void*)CowFindStub, &g_cowFindOrig);
    ts3native_closestwps.mode = g_cowFindOrig && g_cwIni == 1 ? 1 : 0;
    Log("%s cut on wait: ClosestWaypoints_Find 0x65BB90 answers none past the moved deadline of a job a sim wait asked to end "
        "(CutOnWait %ld) and, ClosestWpsCut mode %ld (ini %d, 2 = count only), past the deadline of a job whose route is known unseen",
        g_cowFindOrig ? "OK  " : "FAIL", ts3native_counters.cowMode, ts3native_closestwps.mode, g_cwIni);
}

// [RouteAsync] ClosestWpsSyncCut (docs/657 §3, default 0): the deadline of a sim-thread sync plan (PdSess, PlanDeadlineMs or
// the KindDeadlines / UnseenFallback session) now also covers the closest-waypoint search, which has no exit of its own. The
// 12-09 Isla Paradiso runs had sync Replans 151 ms past a 300 ms deadline with nothing cut (world A* capped 0, cell 0, water 0)
// and the sim thread in ClosestWaypoints_Find -> 0x6595B0 -> 0x659390 -> Routing_SegmentClearOfRings -> PhysicsRayVertical ->
// World_GetHeightAt -> terrain rays. Two check points, both past the session's deadline only:
//   site 0, ClosestWaypoints_Find 0x65BB90 entry (the CowFind detour, sim-thread slot): AL = 0, the exit verified above for its
//     8 callers; one per candidate of PathPlanner_PlanHierarchical.
//   site 1, the routability test call 0x659B39 in 0x6595B0's per-waypoint loop (call site, target 0x659390: thiscall, 7 stack
//     args, ret 0x1C, a wrapper that returns Routing_SegmentClearOfRings' AL) [verified disassembly, Steam 1.67]: AL = 0, "not
//     clear". The loop then takes its own not-clear path (0x659B40 je 0x659B91: next waypoint, nothing written; the output
//     vector gets only waypoints that passed), and 0x6595B0 returns AL = (vector not empty) as EA's. So the remaining
//     waypoints of the running search cost no rays. Waypoints that passed before the deadline stay: a shorter list, never a
//     made-up one. The other two callers of 0x659390 (0xC88D6D, 0xC892E2) are not patched.
// The worker thread takes site 1 too, with CowFindSkip's rule (ClosestWpsCut mode 1: an unseen-scope job past its deadline,
// or a job a sim wait asked to end), so a cut foreign job stops its rays as well. Not on a ceiling session (s.ceil: seen,
// household or unknown-scope plans under KdSeenCeilMs keep EA's search) and never without a deadline already passed.
// Counters (ts3native_closestwps, appended): syncCuts (site 0, sim), wpCuts (site 1, sim), wpCutsWk (site 1, worker).
static void* g_cwWpTarget;  // 0x659390, the original target of the patched call
static int __cdecl CwSkip(int site) {
    if (!g_cwsIni) return 0;
    ClosestWpsCounters& cw = ts3native_closestwps;
    const DWORD me = GetCurrentThreadId();
    if (me == g_pdWkTid) {
        if (site != 1 || !CowPast(false)) return 0;  // CowFindSkip's rule, counted here (per waypoint, not per search)
        InterlockedIncrement(&cw.wpCutsWk);
        return 1;
    }
    PdSess& s = t_pd;
    if (!s.open || me != g_pdTid || s.ceil || (ts3native_counters.pdMode != 1 && !t_ufSess)) return 0;
    const LONGLONG now = PdNow();
    if (now < s.dl || KdCamHold(now, &s.dl)) return 0;
    InterlockedIncrement(site ? &cw.wpCuts : &cw.syncCuts);
    return 1;
}
static __declspec(naked) void CwWpStub() {
    __asm {
        push eax
        mov eax, dword ptr fs:[0x24]
        cmp eax, g_pdTid
        je on
        cmp eax, g_pdWkTid
        jne off
    on:
        pushad
        pushfd
        push 1
        call CwSkip
        add esp, 4
        test eax, eax
        jnz skip
        popfd
        popad
    off:
        pop eax
        jmp dword ptr [g_cwWpTarget]
    skip:
        popfd
        popad
        pop eax
        xor al, al                       // as 0x659390 when Routing_SegmentClearOfRings says not clear: AL = 0, thiscall ret 0x1C
        ret 0x1C
    }
}
static void CwWpInstall() {
    static const CallSite kSite[] = {{TS3A(0x00659B39), TS3A(0x00659390), (void*)CwWpStub}};
    g_cwWpTarget = (void*)(uintptr_t)TS3A(0x00659390);
    const bool ok = kSite[0].site && PatchCalls("ClosestWaypoints routability test (sync deadline cut, docs/657)", kSite, 1);
    ts3native_closestwps.syncMode = ok && g_cowFindOrig ? 3 : ok ? 2 : g_cowFindOrig ? 1 : 0;
    Log("%s closest waypoint sync cut: ClosestWpsSyncCut=1, ready %ld (bit 0 ClosestWaypoints_Find entry, bit 1 the per-waypoint "
        "routability test 0x659B39): past a sync plan's deadline the search answers none and its remaining waypoints not clear",
        ts3native_closestwps.syncMode == 3 ? "OK  " : ts3native_closestwps.syncMode ? "PART" : "FAIL", ts3native_closestwps.syncMode);
}

static const u8 kPdCellPro[] = {0x55, 0x8B, 0xEC, 0x83, 0xE4, 0xF0};         // push ebp; mov ebp,esp; and esp,-16
static const u8 kPdWaterPro[] = {0x8B, 0x44, 0x24, 0x24, 0x83, 0xEC, 0x50};  // mov eax,[esp+24h]; sub esp,50h

// parameters let the selftest put the stubs on dummies
static void PdInstallAt(DWORD cellAt, DWORD waterAt) {
    Ts3nCounters& k = ts3native_counters;
    g_pdOrig[0] = InstallDetour("QuadTreeCellAStar (plan deadline)", cellAt, kPdCellPro, sizeof(kPdCellPro), (void*)PdCellStub, &g_pdOrig[0]);
    g_pdOrig[1] = InstallDetour("WaterPath_Plan (plan deadline)", waterAt, kPdWaterPro, sizeof(kPdWaterPro), (void*)PdWaterStub, &g_pdOrig[1]);
    k.pdReady = (k.budgetReady ? 1 : 0) | (g_pdOrig[0] ? 2 : 0) | (g_pdOrig[1] ? 4 : 0);
    g_pdOn = 1;
}

// after the plan detour, the cost stubs, InstallAsync (SyncIc) and ReplanDedupe; before [RouteJobPhases]
static void InstallPlanDeadline() {
    Ts3nCounters& k = ts3native_counters;
    if (!g_qpf.QuadPart) QueryPerformanceFrequency(&g_qpf);
    if (k.pdUs || k.pdOwnUs || g_fbjdIni || g_kdIni || g_ufIni) {
        PdInstallAt(TS3A(0x0061E500), TS3A(0x00671930));
        if (k.cowMode || g_cwIni || g_cwsIni) CowFindInstall();  // docs/850 [RouteAsync] CutOnWait=1 (the runtime switch alone asks without this exit), ClosestWpsCut, ClosestWpsSyncCut
        if (g_cwsIni) CwWpInstall();  // docs/657 §3
        if (g_kdIni) KdInstalled();  // docs/197
        if (g_ufIni) UfInstalled();  // docs/202
        if (g_fbjdIni) {  // docs/178 T1: the worker slot of the same stubs; the deadline is FbJobCapMs's (t_fbDeadline)
            k.fbjdReady = (g_pdOrig[0] ? 1 : 0) | (g_pdOrig[1] ? 2 : 0);
            k.fbjdMode = k.fbjdReady && k.fbjcCapUs && k.budgetReady ? 1 : 0;
            Log("%s foreign job deadline: cell A* / water no-path exits for foreign jobs past FbJobCapMs %ld ms, ready 0x%lX, mode %ld%s",
                k.fbjdMode && k.fbjdReady == 3 ? "OK  " : k.fbjdMode ? "PART" : "FAIL", k.fbjcCapUs / 1000, k.fbjdReady, k.fbjdMode,
                k.fbjcCapUs && k.budgetReady ? "" : " (needs FbJobCapMs > 0 and the cost stubs: no foreign job has a deadline)");
        }
        Log("%s route deadline: PlanDeadlineMs %ld, own task %ld (0 = never); ready 0x%lX (bit 0 world A* cost stubs, 1 cell A*, "
            "2 water), Route_PlanLocked detour %s, route IC sync path %s", k.pdReady == 7 && g_planOrig && k.asyncReady ? "OK  " : "PART",
            k.pdUs / 1000, k.pdOwnUs / 1000, k.pdReady, g_planOrig ? "yes" : "NO (non-IC plans not cut)",
            k.asyncReady ? "yes" : "NO (IC plans not cut)");
    } else {
        Log("route deadline off (PlanDeadlineMs=0, PlanDeadlineOwnMs=0, FbJobDeadline=0, KindDeadlines=0, [UnseenFallback] Enabled=0)");
    }
    if (!g_fmIni) { Log("fail memo off (FailMemo=0)"); return; }
    if (!k.asyncReady) { Log("FAIL fail memo: the route IC's sync path is not hooked ([RouteAsync] detours), nothing served"); return; }
    k.fmMode = g_fmIni == 1 ? 1 : 0;
    k.fmReady = 1;
    g_fmOn = 1;
    Log("OK   fail memo: sync Plan ICs through ReplanDedupe's repeat check, fmMode %ld (1 serve, 0 observe); world version from "
        "[RouteSnap] counters (turned on for this section)", k.fmMode);
}
