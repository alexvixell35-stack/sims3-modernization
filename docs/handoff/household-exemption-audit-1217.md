# Handoff: household-exemption-audit-1217 (2026-12-17)

Branch `bugfix/household-exemption-audit-1217` (worktree `.claude/worktrees/household-exemption-audit-1217`). Brief: Rodney
2026-12-17 rule change (docs/1024 §1, ADR 0011). Stopped at the context cap; a fresh agent finishes.

## Done
- Step 0: obsolete memory file deleted, links repointed to `household-exemptions-narrowed`.
- Commit 1 (pushed): rule text in CLAUDE.md, AGENTS.md, ts3-rule-reviewer, ts3-lane-builder, HOW-WE-BUILD, ADR 0011
  (0006 superseded), docs/1024 §1, index, PLAN. Reserved: doc-1024, ledger docs/51 §854 (not written yet).
- Classification (read-only agents, raw TSVs in `docs/data/hh-audit-1217/`; columns file:line, class, mechanism,
  switch, reason, edit). Brief used: `brief.md` there. Done so far: REMOVE 197, KEEP-teleport 81, KEEP-fake 25,
  KEEP-save 47, NA 511, TEST 21 (rows, several lines per row possible). Rows marked `ask:` need a decision or stay KEEP.

## Not classified yet
- `group2a.txt`, `group2b.txt` (56 files, FridgeShare.cs..NpcPop.cs; partial rows in `class2done.tsv`).
- `group4d.txt`: DONE, `class4d.tsv` (REMOVE 12, KEEP 2, NA 31, TEST 3; WakePark.cs:114/117 needs the UfWhy variant).

## Design point found by every group [verified by 4 agents]
`UfWhyBody` (`mods/ts3fixes/src/UnseenFallback.cs:244`) returns kHousehold for every player Sim and feeds both
teleport paths (KEEP) and cut/deadline/skip paths (REMOVE). Add a `UfWhyCut` variant without the household line and
switch only REMOVE callers (UnseenFallback.cs:1087/1206 kdWhy, UnseenFallbackSites.cs:120 skip list, UnseenThrottle.cs:192,
AutLive.cs:542/554/1326/1394/1535, native via `userdiag.cpp:745` / `ts3native.cpp:6298`, `plandeadline.cpp:108`).
Native `unseen.cpp:844` (`AnxHousehold`) needs the same. `BirthRoute.cs:349` shares `SimUnseen` and must get its own
`!IsPlayerSim` (teleport) when UnseenThrottle.cs:75 drops the exemption.

## Next steps
1. Classify the three missing groups (same brief, ~110k cap per agent).
2. Builder agent(s): apply REMOVE edits (tests first: TEST rows, `tools/selftest/hhaudit`, `tools/selftest/unseenfb/UnseenFbTest.cs:402`,
   `StuckJobs83.cs:97/:210`), keep the shared predicates, version bumps + read-back regexes + regexCases, mutants on changed code.
   ~12 REMOVE rows need no code (their `*hh` switch already defaults ON) - list only.
3. docs/1024 §2 inventory table from the TSVs (file:line, class, reason), docs/51 §854, PLAN line.
4. Dalexlol (`dalexlol.tsv`): 35 FLIP-ON candidates, all static bar, never run. Flip only clear EA bug / crash fixes:
   strongest is `[EaCrashFixes] LotLevelPastEnd` (ts3native.ini:2900, eafix.cpp:532; forced repro + 0/3 vs 2/4 storm).
   Managed ones: Instantiator.cs default + tools/setup/build-fixes.ts tuning + `tools/harness/sets/proven-fixes.txt` exclusion.
   Attribution partly by switch name in commit messages: recheck.
5. selftest-all, native selftest, gate-check, push to dev. No merge.

## Live runs
None of mine besides possibly the g4d classifier (read-only, writes scratchpad only).

