# Handoff: RC lane C2, rc1219-saves (2026-12-17)

Branch `bugfix/rc1219-saves`, worktree `.claude/worktrees/rc1219-saves`, base `dev/integration/clouding-1216-main` a13e7c886f.
The first agent stopped at the context hook (about 111k). State: task 1 coded and its selftest pins written (WIP commit); tasks 2-7 open.
No counters reserved, no build, no builds.json entry, no queues, no PLAN line yet.

## Evidence (read with log-lines.ts, never raw)
- `node tools/harness/log-lines.ts --dir .claude/worktrees/clouding-1215-steam/probe-out/queue --job <job> --match '<re>' --max 40`
- Jobs in that dir: `sv-mbx-guid-1215-0306-ts3native`, `bp-savematrix-1215-steam` (the line is in `...-0233-matrix-ts3native.log`), `bp-vacation-saves-1215` (4 ScriptError xml files, the new one is `...09-11-52__9D24D586.xml`).
- Older chain dir `.claude/worktrees/clouded-save-fix-steam-1214/probe-out/queue`: `sv-mbx-npchome-1730-ts3native`, `sv-workday-resave-on-1655-ts3native` (+ its ScriptError xml), `sv-mbx-guid-1646`. A `triage-pack-...-sv-mbx-npchome-1730.md` exists there.

## Task 1, `lot-limit: queued-take-out lot=0x0 ms~193000` (FIXED in code, [verified] by reading the code and the log order)
Root cause: `RcStep` (CloudedRecloud.cs) measures the 60 s "in flight" retry window as `CbNowUs() - sRcNpcT0`. Only the harness begin
and the trigger begin (`RtStart`) reset `sRcNpcT0`. Two other job owners start `sRcJob` without it: the ep-venue re-cloud queue
(`CloudedBorn.cs` docs/405 §10, `sRcJob = sEvrJob = ...`) and the save-complete queue (`CloudedSaveAll.cs`). So the first
"in flight" answer of their job saw a stale clock (0, i.e. time since the first CbNowUs: 155-208 s) and was refused at once with the
never-allowed limit line. The lot was `sRtPending`, which is 0 for every non-trigger job. Log proof: in sv-mbx-guid-1215 and
sv-mbx-npchome the two limit lines come right after `cloudedborn: ep-venue recloud queued=1` and before the first harness `recloud begun`.
Fix: `RcBegin(job)` in CloudedRecloud.cs resets the clock and retry state; all four owners call it. The limit line names the job's
lot via new `RecloudCore.JobLot(op)`. Tests: RecloudTest.cs JobLot checks, 4 core mutants in run.ts MUTATIONS, W2 text pins for the
4 call sites, and a check that no file starts a `recloud:` job outside RcBegin. Next agent: confirm `node tools/selftest/recloud/run.ts`
is green (first run was in flight at the stop), record the mutant result with gate-check `--record-mutation`.

## Task 5, npchome regex (open)
Emitter `CloudedSaveLoad.cs:656` answers `npc-digest marked homes N` for `npc-digest-mark`, and `...homes N equal N differs 0` for
the check; repros.json steps (lines ~272069, ~272500, ~347904) match those. So the regex matches the code; the FAIL means the mark step
got the check line. Check in the npchome probe log which step's reply was the check line (step order or a reflect_call reply read from
a stale ring line) before changing any regex. If the harness reads the last DiagLine, that is the fault, not the regex.

## Tasks 2, 3, 4, 6, 7 (open, not started)
See the brief: 2 Lenovo EA rc=-24 log via dev PR #3 comment 7686672038; 3 sv-workday-resave-on rc=-21 objects=3 vs 2 (check with
travelhome `cloudedborn: differs ... rc=-21` row); 4 bp-vacation-saves new ScriptError; 6 OwnWait.Sleep pending path
(`SleepQueue597b.cs` ~253-263); 7 PR #1155 import (other lane handoff says valid separate fix; check `CbWorldLoaded` runs on every load).

