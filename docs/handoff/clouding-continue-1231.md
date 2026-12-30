# Continuing the clouding and far-Sim work (handover, 2026-12-31)

For a person who was not in our sessions. Read `CONTRIBUTING.md`, `AGENTS.md` and the top of `PLAN.md` next. Times in older notes are PHT (UTC+8).

## What this work does
- "Clouding" takes NPC lots and their Sims out of the running world and keeps them in our own side storage, to save memory and simulation time.
- A lot is paged back in when something needs it (visit, trip, save, Edit Town, family switch), then checked against what was taken out.
- Far Sims (away from the player) get cheaper treatment: throttles, cached routing, skips.
- Managed side: `mods/ts3fixes` (`Clouded*.cs`); native side: `native/ts3native`; test agent: `mods/ts3agent`; tests and queues: `tools/harness`.
- This branch is a snapshot of our integration branch with the lanes folded on 2026-12-31. `CloudedCore.kApiVersion` is 25.

## State, honestly
- NOT released. NOT gated as a whole. NOT run in game as a whole.
- Compiles for EA 1.69: `ts3fixes.package`, `ts3agent.package`, `ts3native.asi`. Steam 1.67 not built. No selftest run over the fold.
- Folded: the clouding final join, page-in hold and guard (`9f104fe78e`), release queue fixes (`8c01f20277`), test-audit rule 102 (`10f9905419`), visit-home, resort-guests, clouding-off tests (two lanes), player-baseline.
- Lanes visit-home (visithome271), resort-guests (resortguests273) and clouding-off (cloudingoff274) passed their own lane gate before the fold. Their game runs had no verdict yet.
- One merge choice: in `docs/data/builds.json` the row `ts3native.ini.release-queues-1230-ea169` differed on both sides; the earlier folded side was kept.
- Not folded: see "Lanes not merged yet".

### Checks that did not finish
- After the last `repros.json` edit of the queue fixes, `fix-repro-check` and `fixes-require` were still running; results unread.
- `repro-wiring-selftest` exit 2; dry runs of `release-1-matrix-ea`, `release-0-trip-smoke-rerun4-1230-ea`, `release-5-misc-ea` and `proof-j4-clouding-1231-ea` exit 2. Causes not read; one known: a `keepobj` require in `j4-sv-gates` matches no build string. Details: `docs/handoff/clouding-queuefix-1231.md`.
- Test-audit rule 102 (a required counter must not pass on zero) has hits that are not fixed: `node tools/harness/test-audit.ts`.

## Open blocker: lots come back half loaded
- Cause: a paged-in lot waits a long time for a data object, plus a hold per lot; with many lots at once the objects without a script held the replay back, or it was judged too early.
- Fix: the hold is counted in simulate steps (60), configurable as `[Clouded] UnboundHoldSteps=60..600` (in this branch, `native/ts3native/ts3native.ini`). Details: `docs/handoff/pagein-hold-1231.md`, `docs/handoff/pagein-guard-1231.md`.
- Guard: a lot whose replay ran before it was ready is marked and copied first. It can mark a lot "replayed too early" when the lot is in fact fine or not yet provably whole.
- Unproven: that 60 steps are enough for 20 lots to start their scripts; the times; that no second data object appears after a check finished.
- Proof test: `trip-wait-stuck` in `release-5-misc-ea`: 20 lots out, 20 `clouded: hold end lot=` lines, equal object counts, no `save-guard: replay before ready`, no `cloudedborn: judge-late`.

## Next steps, in order
1. Build EA 1.69 and Steam 1.67. Always use `ts3fixes`, `ts3native` and the agent from ONE build. Commands: `node tools/setup/build-fixes.ts`, `node tools/harness/build-agent.ts`, `native\ts3native\build.cmd <out folder>`. Game DLLs go to `game-copy/assemblies` with `tools/extract-assemblies.ts`.
2. Register the set: `node tools/builds.ts register` (see the file header), then `node tools/builds.ts check <name>`.
3. Repin the queues: `node tools/harness/final-repin-1231.js . <tag>-ea169`. Read the problems list in the plan below first (its pins and `gateBranch` values come from our private branches).
4. Set the new ini keys in the pinned inis: `StaleRestore=1` and `OlderPage=1` (missing in the old pinned inis), and `UnboundHoldSteps`. The final ini needs all `[Clouded]` keys.
5. Gate: `node tools/harness/gate-check.ts --branch <your branch> --base <this branch>`. Then add `--dry-run` to the queue runner for each queue file.
6. Run the queue files with `tools/harness/queue.ts` in this order: `pair-mismatch-1230-ea`, bp-smoke, `trip-wait-stuck`, `reload-world-1229-ea`, spawnclear, save matrix (`release-1-matrix-ea`), the rest of the must-pass queues, then the later set.