## Session 2 (2026-12-17, stopped at context cap)
- Verified: step 0 (memory file gone, links repointed) and step 1 done; also rewrote the old rule in
  .claude/agents/ts3-fail-triage.md, ts3-contributor-pr.md, ts3-crash-triage.md (this commit). CONTRIBUTING.md has no rule text.
- group2: 160 lines were TODO in scratchpad class2.tsv (class2done.tsv = reviewed part). Three read-only classifiers
  were started on `C:/Users/rodne/AppData/Local/Temp/claude/s/454766773394/scratchpad/todo2part00..02` -> output `C:/Users/rodne/AppData/Local/Temp/claude/s/454766773394/scratchpad/class2t00..02.tsv` (brief2t0N.md). If missing/partial, rerun.
- REMOVE builders started in sub-worktrees (branch from lane head 91c72468ed, game-copy junction made), brief
  `C:/Users/rodne/AppData/Local/Temp/claude/s/454766773394/scratchpad/builder-brief.md`, rows `C:/Users/rodne/AppData/Local/Temp/claude/s/454766773394/scratchpad/rows-<x>.tsv` (REMOVE+TEST rows; class2 rows NOT included yet):
  - hh-audit-1217-ufwhy (UfWhyCut + UnseenFallback*/UnseenThrottle/UnseenSkip/AutLive/BirthRoute/StuckJobs83/WakePark + tests)
  - hh-audit-1217-native (native rows + unseen.cpp:844 AnxHousehold, userdiag.cpp:745, ts3native.cpp:6298, plandeadline.cpp:108)
  - hh-audit-1217-c1 / -c3 / -c4 (class1 / class3 / class4* rows minus the ufwhy+native files)
  Each commits on bugfix/hh-audit-1217-<x>, no push, no version bump, no docs/ini/PLAN. Check `git -C <wt> log -1`.
- Next: (a) a c2 builder for class2done.tsv + class2t0N.tsv REMOVE rows (files D..N), new sub-worktree; rows marked
  "needs UfWhyCut" from c1/c3/c4 go to it after ufwhy merges. (b) 3-way merge the sub-branches into the lane, one
  ts3fixes/ts3native version bump + read-back regexes + regexCases, build, register builds.json. (c) docs/1024 §2
  table from all TSVs, docs/51 §854, docs/index.md line, PLAN line. (d) Dalexlol: dalexlol.tsv has 35 FLIP-ON rows
  (col 6); flip only clear crash fixes first (LotLevelPastEnd strongest; crashfix rows: boatroutenull,
  overwatchresetgone, emptypick2, crowdendalarm, balloondepth, trashpileimport, portasknohome, betrayednullsim,
  topictestnull, traitremovenull, partycleanupnull); list the bugfix rows with reason. (e) selftest-all, native
  selftest, gate-check (ignore retired-module-cleanup mutant-left row), push dev, no merge. Clean sub-worktrees with
  `node tools/harness/cleanup.ts worktrees --apply --branch <b>` after merging them.

