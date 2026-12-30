# Handoff: clouded rabbit-hole PARTIAL re-cloud (2026-12-11, WIP 2, context cap)

Branch `feature/clouded-rabbithole-1211`. Reserved: docs/1003, docs/51 §831. Rodney 2026-12-11: PARTIAL re-cloud (keep the rabbit
hole + door jigs live, page out the rest; NPCs inside stay inside; household / selected / unknown-scope Sim inside keeps the lot).

## Decision taken [verified]
NPCs inside stay inside the kept rabbit hole: no cancel, no far step. `WorkInRabbitHole.cs:277-281` (decompile): `DoLoop` false on a
cancel, `FinishWorking()` still runs (pays the hours worked), then `kWorkCanceled`. No cancel = EA pays the shift once at its end.

## Done (agents 1-2)
- Native `clouded.cpp`: `[Clouded] RabbitHoleCloud` (needs KeepObjects=1, default 0, read-back in the "born version" log line);
  Mark op 14 = `ClRhKeepArm` (kept id into the §56.5 identity set, only for the lot of the open page-out), op 15 = switch read-back;
  `ClPageRowFlags(keeps)`: page row gets CL_KEEPS -> its page-in runs keep gate 2 (kept record = twin, EA tail destroys it; the rest
  loads around it; `ClKeptOn` lets the before-check pass). OutBegin clears the arm, OutWrite consumes it. CL_IC_VERSION 13.
  `clouded-test.h`: arm/flags asserts. `ts3native.ini`: `RabbitHoleCloud=0`.
- Managed: `CloudedRhCloudCore` rewritten (Decide off/keep/cloud, Trim, Left). `CloudedRabbitHoleLive.cs`: `RkBegin` (keep set by
  type over the native vector via `CloudedCore.KeepPlan`, inside Sims from rh + proxy `ActorsUsingMe`), `RkTrim`, `RkStays`, `RkSims`,
  `RkKeptRef`, `RkArm`; `RhRecloudGate` returns `MtRecloudRefusal` only when armed. `CloudedRecloud.cs` RcOut: RkBegin after the first
  census, RkTrim after each re-census + frozen `now`, `RkSims` in RcFacts, desim-in-flight skips inside NPCs, RkArm before OutWrite
  (OutAbort on refusal), drop `left` via `Left(..., KeptOn)` (`RcSlice.RkKept`). `UnloadDesim.ClearArea` skips inside NPCs.
  `CloudedIdentity.CiStep`: kept objects are no holders. `CloudedBorn.cs` CloudedIc: `RhCloudOn`, `RhKeepArm`.