## Steam and uncovered items
- A Steam travel PASS is a release condition. The retry-refs Steam queue has open pins. The SafeSpot save fix is not proven. Run Steam jobs on our Steam test PC or yours.
- Not covered by any test: the rabbit hole hold and far career switches, keeping the weather stone.

## Rules
- Household and selected Sims (and Sims of unknown scope) are exempt from teleports, faked results and save-data changes. Everything else applies to all Sims.
- Never stop the player: warn, copy, repair after. Never delete a lot's last good source.
- Nothing of ours goes into the save file (sidecar files only).
- Features stay on; fix the cause instead of switching them off.
- Keep the original exe (`TS3W.exe.orig`); back up saves before a test (`node tools/harness/backup-docs.ts`).
- Never commit EA files, decompiled code, saves or dumps.

## Sending work back
Branch from `clouding-continue-1231`, commit, open a pull request in the public repository into that branch. See `CONTRIBUTING.md` and `AGENTS.md`.

## Lanes not merged yet
Each has a public branch `clouding-lane-<name>-1231` on top of this one, with the conflict markers left in. Settle the markers, check that the JSON parses, build, and open a pull request into `clouding-continue-1231`. Suggested order (smallest first; code and save lanes last):

| order | branch (clouding-lane-...-1231) | what it does | files with conflicts |
|---|---|---|---|
| 1 | rabbithole-cloud | cloud lots with rabbit holes, tests and recloud queue | PLAN.md, tools/selftest/recloudtrigger/run.ts |
| 2 | rabbithole-resort | rabbit hole and resort design and repros (contains more than rabbithole-cloud) | PLAN.md, docs/index.md, tools/harness/repro-loop.ts, repro-wiring-selftest.ts, repro.ts, walk-target.ts, tools/selftest/recloudtrigger/run.ts |
| 3 | resortstaff-retry | resort family test setup fixes | PLAN.md, docs/415, docs/51, tools/harness/repros.json, tools/selftest/householdexempt/sites.json |
| 4 | route-sample | route sampling for far NPC routing | PLAN.md, PatchHandlers.cs, CloudedRecloudTrigger.cs, tools/harness/fix-repro-check.ts |
| 5 | trip-pagein | trip smoke queue and save-matrix judging of trip lots | PLAN.md, change ledger, a results doc, player-baseline.ts, release queue files, repros.json, save-matrix.ts, tools/selftest-lock.ts |
| 6 | save-no-page-in | save without paging lots back in (save code, do not guess) | PLAN.md, docs, ClearNpc.cs, CloudedSaveBarrier.cs, CloudedSaveGuard.cs, several harness and selftest files |
| 7 | othersims-tie | keep other Sims tied to clouded lots; save-matrix judging (largest) | about 30 files: managed and native clouded code, harness, docs |

## Run plan (copy of our private repin plan)

Minutes = sum of job timeoutMin (upper bound, not an estimate). Pins without the ts3*.* prefix. FINAL = tag of the final package set.