## Sub-builder results (session 2 end)
- native 8e3c8ed9d2: no code, plan in hh-audit-1217-native/docs/handoff/hh-audit-1217-native.md; depends on ufwhy (scope via KdScopeOp); 3 ask rows.
- ufwhy 446df2314b: UfWhyCut + ~half rows; rest + review points in hh-audit-1217-ufwhy/docs/handoff/hh-audit-1217-ufwhy.md; open: goalhhexempt on cutWhy; counter [1049] removed (integrator cleans registry/queues).
- c1 c162426ded: rows 1,2,5,8-19 done (AlarmSib1205, AutonomyFailCooldown, AutOffload:1601, AutShadow/Local); needs UfWhyCut rows 3,4,6,7; rows 20-43 not started; dead switches alarmteardown2hh, autonomyfailcooldownhh; counter [1364] unused; fix-repro-check.ts:103 text. Risk: AFC household shares SocialInteractionA cooldown row.
- group2 classes: scratchpad class2t00..02.tsv done (5 TODO: NextPlan:144/265/286, NpcPop:130/257); ask rows FarObj:156/364, FarHold:92, FridgeFf:68/86, HorseshoeSolo:158, JobYieldRoad:60.
- c3, c4: still running at session end; check their branch log.
- c3 6dd5dd46f5: 58 rows done, selftest --changed 27 PASS 0 FAIL. Needs UfWhyCut: RouteBackoff:629/903. ask: OutfitWaitSaved:70/72 (gone-owner + saved alarm), PutDownPlace:105 (safe placement = teleport?). Reclass KEEP StairDup82:170 (+:115), stairreset. CHECK: SimRefsDeadSim occult-pass drop writes mOwningSim on household descriptions (save path? likely revert), OneOffGuards:57, PartnerPull:166.
- c4 b2c8c06c49: rows done StrayLeave, WildLotSkip, VenueIntensity, TrashOutsideFallback, StaleLevel, VhomeFadeWalk x3, VenuePickTime, TendSkip, StandWait(Locked), Unstuck:189, ViewLenient:174, WindowReachMemo, VehicleLeaks :208/:333(ask applied: household taxi released)/:466; selftest --changed 21 PASS 0 FAIL. Needs UfWhyCut (+SafeUfWhy): rows 31-41 UnseenBoatLand/OutfitDefer/OutfitNoSpin. Not reached: UnseenTraffic:197/238, UnseenViewers:207/407. Dead *hh switches: stalelevelhh tendskiphh tendcliphh standwaitfixhh standwaitlockedhh unstuckhh viewlenienthh windowreachmemohh; counters 4176 4238 8222 unused.
- All 5 builders + 3 classifiers finished; no live agents of session 2.

## Session 3 (2026-12-17, stopped at ~110k context)
Orchestrator decisions (record in docs/1024 §4; Rodney may override): goalhhexempt goes from cuts/deadlines (kept only
where a cut ends in a teleport or fake); unknown scope loses the deadline exemption; the selected Sim's own command is
NOT exempt from door sharing (plandeadline.cpp:108 area, doorshare-core.h:191 DS_NO_COMMAND: remove); c3's
SimRefsDeadSim.cs change writing mOwningSim on household descriptions is save-changing: revert it; c4 VehicleLeaks.cs:333
(household taxi release): keep only if statically proven it cannot remove a vehicle the player owns/uses, else revert;
review open rows NextPlan.cs:144/265/286, NpcPop.cs:130/257. No sub-agents: work sequentially.
- DONE: ufwhy finished (e8f7662d34: goalhhexempt off cutWhy/kdWhy, BirthRoute :221 rows, StuckJobs83 rhexitunseen +
  tipsnpcend drop player arg, IaFailMemo.Eligible removed, UnseenSkip selected/hh rows; ts3fixes builds; selftest
  --changed 28 PASS; mutants HouseholdLine 6/6 killed -> record with gate-check --record-mutation
  mods/ts3fixes/src/UnseenFallbackCore.cs --killed 6). Merged into the lane (6f0a584517). BirthRouteChecks.cs left
  (pure function still valid; text says "household").
- Dead switches for the merger (add to list): rhskiphhunseen, bookskiphhunseen, slidehanghh, goalhhexempt (teleport only now).
- NEXT: native (no code yet; plan in docs/handoff/hh-audit-1217-native.md on its branch). KdExempt (plandeadline.cpp:115)
  must cut unknown scope too: `kdExMode == 1 && !j->uf && (j->kdScope == 2 ...)` -> exempt only scope 3 (seen NPC)
  and seen (op 10?) per decision; check selftest.cpp Kd asserts. Then c1, c3 (revert SimRefsDeadSim), c4 (VehicleLeaks
  :333 proof), group-2 rows, docs/1024 table, docs/51 §854, index, PLAN, Dalexlol flips, version bump, selftest-all,
  gate-check, push, worktree cleanup (ufwhy worktree can be removed now with cleanup.ts --branch bugfix/hh-audit-1217-ufwhy).