## Still to do for the gate
Reserve counters only if a new one is added (task 1 adds none). builds.json `managed.rc1219-saves-1217`, docs entry (static review,
pre-mortem), PLAN line, queues rc1219-C-mbxguid (EA), rc1219-C-workday, rc1219-C-bpvacsave with version read-back + regexCases +
est. minutes, dry-run, selftest-all, gate-check, push to dev.

## Pass 2 (2026-12-17)
- Task 1 selftest green (recloud run.ts rc=0, 41 wiring pins + 49 pinned, RecloudCore mutants killed 3, survived 0; JobLot comma mutant equivalent, removed).
- bp-savematrix ms=155287 line: queue `clouding-1215-steam`, job `bp-savematrix-1215-steam` (matrix-ts3native.log); [verified] the limit line follows a `recloud begun` of the same job, so a second job owner (ep-venue or save-complete queue) started after it; the RcBegin fix covers both. Not further split without raw logs.
- Task 5 FIXED [verified]: npchome ts3native.log holds only `npc-digest homes 24 equal 24 differs 0`. The mark path returned its line to the step reply without `DiagLine`, so the log-count regex `npc-digest marked homes [1-9][0-9]*$` never matched. Fix: `DiagLine(mk)` in `CslNpcDigest` mark (CloudedSaveLoad.cs); pin in recloud run.ts. No regex change (regexCases already exist in the queues).
- Task 6: `OwnWait*` code is not on this base (only on other branches), so nothing to fix here; fold first.
- Tasks 2, 3, 4, 7: not started (need Lenovo EA log from dev PR #3, travelhome/sv-workday evidence, ScriptError xml, PR #1155 diff).
- Still open for the gate: build + builds.json `managed.rc1219-saves-1217`, docs entry, PLAN line, 3 queues, selftest-all, gate-check, queue dry-run.

## Pass 3 (2026-12-17, stopped at the context hook ~115k; no code change in this pass)
- Task 2 (EA `sv-mbx-guid` rc=-24 "saved scripts are missing", dev PR #3 comment 7686672038, build d36df9111): cause [verified] by code and history.
  `ClLoadNowImpl` (clouded.cpp) passed the page-in call and the bind counters `g_clBoundB/N` as arguments of one call; MSVC read the
  counters first, so a lot was judged by the binds of the lot before (first lot 0 of 0) and got -24. Fixed in d3a8ca1f98 (12-14,
  page-in call on its own line, case + mutant in clouded-test.h), which is on this base and in ef198c807. Proof on Steam (edition rule):
  `log-lines.ts --job sv-mbx-guid-1215-0306 --match 'rc=-24|scripts are missing'` = 0 lines; the job's only FAIL is the lot-limit line
  (task 1, fixed). Its one rc=-21 (0x6C11001ADE9027C0 281/286 census=ok) is the AW27 unbound NPC home, fixed in 4e408d8d5 (on base). No new fix.
- Task 3 (EA `sv-workday-resave-on` 11 refused page-ins, `objects=3 vanilla=2` on 5 lots): cause [verified in the Steam log of
  saveload-resave-1214-steam, sv-workday-resave-on-1655]: the third object is a late hidden `Sims3.Gameplay.Objects.Spawners.Spirit`
  (key 989EF3, hidden=3, parent none) that EA adds after the born census (`parts ... native=3 random=1 late=1 late-objs=[...]`, lot
  0xF32A0015C37424A0). The id-set judge `ClDeferWhole` + `SgRowExtra` (savedefer3, on base) judge by the saved ids: that log has 0
  `rc=-21|ids-differ|saved-ids lost|cloudedborn: differs` lines and the job PASSed (12-14 Steam, 80542f54fb). Who creates the Spirit:
  [inferred] an EA spawner at world start. No new fix.
- New, open (travelhome-sv-1215, ef198c807, survey row 10): Maywood Glen 0x090800218A79BDF0 (community) pages in short, sliced
  `rc=-21 objects=18 vanilla=26`, `read-whole why=not-reached`, managed census none (811c9dc5 = empty FNV), `save-guard ... objects=18
  source=26`. Its mark said `objects=26 random=8` (Ingredient x4, SoilAutoPlant x4 among the classes); the page-in has random=0. [inferred]
  the 8 missing are exactly the random set (planted ingredients/soil not recreated), so the lot is short by its random objects, not lost
  data. Next: compare the mark classes with the page-in classes (one `cloudedborn: marked` line vs a census at page-in) and decide
  whether random-equal applies (memory "random-equal OK") or the page-in must restore them. Log pieces used: 1 of 6 on that log.
- Task 4 (bp-vacation-saves ScriptError `...09-11-52__9D24D586.xml`) and task 7 (PR #1155 diff, `CbWorldLoaded` on every load) NOT
  started. Note for task 7: d3a8ca1f98 moved `SgShortReset` out of `SbReset` (which `CbWorldLoaded` reaches) to `CbWorldQuit`.
- log-lines.ts hit its 30 calls/hour cap (shared); the next agent can use Grep with head_limit on one log (6 pieces).
- Still open for the gate (unchanged): build + builds.json `managed.rc1219-saves-1217`, docs entry (static review, pre-mortem), 3 queues
  (rc1219-C-mbxguid, -workday, -bpvacsave) with read-back + regexCases, mutants on changed code, selftest-all, gate-check, dry-run.

## Pass 4 (2026-12-17, stopped at the context hook ~110k; no code change in this pass)
- Survey row 10 (Maywood Glen 0x090800218A79BDF0, travelhome-sv-1215 0144 log, 4 of 6 log pieces used):
  - REFUTED [verified, CloudedBorn.cs CbStateMk ~l.950]: "the missing 8 are the random objects". Random objects (`CbRandomObj`:
    fruit on a Plant, shroom plants, ...) go to `s.Rand` in an else-branch and never enter `s.Classes`/`s.Count`; the mark's class
    list sums to exactly 26 (`objects=26`) without them. So vanilla=26 already excludes the 8 random fruit; 18/26 is 8 real objects short.
  - Not this lot only [verified, log]: 10 born page-ins in that session are rc=-21 short (mostly 0x0908 community lots:
    0x0908001E410F7200 23/35, 0x0908001F824947A0 16/30, 0x0908001F397A8970 8/16 (the SoilAutoPlantLime lot of docs/370 §3920),
    0x0908001D21C2C960 14/30, 0x0908001D2809F2B0 16/32, 0x0908001FDB5CDC40 12/26, ...); every born page-in logs
    `bornscript: ... queued 0 bound 0 ... held left 91` (sliced and whole alike).
  - Cause [inferred, not yet proven]: the page-in check (`CbCheck` path, CloudedBorn.cs ~2292-2345) judges the lot at the page-in tick,
    while all 18 objects still have no script proxy (`ensure-held at=check state=unbound noscript=18`, managed census 811c9dc5 = empty);
    `ensure-late at=step was=unbound` only comes later. The 8 missing are [inferred] the objects EA's scripts create at startup
    (4 SoilAutoPlant -> 4 PlantLargeTree + 4 Ingredient seeds; random=0 at the page-in fits: no tree, so no fruit). docs/370 §16 says
    "the page-in re-runs EA's soil creation", so they should appear after the scripts start; nothing re-judges the lot after
    `ensure-late` (no later line for this lot), so whether the lot ENDS short is unknown.
  - Next (in order): (1) read EA `SoilAutoPlant` (game-copy/decompiled/Sims3GameplayObjects, grep `class SoilAutoPlant`): which hook
    creates the plant + seed (OnStartup / world-builder only?). If world-builder only, born lots lose them for good: fix = run EA's
    creation for soils with no plant at page-in (exact, EA's own call). If OnStartup: fix = judge (or re-judge) the count after
    `ensure-late` (scripts started), not at the check tick; pin in selftests. (2) why `bornscript queued 0` everywhere (ScriptPairs
    empty) - check whether native records pairs on the born page-in path at all (`[Clouded] KeepScriptState=1` is set in that job).
- Task 4 (bp-vacation-saves ScriptError) and task 7 (#1155 / `SgShortReset` moved to `CbWorldQuit` by d3a8ca1f98) still NOT started.

## Pass 5 (2026-12-17, stopped at the context hook ~111k; no code change in this pass)
- Task 7 (#1155, d3a8ca1f98: `SgShortReset` only in `CbWorldQuit`, no longer in `SbReset` at `CbWorldLoaded`): SETTLED, no fix.
  - [verified, log] `ts3fixes: world quit` comes before every later world load: travelhome-sv-1215 0144 (SunsetValley -> quit ->
    Egypt -> quit -> SunsetValley) and bp-vacation-saves-1215 0102 (3 loads of NewDowntownWorld, a quit before each reload). The first
    load of a session starts with empty statics. So the save-guard lists never carry from one world/save into the next.
  - [verified, source] `World.OnWorldQuit` is a native callback (SimIFace World.cs, WorldEvent registration); `CbWorldQuit` is
    subscribed unconditionally in `ApplyCloudedBorn`. `sSgSaved` was cleared at both points before; now at quit only (a subset change).
  - Open gap [inferred, low]: a world load that fails and returns to the menu without `OnWorldQuit` would keep load-now entries of
    that world; only a reload of the same world could match the lot ids (a refused save of that lot, not data loss). No evidence a
    failed load skips the quit; not fixed.
- Task 4 (bp-vacation-saves ScriptError `...09-11-52__9D24D586.xml`), cause NOT settled:
  - Stack [verified, xml l.60-70]: NullReferenceException in `Motives:CreateOrig` IL 0x2a0 <- `Fixes+MotivesHook:CreateMotives` 0x8f
    <- `Sim:CreOrig` 0xa0 <- `IpSimHook:CreateOrig` <- `RhGateSimHook:OnCreation` <- `GameObject:InitOrig` <- `DrInitHook:Init` <-
    `ScriptProxy.SetLogic/CreateLogic` (a Sim's script being created).
  - IL of EA `Motives.CreateMotives` [verified, ilspycmd on game-copy/assemblies]: 0x285 `get_Household` + 0x28a callvirt
    `UpdateMotivesToLookAfterPets` (pet branch, last statement), 0x290 human branch starts, 0x298 `get_Age` (SimDescription is
    already read at 0x0 so it cannot be null there). So 0x2a0 is nearest the pet branch's `mSim.Household.UpdateMotivesToLookAfterPets()`
    with Household null [inferred: Mono's IL offsets for these frames are not exact, see next].
  - IL of our hook (clouding-1215-steam build/Ts3Fixes.dll, EaFixes.cs unchanged since 12-14): CreateOrig calls at 0x36 (mnh switch off),
    0x72 (mnh stand-in, inside try/finally 0x78-0x92), 0xc3 (plain path), 0xcc (pet path inside `catch NullReferenceException`).
    0x8f is not an instruction start (inside the finally's SetValue). A pet with null Household goes to 0xcc (caught, no xml) unless
    `eanullguards` was off for that job -> 0xc3. Next: check the job's ini for `eanullguards` and the counters [387]/[3996]/[3997] via
    status.ts/verdict.ts (log-lines.ts hit its 30/h cap in this pass); if eanullguards was ON, the frame is the mnh path (human, stand-in
    set) and the throw is somewhere else in CreateMotives -> read the human branch past 0x290 (OccultManager null at `simDescription.OccultManager.CreateMotives`
    is the next candidate). Scratch IL dumps were in the session scratchpad only (regenerate with `ilspycmd -il <dll>`, ~3.4M lines, grep).

## Pass 6 (2026-12-17, stopped at the context hook ~120k; code change, WIP)
- Short-lot fix (task 10, Maywood Glen rc=-21 18/26) in code, NOT yet compiled as the whole Ts3Fixes.dll:
  - `CloudedCore.CheckHoldUnbound(replayed, passes, ensureState)`: in `CbRunChecks` after `CheckReady`, before the replay, the check
    holds while `CbEnsureState` is unbound, up to `kCheckMaxPasses` (CbStarted drops proxy-less objects from nat, so CheckReady passed
    with noscript=all).
  - `CbFinish` now returns bool and is split: after the `RcIsOut` return, a lot still in `sCbEnsureHeld` (not saving) goes to
    `sCbJudgeLate` (`judge-late` diag line) and returns false; the judge part is `CbJudge(k, lot, pf0, pf1)` (treasure check on).
    `CbEnsureLate` judges a deferred lot via `CbJudgeLateRun` (CbJudge + MpQueue + SmLateRun) when `CloudedCore.JudgeDue(ready, now,
    ++k.LateLooks)`: ensured, a save (`now`), or `kJudgeLateLooks`=5 looks. CbRunChecks skips MpQueue/SmLateRun when not judged.
    Both world resets clear `sCbJudgeLate`; a gone lot drops it. Re-cloud rows (RcIsOut) and save-time finishes (`sSaveBarrier`) judge at once.
  - CloudedBornScript.cs BsBind: the `bornscript: lot=... queued` line only when `n > 0` (the lot owns queued pairs).
  - Selftests: cloudinggates pins for both predicates (10 Eq, 168/168 core mutants still killed; no mutants added yet FOR the two new
    predicates), bornensure 26/26 (stubs for the late judge, mutant text updated), cloudedmodplaced pin updated (CbFinish->MpQueue in
    the loop and the late judge). saveguard selftest FAILS `shape: every save of EA asks the guard: both forwarders only run inside the
    barrier` - not checked whether pre-existing on the tip (454ed3c8ae) or caused here; check first.
- Next (fresh agent): (1) build Ts3Fixes.dll (repo managed build script) - the split is uncompiled; (2) saveguard FAIL above;
  (3) mutants for CheckHoldUnbound / JudgeDue in cloudinggates run.ts + wiring pins (hold before replay, judge-late) in bornensure;
  `gate-check --record-mutation`; (4) docs/51 line (brief text in the C2 task; reserve the I-id via tools/registry.ts) + docs/370 note;
  (5) task 4 (bp-vacation-saves eanullguards + counters 387/3996/3997) still not started; (6) build/queues/gate wrap.

## Pass 7 (2026-12-17, stopped at ~111k; compiled, selftests partly run)
- Ts3Fixes built clean (build-fixes.ts; game-copy junction made in the worktree; remove with the cleanup tool). refs-resolve 0 unresolved.
- saveguard shape FAIL was PRE-EXISTING (identical CloudedBorn.cs hook lines at 454ed3c8ae): the unused v0.3.4/v0.3.5 frozen hook bodies call SaveGameOrig/SaveTravelOrig outside the barrier (count === 1 stale) and SaveTravelHook uses `uint r = SaveTravelOrig()` (regex wanted `return`). Pin fixed in tools/selftest/saveguard/run.ts (frozen bodies excluded, `uint r = |return `); 253/253, 27 shape ok.
- Mutants: 11 markers in CloudedCore.cs (6 CheckHoldUnbound, 5 JudgeDue), all KILLED by cloudinggates (manual loop, script not committed). `run-mutants.ts --check cloudinggates` does NOT work: the 28 older markers are killed by other selftests, so it reports them SURVIVED. Use a check that runs every selftest touching CloudedCore.cs (or selftest-all --changed) if `gate-check --record-mutation CloudedCore.cs --killed 11` needs the official record; not recorded yet.
- Wiring pins added in bornensure/run.ts (hold in check loop, late judge in CbEnsureLate, CbFinish defer, both resets clear sCbJudgeLate); bornensure 26/26 killed. cloudinggates 168/168 core + 20/20 shape.
- docs/51 section 865 written (reserved ledger-865). docs/370 note not written.
- Left: record-mutation, builds.json `managed.rc1219-saves-1217` (lineage per earlier handoff), selftest-all --changed, gate-check, PLAN line, queues, task 4 (eanullguards, counters 387/3996/3997) for the Opus pass.

## Pass 8 (2026-12-17, stopped at the context hook)
- Stale mutation journal (inflight 5bd12086...): main checkout probe-out/mutation/inflight. No mutant process alive, CloudedCore.cs clean in the worktree. Cleared with `repairInflight(mutDir)` from tools/harness/run-mutants.ts (file equals orig: journal removed); inflight dir now empty, `mutant-left` should PASS.
- REAL regression found and fixed: pass 7 made `CbFinish` return bool and moved census/catch-up into `CbJudge`; selftests that slice `static void CbFinish(` broke silently because the selftest-all lane mode DEFERS timing checks (cloudedcensus, csldeferredcatchup were never run). Fixed: cloudedcensus, cloudedmasterpush, cloudedsliced, csldeferredcatchup now slice `static bool CbFinish(` (+ `CbJudge` body for the census and catch-up order pins). The 4 plus bornensure/cloudinggates/cloudedcarry etc. all rc 0 when run directly. Run `node tools/selftest-all.ts --timing --only tools/selftest/<name>/run.ts` style or the full `--timing` before handoff: other deferred timing selftests may hide more.
- Mutation record for CloudedCore.cs (39 markers): NOT recorded. `run-mutants.ts <file> --dry` default check selects 0 scripts. Working check (baseline green, 7 min): `node tools/selftest-all.ts $(grep -rl CloudedCore tools/selftest/*/run.ts | sed 's/^/--only /') --timing --no-lock` (36 selftests, 72 words), too slow for 39 mutants (~4 h). Use a fail-fast sequential check instead: loop `node tools/selftest/<t>/run.ts || exit 1` over the same 36 (cloudinggates 82 s, cloudedcensusflags 60 s, cloudedidentity 41 s, rest under 30 s). Run it in the background with run-mutants (no timeout wrapper), build and selftest-all FIRST (mutation edits CloudedCore.cs), then `gate-check.ts --record-mutation` if run-mutants does not.
- Queues written (not dry-run; need the build registered first): tools/harness/queues/rc1219-C-mbxguid.json (EA, sv-mbx-guid), rc1219-C-workday.json (Steam, workday off/on), rc1219-C-bpvacsave.json (Steam, bp-vacation-saves). Pinned to `ts3fixes.package.rc1219-saves-1217-{steam167,ea169}`, native pair of clouding-1216-main, gateBranch bugfix/rc1219-saves. Notes: asi/ini for EA use `-ea169` asi + shared ini; check names exist.
- Still open: build (tools/setup/build-fixes.ts [--tag]; steam167 and ea169 packages, lineage clouding-1216-main; register with `node tools/builds.ts add ... --name ts3fixes.package.rc1219-saves-1217-steam167` and `register <set> --lineage clouding-1216-main`), selftest-all --changed, queue dry-run, mutation record, PLAN line 2331 refresh, docs/370 note, gate-check, task 4 (eanullguards 387/3996/3997).
- Pass 8 addendum: direct runs of other selftests touching CloudedCore.cs still exit 1 (deferred timing checks, never seen in lane mode): recloudtrigger ("source shape: the job is the existing re-cloud op (frozen sliced page-out)"), rhcloud (shape 22/23), unloaddesim ("G1 belt: after both page-in checks and before the load pass asks UdAway"), householdexempt, recloud (references CbFinish; 191 s). Not yet checked against base a13e7c886f: find which are pass 6/7 regressions (likely sCbRcJob/RcBegin or CbFinish/CbJudge shape pins) vs pre-existing, then fix pins.

## Pass 9 (2026-12-17, wrap; build, selftests, queues, docs; mutation + gate moved to the Lenovo)
- Built Ts3Fixes (`--tag rc1219-saves-1217`), sha256 ccbc2c2d17a5...; builds.json rows `ts3fixes.package.rc1219-saves-1217-steam167` (lineage clouding) and `-ea169` (lineage clouding-ea169), same bytes (EA binds by name, docs/235; no EA assembly dir on this machine). Registered with `--no-repin`. Matches the two rows pass 8 had committed (same sha).
- Own breakage fixed (pinned the old `sRcJob = "recloud:0x"` / `return; }` text): recloudtrigger, rhcloud, savecomplete (`RcBegin(...)`), unloaddesim (`return true; }` after CbFinish bool). `selftest-all --changed`: 310 PASS 0 FAIL. householdexempt anchor `uint r = SaveGameOrig(info, bIsTravelling);` is not unique at base a13e7c886f either (3 hits in frozen bodies): PRE-EXISTING, not fixed here (its csc FAIL seen once was a run collision with a parallel selftest-all).
- Queue dry-runs rc1219-C-mbxguid/-workday/-bpvacsave: only red rows are `pin: ... not reachable` for `ts3native.asi|ini` and `ts3agent.package` `clouding-1216-main[-ea169]` (those files are not staged under game-copy on this machine); stage them (integration lane build) before any run. No other red rows.
- PLAN line 2331 and docs/370 note written.

### Remote gate request (Lenovo) - branch `bugfix/rc1219-saves` at `54f148aae9` (later commits on the branch are doc-only; the kit pins this sha)
1. `git fetch dev && git checkout bugfix/rc1219-saves`; `node tools/harness/cleanup.ts gate`.
2. Scoped mutants, only CloudedCore.cs markers in the CheckHoldUnbound / JudgeDue / CbJudge area (11 markers, pass 7: 6 CheckHoldUnbound, 5 JudgeDue; the 28 older markers are not ours). Check = fail-fast sequential over the selftests that read CloudedCore.cs:
   `node tools/harness/run-mutants.ts mods/ts3fixes/src/CloudedCore.cs --check "bash -c 'for f in $(grep -rl CloudedCore tools/selftest/*/run.ts); do node $f >/dev/null 2>&1 || exit 1; done'"` (36 selftests, ~7 min per mutant when green; cloudinggates 82 s, cloudedcensusflags 60 s are the slow ones). If the full 39 markers run ~4 h is too long, restrict with the marker filter the tool offers, or run just the 11 and record `--killed 11`. Expect: all killed (pass 7 killed them with cloudinggates alone).
3. `node tools/harness/gate-check.ts --record-mutation mods/ts3fixes/src/CloudedCore.cs --killed N [--survived N --equivalent a,b]` unless run-mutants records it.
4. `node tools/selftest-all.ts --timing --max-hours 3` (full) then `node tools/harness/gate-check.ts --branch bugfix/rc1219-saves --json`. Known pre-existing: householdexempt anchor (see above).
5. On PASS: push `refs/notes/gates` to dev (`git push dev refs/notes/gates` with the token helper).

### Pass 9 addendum: direct timing run of the 36 CloudedCore/CbFinish/CbJudge selftests
All pass except `recloud` (our breakage: the mutant pin for the CloudedBorn.cs try/catch did not know `judged = CbFinish`; fixed, rc 0, 187/187 mutants caught) and `householdexempt` (PRE-EXISTING anchor, not unique at base a13e7c886f).

## Stopped 12-17 night (C2 ea169 r2 repin)
Head f5dce23991 (nothing committed; uncommitted in worktree: builds.json cherry-pick -n of 3a3902f35a = r2 rows, and tools/harness/queues/rc1219-C-{mbxguid,workday,bpvacsave}.json).
- Done: repin sv-mbx-guid (only ea169 job) asi/iniBase to game-copy/clouding-1216-main-ea169-r2/; ts3native version regexCases strengthened (real log line form "ts3native 0.36.368-cm1216 <date>", noMatch cm1217 / cm1216x / cc1216); dry-runs preflight ok for all three; morning-decisions.md lines appended.
- Not done: selftest-all --changed (killed), commit, push to dev, kit rebuild (exchange C2-ea169 folder already holds r2 asi a0373b80), PR #3 comment.
- Next: `node tools/selftest-all.ts --changed` (no --timing), commit, push dev, confirm kit via tools/harness/send-to-lenovo.ts, then the one PR #3 comment.