### Table
| queue | jobs | min | fixes | agent | asi | ini | gateBranch | saves written | problems |
|---|---|---|---|---|---|---|---|---|---|
| spawnclear-proof-merged1-1230-ea | 1 | 95 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | merge/clouding-final-1231 | (matrix names) | P1 P2 |
| pair-mismatch-1230-ea | 1 | 25 | clfinal1231d-ea169 | clfinal1231d-ea169 | quit-reload-join-1229-ea169 | quit-reload-join-1229-ea169 | merge/clouding-final-1231 | Matrix-PairMismatch1230-twice-1 | P1 P2 P9 (old asi/ini on purpose) |
| release-1-matrix-ea | 4 | 380 | clouding-final-1229b-ea169 | clouding-final-1229b-ea169 | clouding-final-1229-ea169 | release-queues-1230-ea169 | feature/release-queues-1230 | (matrix names), AlarmReload-sv, Repro-MatrixDamaged-1 | P1 P2 P3 P4 P5 |
| release-2-famswitch-ea | 2 | 90 | clouding-final-1229b-ea169 | clouding-final-1229b-ea169 | clouding-final-1229-ea169 | release-queues-1230-ea169 | feature/release-queues-1230 | Repro-family-switch-1227-picker, Repro-family-switch-1227-et | P1 P2 P3 |
| release-3-lotrepair-ea | 3 | 180 | clouding-final-1229b-ea169 | clouding-final-1229b-ea169 | clouding-final-1229-ea169 | release-queues-1230-ea169 | feature/release-queues-1230 | Repro-RepairOlder-1, Repro-RepairMid-1, Repro-Damaged-1 | P1 P2 P3 P11 P15 |
| release-4-saveown-ea | 4 | 85 | clouding-final-1229b-ea169 + - | clouding-final-1229b-ea169 | clouding-final-1229-ea169 + none | release-queues-1230-ea169 + - | feature/release-queues-1230 | SafeSpotHold-1228, SvOwnQ-1230 | P1 P2 P3 P11 P14 |
| release-5-misc-ea | 5 | 200 | clouding-final-1229b-ea169 | clouding-final-1229b-ea169 + - | clouding-final-1229-ea169 | release-queues-1230-ea169 | feature/release-queues-1230 | TripWait-1228-A-home, TripWait-1228-A-away, Repro-hhcleanup-keep-a, Repro-hhcleanup-keep-b, Repro-hhcleanup-keep-c, Repro-hhcleanup-keep-d | P1 P2 P3 |
| release-resortstaff-ea | 2 | 52 | clouding-final-1229-ea169 | clouding-final-1229b-ea169 | clouding-final-1229-ea169 | release-queues-1230-ea169 | feature/release-queues-1230 | RsStaffFix-1228 | P1 P2 P3 P11 |
| release-4b-saveown-control-ea | 1 | 25 | clouding-final-1229b-ea169 | clouding-final-1229b-ea169 | clouding-final-1229-ea169 | release-queues-1230-ea169 | feature/release-queues-1230 | SvOwnC-1228 | P1 P2 P3 |
| release-0-trip-smoke-rerun4-1230-ea | 1 | 140 | stereo-keep-1230-ea169 | stereo-keep-1229c-ea169 | stereo-keep-1229c-ea169 | v037rc3-1226-ea169 | feature/release-queues-1230 | (matrix names) | P1 P2 P3 P6 |
| clouding-on-proof-1230-ea | 1 | 75 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | merge/clouding-final-1231 | OnProofQueueA-1231, OnProofQueueB-1231 | P1 P2 |
| grave-save-1231-ea | 1 | 75 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | merge/clouding-final-1231 | GraveStay-tb | P1 P2 |
| reload-world-1229-ea | 3 | 85 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | merge/clouding-final-1231 | Repro-ReloadWorld1229, Repro-Compaction1229 | P1 P2 P10 |
| lot-page-copy-1228-ea169 | 2 | 120 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | merge/clouding-final-1231 | Repro-Damaged-1 | P1 P2 P11 P12 |
| lot-repair-page-1228-ea169 | 2 | 150 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | merge/clouding-final-1231 | Repro-RepairOlder-1, Repro-RepairTrip-1 | P1 P2 P11 |
| recloud-walk-stale-forced-1231-ea | 2 | 180 | proof-npccancel-1231-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | merge/clouding-final-1231 | Repro-WalkStaleCtl-1229, Repro-WalkStaleFix-1229 | P1 P2 P13 |
| epvenue-second-newgame-1231-ea | 1 | 75 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | bugfix/epvenue-port-1231 | Repro-EpVenue2ng1231, Repro-EpVenue2ng1231B | P1 P2 P3 |
| proof-errortrap-1231-ea | 1 | 60 | proof-errortrap-1231 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | test/proof-errortrap-1231 | CloudedET-sv, CloudedET-sv2 | P1 P2 P3 P13 |
| proof-firedamp-1231-ea | 1 | 45 | firedamp1231b-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | merge/clouding-final-1231 | CloudedFD-sv | P1 P2 P13 |
| proof-fireparty-1231-ea | 2 | 120 | fireparty1231-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | merge/clouding-final-1231 | - | P1 P2 P13 |
| proof-npccancel-1231-ea | 1 | 90 | proof-npccancel-1231-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | merge/clouding-final-1231 | - | P1 P2 P13 |
| proof-shopstock-1231-ea | 1 | 30 | proof-shopstock-1231-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | - | test/proof-shopstock-1231 | Shopstock-proof | P1 P2 P3 P8 P13 |
| proof-j3-1231-ea | 1 | 90 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | feature/proof-j3-1231 | Rtvisits-home | P1 P2 P3 P16 |
| proof-j4-clouding-1231-ea | 6 | 520 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | feature/proof-j4-1231 | CloudedSp-ip, Hbsail-mid, CloudedSp-egypt, CloudedTS-ol, CloudedHJ-ap | P1 P2 P3 |
| proof-j5-1231-ea | 3 | 180 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | feature/proof-j5-1231 | CloudedSL-sv, CloudedSL-sv2, CloudedSL-sv3, RkRef-fixed, CloudedRecSkip-sv-fixed | P1 P2 P3 |
| proof-j6-1231-ea | 2 | 150 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | clfinal1231d-ea169 | feature/proof-j6-1231 | - | P1 P2 P3 |
| homewake-force-1231-ea169 | 3 | 270 | OPEN-ea169 | OPEN-ea169 | OPEN-ea169 | OPEN-ea169 | bugfix/homewake-port-1231 | - | P1 P2 P3 P7 |
| resort-staff-1228-ea | 4 | 99 | clouding-final-1229-ea169 | clouding-final-1229b-ea169 | clouding-final-1229-ea169 | follow-up-fold-1224-ea169-eacrash | merge/clouding-final-1229 | RsStaffFix-1228 | P3 P11 P12 (kept, not in run order) |
| safespot-asleep-save-1228-ea | 1 | 20 | safespot-asleep-1228-ea169 | follow-up-fold-1224-ea169 | copyfirst1227-ea169 | copyfirst1227-ea169-eacrash | bugfix/safespot-asleep-save-1228 | SafeSpotHold-1228 | P3 P6 P11 (covered by release-4) |
| release-resortstaff-rerun1-1230-ea | 2 | 52 | clouding-final-1229-ea169 | clouding-final-1229b-ea169 | clouding-final-1229-ea169 | release-queues-1230-ea169 | feature/release-queues-1230 | RsStaffFix-1228 | P11 (rerun, not in run order) |