- Helper: scratchpad rep.py (CRLF-safe exact replace: `python rep.py <file> <pairs.py>`).

## Session 4 (2026-12-17, managed c1/c3/c4, stopped at context cap)
- Lane head f9647bff9e merged into c1 (2b4a076506), c3, c4; c3 conflict RouteBackoff.cs: took the lane side
  (IaFailMemo.Eligible removed). All three pushed to dev. NOT yet merged into the lane.
- c3 33366d4402: SimRefsDeadSim.cs reverted to lane base (save-changing); RouteBackoff routableasync + unseenrelax
  on UfWhyCut; ask rows KEEP no code: PutDownPlace:105 (child.SetPosition = teleport class), OutfitWaitSaved:70/72
  (destroys a persisted alarm task = save). StairDup82 :115/:170 KEEP; dead switch stairwaitendhh. build OK,
  selftest --changed 34 PASS. OneOffGuards:57, OutfitWait:266, PartnerPull:166 kept as c3 did (crash guard / real
  EA outfit switch / kKeepPlayer still keeps player orders).
- c4 848a4c546b: VehicleLeaks :333 household taxi release REVERTED (VlWho excludes the leaving Sim, so "still using"
  not proven). build OK; selftest --changed not rerun after the revert (one-line revert to base).
- OPEN: c1 rows 20-43 (+ rows 3,4,6,7 on UfWhyCut); c4 UnseenTraffic:197/238, UnseenViewers:207/407, rows 31-41
  (UnseenBoatLand/OutfitDefer/OutfitNoSpin on UfWhyCut + SafeUfWhy); merge c1/c3/c4 into the lane (fetch first,
  native agent merges too); mutants: none run (no new logic, no selftest covers the changed sites).

## Session 5 (2026-12-17, managed c1, stopped at ~110k context)
- c1 bb08560377 (pushed): AutOffload :335/:1582/:1586/:1602/:1605 on SafeUfWhyCut (rows 3,4,6; row 7 Core.Scope left,
  household code now unreachable from these callers, comment updated); REMOVE applied: BarCloseOrphan:69, BoatRoamCap
  BrcExempt (rows 25/26), BoatTaxiMemo :105/:133, CarpetFailMemo:41, CelebrityFans CfGo, CelebrityImpress CiGo.
  KEEP no code: BookCarry:255 (test crowd command that teleports, test tooling refuses household), CompatResolve:370 +
  Checks:75 (BmDefer adds an AlwaysPersisted alarm = save path), Batch13Checks:15 (no change upstream).
  List only (hh twin already default ON): basementgreethh, bathtwinhh, blockedusehh, boxstallwaithh, fulfilledaxishh,
  zeromoodbuffshh, meditatementalcathh, travelbuffsideeffectshh, bunkmakebedhh, cleandeferhh (rows 21,23,24,30-34,36,37,41).
  OPEN row 35 BuffFix:166 singedreacthh (OFF): routed Shocked reactions pushed on household witnesses = new behaviour,
  not an EA bug fix; recommend KEEP (ask Rodney).
- Dead switches (add): carpetfailmemohh, celebwaitreacthh, autographfanhh, celebimpresshh, stairwaitendhh (c3);
  unused counters [4231] [1395] [1269 household part] [5738].
- NOT DONE: c1 ts3fixes build + selftest-all --changed (no selftest covers the changed glue; core tests unchanged);
  sed left LF warnings on 5 files (check `git diff --stat` shows only the edited lines after renormalize);
  c4 UnseenTraffic:197/238, UnseenViewers:207/407, rows 31-41 + selftest rerun after the VehicleLeaks revert;
  merge c1, c3 33366d4402, c4 into the lane (fetch first, 3-way); mutants none (no new logic).