- `tools/selftest/rhcloud/{run.ts,RhCloudTest.cs}` (11 mutants, 13 shape rows). FIRST RUN FAILED at csc compile: read the csc error
  (`node tools/selftest/rhcloud/run.ts`; likely CloudedCore.cs needs more sources, copy the source list of a selftest that compiles
  CloudedCore.cs, e.g. grep `CloudedCore.cs` in tools/selftest/*/run.ts).

## Done (agent 3, 2026-12-11)
- rhcloud selftest compiles (needed UnloadDesimCore.cs): shape 14/14, rules 19/19, mutation 11/11 killed (recorded with
  gate-check for CloudedRhCloudCore.cs); registered in tools/selftest-all.ts (CSC).
- Counters 9236-9243 (`fixes-9236`, reserved with the liveness branch's registry.ts, which has the 9200-9999 maintainer block;
  9200-9231 liveness, 9232-9235 nraas): [9236] keep sets armed / [9237] kept whole, household/selected/unknown-scope inside /
  [9238] kept whole, unknown scope / map tag / no keep set / [9239] NPCs left inside / [9240] objects kept live / [9241] native
  keep arm failed / [9242] spare / [9243] errors. `kCounterSlots` 7000 -> 10000 (same value as liveness-g; merger: take one).
  This branch's tools/registry.ts lacks [9200, 9999] in MAINT_FIXES: it comes with world-liveness-g.
- Household commute [verified in source, not run]: no new trigger. `CldSimRefs` (CloudedCensus.cs) pins the lot of every queued
  interaction target; the kept rabbit hole stays live, so a queued work trip pages the lot in before departure. Route-through
  `HpMust` (kCloudedHouseholdPlan, ships True) is the second net. Re-cloud rows are in CbIndex, so CbScan walks them.
- ts3fixes + native compiled (native selftest passed inside build.cmd); logs build/rhc-*.log. `cmd start /low /wait` returns 0 even on
  failure: read the log (`selftest ok`, `built`), never its exit code.

## State at stop (agent 3)
- Builds (code commit bf7d4eba8, `builds.ts check` OK): `ts3fixes.package.clouded-rabbithole-1211`
  3da2136cc3de407a985507083b37147eeaf8597089623c38d87893ea59346498; `ts3native.asi.clouded-rabbithole-1211`
  bc22996faa9dbe97976cd6eda8d5fd4e1a793d795184697c32838ee253c22839 (version string still 0.36.341-cc1208yhb1, shared with
  older builds: pin by sha, not version).
- Slots 9236-9243: no overlap with 9200-9235 (liveness, nraas); `registry.ts check --worktrees` names none of them.
- selftest-all STILL RUNNING at stop: log build/rhc-selftest-all.log, node pid 43824; 382 PASS, 0 FAIL so far. Slow because it
  waits on the shared selftest lock. It started before the last edits (Fixes.cs line endings, builds.json), so its stamp is not
  for the head: use it to classify FAILs, then do a full run on the head. Agent 3's monitor expires by itself in 30 min.

## Next (agent 4)
0. LIKELY DESIGN GAP [inferred], settle before the queue: CbScan passes the unfiltered Sims to `CldFacts`, so an NPC working
   inside gives SimsOn / SimRefers, and a `keeps` row skips `UdLive` (CloudedBorn.cs CbScan). A lot paged out with NPCs inside
   would page in again at the next scan (safe, but flaps and gains nothing). RcOut filters them with RkSims; the live scan does
   not. Any fix must still page in for household, selected and unknown-scope Sims.
1. Queue `clouded-rabbithole-1211` (SV), `gateBranch`, dry-run, no chain: household Sim at work keeps the lot; household commute
   to a partial row pages it in before arrival (log `clouded-household: pagein lot=.. why=route`); NPC careers unchanged after
   page-out/in (level, pay, hours); rabbit hole survives (same id); no duplicate objects; liveness; read-back regex
   `RabbitHoleCloud=1`, counter regexes for 9236 (>0) / 9241 (=0) / 9243 (=0), each with regexCases.
2. docs/1003 (design, static review, pre-mortem, counters), docs/51 §831, PLAN.md, fix ledger, docs/registry.md row text.
3. Classify any selftest FAIL, selftest-all on the head, gate-check `--branch feature/clouded-rabbithole-1211 --json`.

## Pre-mortem / risks [inferred]
- Sims inside a rabbit hole may be in the native lot vector: RcObjectsRefusal "a Sim" then refuses (lot stays, safe).
- FpoEnd (frozen page-out) compares the census set with the dropped set: kept objects may FAIL it (stepped mode only).
- A household Sim commuting to a clouded rabbit-hole lot: routing around clouded lots; check page-in on approach in the queue.
- A partial row that survives a save (pre-save page-in failed): after reload the identity set is empty; RkLive still twins live
  records, but the before-check may return -7. Pre-save page-in retries then refuses the save (existing rule).

## Agent 4 (2026-12-11): design gap coded, NOT COMPILED, NOT TESTED (context cap)
This replaces "Next" item 0. Selftest run pid 43824 was ended. The builds in builds.json do NOT contain this code.
Edited in `mods/ts3fixes/src`:
- `CloudedRhCloudCore.cs`: `Hidden(on, player, listed, distSq)`, `ExitPagesIn(rowOut, player, seen)`, `Decide` has a 6th argument `atDoor`.
- `CloudedRabbitHoleLive.cs`: `RkScanBegin` / `sRkScan` (hidden NPCs per lot, set only around CbScan and RcFacts, null = every Sim counts),
  `RkHiddenOn`, `RkSimsOn`, `RkHidden`, `RkExit`; RkBegin refuses on a Sim at the door (retry). [9242] = page-ins before a walk-out.
- `CloudedCensus.cs`: CldSimRefs and `f.SimsOn` leave the hidden NPCs out. `CloudedBorn.cs`: CbScan wraps CbScanBody.
  `CloudedRecloud.cs`: RcFacts wraps RcFactsBody. `CrowdPort.cs`: CpExitHook.ExitHook calls `RkExit(this, a)` first.

Why "on ActorsUsingMe" alone is not "inside" [verified, RabbitHole.cs AnimateEnterRabbitHole / AnimateExitRabbitHole]: EA adds the Sim to
the proxy's users BEFORE the walk-in and removes it AFTER the walk-out, so a listed Sim can be visible on the door slot. Hidden = listed
and within 0.5 m (XZ) of `PositionToHideSimInRabbitHole` (EiffelTower overrides it; read by reflection).
Exit path [verified]: wait kNpcExitFreq, SetPosition(exit slot), FadeIn, door, RemoveFromUseList, PopPosture; then
`WorkInRabbitHole.AfterExitingRabbitHole` sends an NPC home (Sim.MakeSimGoHome). Seen lot: RkExit pages in before that (CbFirst, sync).
Unseen lot: from the walk-out the NPC counts as outside, so the next scan (1 s) pages in as today; a `keeps` row still skips UdLive, so
no worker is de-simmed at the end of a shift. This is a choice [inferred to match "existing unseen rules"]: UdLive there would fade every
worker out after work and thin the world. Ask the coordinator if they meant that instead.
Still counts as today: an NPC on its way there (queued interaction, not inside yet) pages the lot in, so a shift start pages in.

Door jigs (1208y hbdock: lots lost RabbitHoleDoorJig; another agent owns it): read in source, no dependency found. The keep set needs
only the rabbit hole, RkArm arms only ids in the live census, the hidden test reads no jig. Not checked: native before-check when an
armed jig dies while the lot is out (`ClKeptOn`). Add a KeepPlan selftest row with a rabbit hole and no jig.

### Next (agent 5)
1. `tools/selftest/rhcloud`: pass `atDoor` to every Decide call; add rows for Hidden / ExitPagesIn / atDoor / no jig; fix the mutant anchors
   ('empty keep set clouds' and 'one kept object': the line now ends `kept <= 0 || atDoor > 0) return kKeep;`); add mutants for each new
   term; shape rows for the call sites; the counters shape row needs `kRkExitPageIn = 9242`. Update the registry text of 9242.
2. Compile, run the rhcloud selftest and --mutate, record it, rebuild, re-register, `builds.ts check`.
3. Queue. Gap found [verified]: the harness picks (CloudedRecloud.cs RcWouldRefuse and the pick loops) refuse a rabbit-hole lot
   (RcObjectsRefusal, ObjectsInUse over untrimmed ids), so use `recloud:0x<id>` or add a pick kind "rabbithole". Check whether any
   non-harness path ever picks one: if not, the feature never starts in normal play.
4. Then docs/1003, docs/51 §831, PLAN, fix ledger, docs/index.md, `selftest-all --changed`, gate-check to probe-out/gate-rhc.txt.

### Door jigs, from the hbdock triage agent (reported to this lane, not re-checked here)
A kept rabbit hole remakes its RabbitHoleDoorJigs with new ids at world load, so id checks (IsKept, §219 live ids) miss them and
CbKeptNote files them as spawns. Match jigs by class, not by id. Here: RkBegin already picks kept objects by type from the live census,
but `sRkKeep`, RkKeptRef and the native arm (RkArm, `ClKeptOn`) go by id: check them for a partial row that outlives a world load.
Their planned fix (CloudedBorn.cs CbKeptNote, selftests identitykeep and epcensus) is theirs; expect a merge in CloudedBorn.cs.
Details: docs/handoff/hbdock-doorjig-1211.md in the main checkout.

## Agent 5 (2026-12-11): picks, identity, churn counter. START HERE; this replaces every "Next" list above
- Normal play [verified in source]: the only non-harness re-cloud entries are ScStep (CloudedSaveAll.cs, after a game save) and Cb2FeedStep
  (CloudedSecondMark.cs). Both name the lot and RcOut decides, so a rabbit-hole lot is accepted with RabbitHoleCloud=1. Nothing re-clouds a
  lot that a must-load scan paged in until the next save: expect at most one out/in pair per save, not per shift.
- Harness picks now use RcPickOk (RkBegin trims first): `recloud`, `recloud-npc`, `recloud-kind:rabbithole` accept such a lot when the
  switch is on, refuse it off. RcMove's own check is unchanged (it only refuses more).
- Kept jig that dies while the lot is out [verified in source, selftest]: ClKeptOn counts live ids only, the page-in runs, the dead jig's
  page record is twinned and destroyed by EA's tail (never restored). The census line then says `differs` ([kRcInDiffer]), expected.
- Native gaps found and fixed: stale kept ids of a lot (an earlier load or page-out) twinned objects that were really paged (role givers,
  unslotted objects), so ClRhKeepArm starts the lot's identity over each page-out; a full identity table now refuses BEFORE the twin-all rule;
  a kept id on the mark's cloud list is twinned on page-in (it would have desynced the stream).
- World load: rows (g_clSetN = 0) and the native identity are cleared at world quit, so no partial row outlives a load; managed sRkKeep /
  sRkInside / sRkScan / sRkLot are now cleared at load and quit (RkWorldReset). Selftest rows added. The hbdock fix in CbKeptNote stays theirs.
- Counters (registry fixes-9246): [9246] partial lots paged in again, any cause; [9247] of those, for a Sim on the lot or on its way (NPC work
  trips, household commutes included; the `recloud in-why` line names the cause). Churn = [9247] against [9236] per sim day.
- Build command: `TS3_REF_DIR=C:/.../game-copy/assemblies node tools/setup/build-fixes.ts` (this worktree has no game-copy junction).

### Next (agent 6)
1. If builds.json still has the bf7d4eba8 hashes: rebuild / re-register both (see the commit log), `builds.ts check`.
2. Queue, docs/1003, docs/51 §831, PLAN, fix ledger, docs/index.md, selftest-all, gate-check (agent 4's items 3-4).

## Agent 6 (2026-12-11): native mutants, harness ops, repro, queue (context cap, hand off)
- Native 1211c built on the final code of that moment and passed its selftest (asi registered, `builds.ts check` OK). Then I changed native
  again (testable arm helpers `ClRhArmBegin` / `ClRhArmTake`, new asserts in clouded-test.h): REBUILD running at stop, log `build/rhc-native2.log`,
  out `native/ts3native/build/native-rhcloud-1211d` (low priority; read the log for `selftest ok`, not the exit code). When done: replace the
  builds.json line `ts3native.asi.clouded-rabbithole-1211` (new sha) with `node tools/builds.ts add <asi> --name ... --commit <head>`, `builds.ts check`.
- Native mutants: `tools/selftest/rhcloud/native-mutate.ts` (11 mutants of clouded.cpp keep arm, run with `node tools/selftest/rhcloud/native-mutate.ts`,
  ~15 min): 11/11 killed (first run 3 build-failed + 2 survived: fixed by the helpers and safer mutant texts). `gate-check.ts --record-mutation
  native/ts3native/clouded.cpp --killed 11` was run; confirm with `gate-check.ts --branch feature/clouded-rabbithole-1211 --json` (the gate agent reruns).
- ts3fixes harness ops (CloudedRabbitHoleLive.cs `RhHarness`, dispatched from CloudedRecloud.cs RcHarnessOp, all log their answer with DiagLine):
  `recloud-rhsnap`, `recloud-rhdiff` (rabbit-hole ids + every NPC job by reflection over Pay/Salary/Hour/Time/Level/Days props), `recloud-rhwork` (sample of NPCs
  inside rabbit holes), `recloud-rhplayer` / `recloud-rhnpc` (pick the lot with a household Sim / the most hidden NPCs inside and re-cloud it), `recloud-rhstay`,
  `recloud-rhstatus` (counters 9236-9243, 9246, 9247 + sim day). ts3fixes rebuilt (build/ts3fixes.package) AFTER these edits: builds.json
  `ts3fixes.package.clouded-rabbithole-1211` is STALE: re-register (`builds.ts add build/ts3fixes.package --name ... --commit <head>`; remove the old line first).
- Repro `recloud-rabbithole-sv` in tools/harness/repros.json (fix-repro-check ok). Queue `tools/harness/queues/clouded-rabbithole-1211.json`
  (jobs sv-rh-on / sv-rh-off, gateBranch set, regexCases for every regex). Dry-run FAILED only on missing game-copy pins: stage
  `game-copy/ts3native.asi.clouded-rabbithole-1211` (the 1211d asi), `game-copy/ts3native.ini.clouded-rabbithole-1211` (copy of native/ts3native/ts3native.ini),
  `game-copy/ts3fixes.package.clouded-rabbithole-1211` (build/ts3fixes.package), then rerun `node tools/harness/queue.ts tools/harness/queues/clouded-rabbithole-1211.json --dry-run`.
  The queue's logRequire for the household refusal assumes the refusal line is `recloud refused lot=0x..: rabbit-hole cloud kept: N household, ...`: check RcOut's refusal DiagLine text.
- NOT DONE: docs/1003 (design, static review, pre-mortem, counters), docs/51 §831, PLAN.md, fix ledger, docs/index.md line, own-lane selftests rerun on head
  (rhcloud run.ts, native selftest in the 1211d build), `registry.ts check --worktrees` for 9236-9247.
- Jig overlap with bugfix/clouded-doorjig-1211 (CloudedBorn.cs CbKeptNote): this lane touches CloudedBorn.cs `CloudedIc.RhCloudOn / RhKeepArm` and CbScan (CbScanBody wrap), not
  CbKeptNote; sRkKeep / RkKeptRef / RkArm go by id (jigs by type in RkBegin): the same functions as the jig fix only if it edits CbScan.

## Agent 7 (2026-12-11): finish
- Native 1211d finished on final code, selftest ok (build/rhc-selftest-1211d.log); ts3fixes unchanged since its build. Both re-registered (asi 4622cbdfab72, ts3fixes bc1a769de8bd), `builds.ts check` OK, game-copy pins staged, queue dry-run OK (0 fail).
- Queue: ON arm sets Clouded.KeepObjects=1 + RabbitHoleCloud=1 (native ini, born-line read-back) and requires `settings on: kCloudedRecloud` + `kCloudedKeepObjects` (ts3fixes defaults true). No `RecloudKeep` key exists in code: those two are the equivalents.
- Docs 1003, docs/51 §831, PLAN, fix ledger, index done. Hold script `probe-out/queue/backlog/34-rabbithole.sh.hold` (main checkout). Left: selftest-all on head + gate-check (serial agent).
- Fold note (coordinator): `[Clouded] RecloudKeep` exists on the 1208z line but not on this branch base (Lane C), so at the fold the queue must also set it to 1 and read it back. Queue armed as 34-rabbithole.sh (waits only for no chain/game job; stops on a failed build check).

## 2026-12-12 merge of bugfix/clouded-1208z-fixes-1212 (agent stopped at the context cap)
- DONE: merge commit a6d6b5124 (all conflicts resolved 3-way, see its message; not pushed). ts3fixes compiles
  (`node tools/setup/build-fixes.ts --tag clouded-rabbithole-1212` OK, build/ts3fixes.package). Selftests passing after
  the merge: rhcloud, keepidentity, savebarrier, savecomplete, householdexempt, cloudedcensus.
- Version: ts3native 0.36.345-rh1212 (ts3native.cpp:21). Lane Mark op 14 -> 16 (op 14 = hbsail H0), CL_IC_VERSION 14.
- NEXT: native build failed to start (`build.cmd` not found from cmd in native/ts3native: check the script's real
  path/name, e.g. `ls native/ts3native/*.cmd`), then build ts3agent (`tools/harness/build-agent.ts`), stage to
  game-copy/*.clouded-rabbithole-1212, ini = clouded-1208z-fix-1212 ini (has [Clouded] RecloudKeep=1) + lane lines
  KeepObjects=1, RabbitHoleCloud=1; `builds.ts add` all four with --commit a6d6b5124, `builds.ts check`; repin queue
  (repin.ts, version read-back `0.36.345-rh1212` + regexCases, RecloudKeep read-back), dry-run; selftest-all (low prio,
  background) -> gate-check vs bugfix/clouded-1208z-fixes-1212; then 34-rabbithole.sh.hold repin + release; push.
- No background processes of mine alive.

## 2026-12-12 build set clouded-rabbithole-1212 (built, registered, queue repinned)
- Native: `cmd /c native\ts3native\build.cmd out-rh1212` (build.cmd is a .cmd: run it through cmd, not bash PATH lookup); selftest ok. ts3agent: `node tools/harness/build-agent.ts`; ts3fixes: `node tools/setup/build-fixes.ts --tag clouded-rabbithole-1212`.
- Staged `game-copy/*.clouded-rabbithole-1212` (asi 0.36.345-rh1212 sha 4907da7d14c3, ini = 1208z-fix ini + `RabbitHoleCloud=1`, RecloudKeep=1, KeepObjects=1), all four in builds.json (commit a6d6b5124), `builds.ts check` OK.
- Queue `clouded-rabbithole-1211` repinned (--include-pinned), both arms set `Clouded.RecloudKeep=1`, read-back `keep re-cloud RecloudKeep=1 ... ic version N` + `kCloudedRecloudKeep` with regexCases; dry-run rc 0. Hold file `34-rabbithole.sh` repinned after the gate.
- FOR THE FOLD: this lane moved its native Mark op to 16 (op 14 = hbsail H0 in the 1208z/hbsail side) and raised the interface version CL_IC_VERSION to 14. The fold must check every other lane's ops (ts3agent/native op numbers and the ic version) for collisions; the log line text still says "ic version 12" in older builds, the queue regex accepts any number.
- selftest + gate pending (selftest-all stopped 12-12 on Rodney's pause), rerun with selftest-all.ts --cache once merged; then gate-check vs bugfix/clouded-1208z-fixes-1212, then repin and release 34-rabbithole.sh.hold (stays on hold). Pins fixed in 2nd commit (4 FAILs of the first run).