### Problems and edits
- P1 agent pin, every queue: no pinned agent contains f176c27dfc (bugfix/dialog-safe-1231), and fd59733532 itself does not either. Edit: merge bugfix/dialog-safe-1231 into merge/clouding-final-1231, build the final agent from that sha, register it in docs/data/builds.json, set agentPackage (top and per job).
- P2 final set not built: repin asi, iniBase, fixesPackage, agentPackage to FINAL (step below). Pair number of fixes, agent, asi must come from one build.
- P3 gateBranch is not merge/clouding-final-1231. Edit key gateBranch (step below). For proof-*, epvenue, homewake: first confirm the lane code (repro, agent op, tuning) is in the merge branch (NOT checked here).
- P4 release-1-matrix-ea note says DO NOT RUN until the gaps in docs/handoff/release-matrix-1231.md are closed (not read). Edit: close them, drop that sentence from note.
- P5 fix 7208077b61 (matrix case "identical" test fault) is NOT an ancestor of fd59733532. Edit: merge or cherry-pick it (check first that the change is not there under another sha).
- P6 stale ini: release-0 smoke pins v037rc3-1226-ea169 (lacks 27 of 31 [Clouded] keys, Born=0, RecordSkip=0, KeepScriptState=0); safespot-asleep-save-1228-ea pins copyfirst1227-ea169-eacrash (lacks PageCopy, StaleRestore, OlderPage). Edit key iniBase to FINAL.
- P7 homewake-force-1231-ea169: OPEN in asi, iniBase, fixesPackage, agentPackage (note also lists pinReason and the ts3native version line in logRequire as OPEN). Edit: fill all of them by hand, then run the step.
- P8 proof-shopstock-1231-ea: fixesPackage ts3fixes.package.proof-shopstock-1231-ea169 has no builds.json row and no file. Edit: build from final source (890fafe4 or later), register, pin.
- P9 pair-mismatch-1230-ea: asi and iniBase quit-reload-join-1229-ea169 stay (mixed pair on purpose). Check the final fixes package still has another pair number than that asi.
- P10 reload-world-1229-ea: jobs bp-reload-world-1229 and bp-reload-world-inworld-1229 both save Repro-ReloadWorld1229 (lint rule save-name). Edit tools/harness/repros.json: give the in-world job's repro save_game name "Repro-ReloadWorld1229-IW", with every step or regex that names it.
- P11 save name in two queues (lot-repair and resort/safespot copies): Repro-RepairOlder-1 (release-3, lot-repair-page-1228-ea169), Repro-Damaged-1 (release-3, lot-page-copy-1228-ea169), SafeSpotHold-1228 (release-4, safespot-asleep-save-1228-ea), RsStaffFix-1228 (release-resortstaff-ea, rerun1, resort-staff-1228-ea). Edit: run only one of each pair, or remove the earlier .sims3 from the Saves folder between them (hand step), or rename in repros.json. Do the lot-* queues add anything over release-3 (the proof plan lists release-3 only)? Lead decides.
- P12 duplicate inside one queue: resort-staff-1228-ea, jobs resortstaff-keep and resortstaff-off both save RsStaffFix-1228. Edit repros.json repro resortstaff-off-ip: save_game name "RsStaffOff-1228" (and any step naming it). lot-page-copy-1228-ea169, jobs page-copy-save-ea169 and page-copy-hdr-ea169 both save Repro-Damaged-1. Edit: delete job page-copy-hdr-ea169 (the proof plan cuts it).
- P13 special fixes packages built from pre-final source (firedamp1231b 70b3640b66, fireparty1231 2b127a1d70, proof-npccancel 04b9c546, proof-errortrap 508acda535, shopstock). recloud-walk-stale-forced also pins proof-npccancel-1231 as fixes. Edit: rebuild each from final source plus its patch, register, set fixesPackage by hand (the step skips these). If the patch is merged into the final source, remove the name from SPECIAL.
- P14 SafeSpot: lane notes say our Steam test PC does it and to hold safespot-asleep-save-ea (release-4 job 1) until the final sha of feature/safespot-force-1230.
- P15 final-build notes: damaged-page and repair jobs need more than 180 s for the re-cloud slot (NOT checked in the repros). The repair package must contain 3fd0741b6: it is in fd59733532.
- P16 proof-j3-1231-ea note: recloud proof lines are not in clfinal1231d. Confirm the final set has them.
- P17 inis: release-queues-1230-ea169, clfinal1231d-ea169, quit-reload-join-1229-ea169 lack StaleRestore and OlderPage (source native/ts3native/ts3native.ini has both =1; code default not checked). The FINAL ini must have all 31 [Clouded] keys. Two ini names are in use across the release queues (release-queues-1230 and clfinal1231d); FINAL replaces both.
- P18 proof plan items with no queue change here: trip-wait-stuck 20 min (inside release-5), marker-last (inside release-5), missing grave (no job, decided). Steam travel and save + quit on our Steam test PC is outside these queues.