## Session 6 (2026-12-17, managed c1/c4 finished, merged into the lane)
- c1 d9992b89e3: working copies of the 5 sed-edited files back to CRLF (index LF unchanged); contribfix1210 afc mutants
  retargeted to the docs/1024 verdict (45/45 killed); build OK; selftest --changed 41 PASS.
- c4 d98926624b: UnseenTraffic npccarexit household-aboard exemption removed ([1317] unused); UnseenViewers household
  HoldSim loops removed in PushHeld / PushHeldDelta / shadow (rides still held); UnseenBoatLand on UfWhyCut + new
  TownieUnseenCut (no-household Sims still skipped); UnseenOutfitDefer / UnseenOutfitNoSpin household + selected lines
  dropped, SafeUfWhyCut (kOdAppSel unused). Build OK; selftest --changed 44 PASS.
- Lane: c1, c3 33366d4402, c4 merged (no conflicts); lane build OK (TS3_REF_DIR = main game-copy, no junction here);
  selftest --changed 55 PASS 2 SKIP (local-only).
- Decision (Rodney): row 35 BuffFix:166 singedreacthh stays OFF (new behaviour, not an EA fix).
- Dead switches/counters to add: [1317], kOdAppSel slot. OPEN: native agent merge (bugfix/hh-audit-1217-native), ufwhy
  merge check, registry/queues cleanup of dead switches, docs/1024 + PLAN rows, full selftest-all --timing + gate-check.

## Retire list (dead switches, native 0.36.351-hh1217n)

DoorShareHousehold, NeighbourMemoAll and WaterScanAll are dead: the code no longer reads them (ini comments say so). Remove them from ts3native.ini, the harness switch tables and the docs at the next fold. [verified in ini diff; code read by the native agent]

## Session 7 (2026-12-17, gate close pass)
- hookbodies: all 24 changed hook bodies (not 5) are the lane's own edits; allow.txt lines + 4 #locals added, PASS.
- UnseenFallbackCore.cs: 6 mutant markers added, 6/6 killed, record written (gate-check --run-mutants).
- builds.json: native row renamed native.hh-audit-1217-native (gate slug); ts3fixes.package.household-exemption-audit-1217 added.
- docs/1024 §2 + static review + managed pre-mortem; fix-ledger row; BirthRoute :221 was a comment-word false positive (reworded).
- NOT DONE: code removal of dead switches (retire list in docs/1024 §2, do at fold); selftest-all --timing + gate-check rerun.
- Gate at fe24b16537: selftest-all --timing 588 PASS 0 FAIL; gate FAIL only on mutation: no record for AlarmSib1205Core.cs, AutOffloadCore.cs, AutShadowCore.cs, AutShadowLocalCore.cs, AutonomyFailCooldownCore.cs (+ the rest of the list, 5 shown). Next: `gate-check.ts --run-mutants <file> --check "<its selftest run.ts>"` per file (check the diff per file first; a comment-only change needs the markers present). WARN household OutfitWait.cs:180 (docs/1024 throttle, add exemption comment/pred or justify), WARN side RouteBackoff.cs 20a2c1971f (add 'Side:' line in a commit body).

## Session 8 (2026-12-17, mutation + WARN pass)
- Mutants (gate-check --run-mutants, markers added to the 5 Core files; selftests unchanged): AlarmSib1205Core 7/7, AutOffloadCore 5/5, AutShadowCore 3/3, AutShadowLocalCore 5/5, AutonomyFailCooldownCore 6/6 killed, 0 survived, records written.
- OutfitWait.cs:180: no shared predicate on purpose (docs/1024: a poll applies to every Sim, household stays vanilla-equal); line comment now names HouseholdExempt as not used, which the gate's note rule accepts.
- RouteBackoff.cs @20a2c1971f side WARN: the merge took the p2 line (`if (sim == null) return null;`), which is the final intended form (p1 was the intermediate `Eligible(false,..)`); HEAD equals it. A 'Side:' line only counts in that merge commit's body, which is pushed history, so it stays a WARN (documented in the new commit body).