### Repin step (after P1, P5 and the build)
The repin script is `tools/harness/final-repin-1231.js`.
(homewake-force is left out: OPEN pins, P7.)

### Run order
Proof plan 1230 order, with the two queues release-test-rules puts first:
1. spawnclear-proof-merged1-1230-ea (1 jobs, timeouts 95 min)
2. pair-mismatch-1230-ea (1 jobs, timeouts 25 min)
3. release-1-matrix-ea (4 jobs, timeouts 380 min)
4. release-2-famswitch-ea (2 jobs, timeouts 90 min)
5. release-3-lotrepair-ea (3 jobs, timeouts 180 min)
6. release-4-saveown-ea (4 jobs, timeouts 85 min)
7. release-5-misc-ea (5 jobs, timeouts 200 min)
8. release-resortstaff-ea (2 jobs, timeouts 52 min)

Total in that order: 22 jobs, timeouts 1107 min. Proof plan estimate for the EA queues: about 3 h 10 min. Resort staff may run early if CloudedResortStaff.cs is unchanged.
Only if save-own a, b or c is unclear: release-4b-saveown-control-ea (1 job, 25 min).

Not placed by the proof plan (final gateBranch or proof queues, order open): release-0-trip-smoke-rerun4-1230-ea, clouding-on-proof-1230-ea, grave-save-1231-ea, reload-world-1229-ea, lot-page-copy-1228-ea169, lot-repair-page-1228-ea169, recloud-walk-stale-forced-1231-ea, epvenue-second-newgame-1231-ea, proof-errortrap-1231-ea, proof-firedamp-1231-ea, proof-fireparty-1231-ea, proof-npccancel-1231-ea, proof-shopstock-1231-ea, proof-j3-1231-ea, proof-j4-clouding-1231-ea, proof-j5-1231-ea, proof-j6-1231-ea, homewake-force-1231-ea169: 34 jobs, timeouts 2455 min.
All listed incl. optional: 57 jobs, timeouts 3587 min.
